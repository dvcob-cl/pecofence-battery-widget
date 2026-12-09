param(
    [int]$Port = 19215,
    [int]$Interval = 15
)

$ErrorActionPreference = "Stop"
$exePath = Join-Path $env:LOCALAPPDATA "PecoBatteryDaemon\PecoBatteryDaemonNative.exe"
if (-not (Test-Path $exePath)) {
    & (Join-Path $PSScriptRoot "build-daemon.ps1")
}

$startupDir = [Environment]::GetFolderPath("Startup")
$vbsPath = Join-Path $startupDir "PecoBatteryDaemon.vbs"

$vbsContent = @"
Set WshShell = CreateObject("WScript.Shell")
WshShell.Run """$exePath"" --port $Port --interval $Interval", 0, False
"@
Set-Content -Path $vbsPath -Value $vbsContent -Encoding ASCII
Write-Host "Registered silent user-login startup: $vbsPath ($exePath)" -ForegroundColor Green
