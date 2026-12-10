param(
    [int]$Port = 19215,
    [int]$Interval = 15
)

$ErrorActionPreference = "Stop"
$exePath = Join-Path $env:LOCALAPPDATA "PecoBatteryDaemon\PecoBatteryDaemonNative.exe"
if (-not (Test-Path $exePath)) {
    & (Join-Path $PSScriptRoot "build-daemon.ps1")
}

$runKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
if (-not (Test-Path $runKey)) {
    New-Item -Path $runKey -Force | Out-Null
}
$cmdValue = "`"$exePath`" --port $Port --interval $Interval"
Set-ItemProperty -Path $runKey -Name "PecoBatteryDaemon" -Value $cmdValue

$legacyVbs = Join-Path ([Environment]::GetFolderPath("Startup")) "PecoBatteryDaemon.vbs"
if (Test-Path $legacyVbs) {
    Remove-Item $legacyVbs -Force -ErrorAction SilentlyContinue
}

Write-Host "Registered silent user-login startup in HKCU Run: $cmdValue" -ForegroundColor Green
