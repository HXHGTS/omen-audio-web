param(
    [string]$InstallDir = '',
    [string]$User = ''
)

$ErrorActionPreference = 'Continue'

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
    Write-Host "[uninstall] requesting administrator privileges..."
    $argLine = "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -InstallDir `"$InstallDir`" -User `"$User`""
    try {
        $p = Start-Process -FilePath powershell.exe -Verb RunAs -PassThru -ArgumentList $argLine
    } catch {
        Write-Host "[uninstall] elevation cancelled"
        exit 1
    }
    if ($p) { $p.WaitForExit(); exit $p.ExitCode }
    exit 1
}

$TaskName = 'DTS Audio Web Bridge'

Write-Host "[uninstall] stopping bridge"
Get-Process dtsbridge -ErrorAction SilentlyContinue | Stop-Process -Force
try { Stop-ScheduledTask -TaskName $TaskName -ErrorAction Stop } catch { }
Start-Sleep -Milliseconds 500

try {
    Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false -ErrorAction Stop
    Write-Host "[uninstall] removed scheduled task"
} catch {
    Write-Host "[uninstall] scheduled task not present"
}

$legacy = Join-Path ([Environment]::GetFolderPath('Startup')) 'DTS Audio Web Bridge.lnk'
if (Test-Path $legacy) {
    Remove-Item $legacy -Force
    Write-Host "[uninstall] removed legacy startup shortcut"
}

if (Test-Path $InstallDir) {
    Remove-Item $InstallDir -Recurse -Force
    Write-Host "[uninstall] removed $InstallDir"
}

Write-Host "[uninstall] done"
