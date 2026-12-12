param(
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA 'DtsBridge'),
    [int]$Port = 17890,
    [switch]$NoStart
)

$ErrorActionPreference = 'Stop'
$src = $PSScriptRoot

function Step([string]$m) { Write-Host "[install] $m" }

Step "stopping existing bridge"
Get-Process dtsbridge -ErrorAction SilentlyContinue | Stop-Process -Force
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

Step "configuring autostart"
$startup = [Environment]::GetFolderPath('Startup')
$lnk = Join-Path $startup 'DTS Audio Web Bridge.lnk'
$ws = New-Object -ComObject WScript.Shell
$s = $ws.CreateShortcut($lnk)
$s.TargetPath = Join-Path $InstallDir 'dtsbridge.exe'
$s.Arguments = "$Port"
$s.WorkingDirectory = $InstallDir
$s.WindowStyle = 7
$s.Description = 'Local web bridge for DTS/OMEN audio settings'
$s.Save()

Write-Host ""
Write-Host "安装完成：$InstallDir"
Write-Host "开机自启：$lnk"
Write-Host "页面地址：http://127.0.0.1:$Port/"

if (-not $NoStart) {
    Step "starting bridge"
    Start-Process -FilePath (Join-Path $InstallDir 'dtsbridge.exe') -ArgumentList "$Port" -WorkingDirectory $InstallDir
    Start-Sleep -Seconds 4
    try {
        $r = Invoke-RestMethod "http://127.0.0.1:$Port/api/state" -TimeoutSec 5
        Write-Host "状态：已连接，当前模式 $($r.mode)"
    } catch {
        Write-Host "警告：桥已启动但接口暂未响应，请查看 $InstallDir\bridge.log"
    }
}
