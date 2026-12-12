# Copy the DTS WinRT component and its UWP VC runtime dependencies
# into .\lib so the bridge can load them without package identity.

param(
    [string]$Target = (Join-Path $PSScriptRoot 'lib')
)

$ErrorActionPreference = 'Stop'
$target = $Target
New-Item -ItemType Directory -Force -Path $target | Out-Null

$pkg = Get-AppxPackage 'AD2F1837.OMENAudioControl' | Select-Object -First 1
if (-not $pkg) { throw 'OMEN Audio Control package not found' }
Copy-Item (Join-Path $pkg.InstallLocation 'DTSApo4xWinRTComponent.dll') $target -Force

$vc = Get-AppxPackage 'Microsoft.VCLibs.140.00' | Where-Object { $_.InstallLocation -match '_x64_' } | Select-Object -First 1
if (-not $vc) { throw 'Microsoft.VCLibs.140.00 x64 package not found' }
Copy-Item (Join-Path $vc.InstallLocation '*_app.dll') $target -Force

Write-Host "copied to $target"
Get-ChildItem $target -Filter *.dll | Select-Object Name, Length | Format-Table -AutoSize
