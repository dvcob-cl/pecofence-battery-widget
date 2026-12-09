param(
    [int]$Port = 19215,
    [int]$Interval = 15
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$dll = Join-Path $root "daemon\publish\PecoBatteryDaemon.dll"
if (-not (Test-Path $dll)) {
    & (Join-Path $PSScriptRoot "build-daemon.ps1")
}

$dotnet = (Get-Command dotnet).Source
$startupDir = [Environment]::GetFolderPath("Startup")
$vbsPath = Join-Path $startupDir "PecoBatteryDaemon.vbs"

$vbsContent = @"
Set WshShell = CreateObject("WScript.Shell")
WshShell.Run """$dotnet"" exec ""$dll"" --port $Port --interval $Interval", 0, False
"@
Set-Content -Path $vbsPath -Value $vbsContent -Encoding ASCII
Write-Host "Registered silent user-login startup: $vbsPath" -ForegroundColor Green
