$startupDir = [Environment]::GetFolderPath("Startup")
$vbsPath = Join-Path $startupDir "PecoBatteryDaemon.vbs"
if (Test-Path $vbsPath) {
    Remove-Item $vbsPath -Force
    Write-Host "Removed autostart entry: $vbsPath" -ForegroundColor Green
} else {
    Write-Host "No autostart entry found at $vbsPath" -ForegroundColor Yellow
}
