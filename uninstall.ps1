param(
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA 'DtsBridge')
)

$ErrorActionPreference = 'Continue'

Write-Host "[uninstall] stopping bridge"
Get-Process dtsbridge -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500

$lnk = Join-Path ([Environment]::GetFolderPath('Startup')) 'DTS Audio Web Bridge.lnk'
if (Test-Path $lnk) {
    Remove-Item $lnk -Force
    Write-Host "[uninstall] removed $lnk"
}

try {
    Unregister-ScheduledTask -TaskName 'DTS Audio Web Bridge' -Confirm:$false -ErrorAction Stop
    Write-Host "[uninstall] removed scheduled task"
} catch { }

if (Test-Path $InstallDir) {
    Remove-Item $InstallDir -Recurse -Force
    Write-Host "[uninstall] removed $InstallDir"
}

Write-Host "[uninstall] done"
