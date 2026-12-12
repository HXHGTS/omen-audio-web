param(
    [string]$InstallDir = '',
    [int]$Port = 17890,
    [string]$User = '',
    [switch]$NoStart
)

$ErrorActionPreference = 'Stop'

if (-not $InstallDir) {
    $InstallDir = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'DtsBridge'
}
if (-not $User) {
    $User = "$env:USERDOMAIN\$env:USERNAME"
}

function Test-Admin {
    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    return ([Security.Principal.WindowsPrincipal]$id).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

if (-not (Test-Admin)) {
    Write-Host "[install] requesting administrator privileges..."
    $argLine = "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -InstallDir `"$InstallDir`" -Port $Port -User `"$User`""
    if ($NoStart) { $argLine += " -NoStart" }
    try {
        $p = Start-Process -FilePath powershell.exe -Verb RunAs -PassThru -ArgumentList $argLine
    } catch {
        Write-Host "[install] elevation cancelled"
        exit 1
    }
    if ($p) { $p.WaitForExit(); exit $p.ExitCode }
    exit 1
}

function Step([string]$m) { Write-Host "[install] $m" }

$TaskName = 'DTS Audio Web Bridge'
$src = $PSScriptRoot

Step "stopping existing bridge"
Get-Process dtsbridge -ErrorAction SilentlyContinue | Stop-Process -Force
try { Stop-ScheduledTask -TaskName $TaskName -ErrorAction Stop } catch { }
Start-Sleep -Milliseconds 500

Step "preparing $InstallDir"
if (Test-Path $InstallDir) { Remove-Item $InstallDir -Recurse -Force }
New-Item -ItemType Directory -Force -Path $InstallDir | Out-Null

$prebuilt = Join-Path $src 'dtsbridge.exe'
if (Test-Path $prebuilt) {
    Step "copying prebuilt payload"
    Copy-Item $prebuilt $InstallDir -Force
    foreach ($f in @('dtsbridge.dll', 'dtsbridge.deps.json', 'dtsbridge.runtimeconfig.json', 'page.html', 'dtsbridge.pdb')) {
        $p = Join-Path $src $f
        if (Test-Path $p) { Copy-Item $p $InstallDir -Force }
    }
    $assetsSrc = Join-Path $src 'assets'
    if (Test-Path $assetsSrc) {
        Copy-Item $assetsSrc (Join-Path $InstallDir 'assets') -Recurse -Force
    }
} else {
    $proj = Join-Path $src 'dtsbridge.csproj'
    if (-not (Test-Path $proj)) { throw "找不到 dtsbridge.exe 或 dtsbridge.csproj" }
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw "源码安装需要 .NET SDK 10" }
    Step "publishing from source"
    & dotnet publish $src -c Release -o $InstallDir --nologo -v q
    if ($null -ne $LASTEXITCODE -and $LASTEXITCODE -ne 0) { throw "dotnet publish 失败: $LASTEXITCODE" }
}

$setup = Join-Path $src 'setup.ps1'
if (-not (Test-Path $setup)) { throw "缺少 setup.ps1" }
Step "copying vendor components"
& $setup -Target (Join-Path $InstallDir 'lib')

Step "removing legacy startup shortcut"
$legacy = Join-Path ([Environment]::GetFolderPath('Startup')) 'DTS Audio Web Bridge.lnk'
if (Test-Path $legacy) { Remove-Item $legacy -Force }

Step "registering scheduled task"
$action = New-ScheduledTaskAction -Execute (Join-Path $InstallDir 'dtsbridge.exe') -Argument "$Port" -WorkingDirectory $InstallDir
$trigger = New-ScheduledTaskTrigger -AtLogOn -User $User
$trigger.Delay = 'PT15S'
$settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -StartWhenAvailable -ExecutionTimeLimit ([TimeSpan]::Zero)
$principal = New-ScheduledTaskPrincipal -UserId $User -LogonType Interactive -RunLevel Limited
Register-ScheduledTask -TaskName $TaskName -Action $action -Trigger $trigger -Settings $settings -Principal $principal -Description 'Local web bridge for DTS/OMEN audio settings' -Force | Out-Null

Write-Host ""
Write-Host "安装完成：$InstallDir"
Write-Host "计划任务：$TaskName（登录后 15 秒启动）"
Write-Host "页面地址：http://127.0.0.1:$Port/"

if ($NoStart) {
    Write-Host "已跳过立即启动（-NoStart）"
    exit 0
}

Step "activating task"
Start-ScheduledTask -TaskName $TaskName

$ready = $false
for ($i = 1; $i -le 15; $i++) {
    Start-Sleep -Seconds 2
    try {
        $r = Invoke-RestMethod "http://127.0.0.1:$Port/api/state" -TimeoutSec 3
        Write-Host "状态：已连接，当前模式 $($r.mode)"
        $ready = $true
        break
    } catch { }
}
if (-not $ready) {
    Write-Host "警告：任务已启动但接口在 30 秒内未响应，请查看 $InstallDir\bridge.log"
}
