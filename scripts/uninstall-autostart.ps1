$runKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
$removed = $false

if (Test-Path $runKey) {
    $prop = Get-ItemProperty -Path $runKey -Name "PecoBatteryDaemon" -ErrorAction SilentlyContinue
    if ($prop) {
        Remove-ItemProperty -Path $runKey -Name "PecoBatteryDaemon" -ErrorAction SilentlyContinue
        Write-Host "Removed HKCU Run autostart entry: PecoBatteryDaemon" -ForegroundColor Green
        $removed = $true
    }
}

$startupDir = [Environment]::GetFolderPath("Startup")
$vbsPath = Join-Path $startupDir "PecoBatteryDaemon.vbs"
if (Test-Path $vbsPath) {
    Remove-Item $vbsPath -Force
    Write-Host "Removed legacy autostart VBS: $vbsPath" -ForegroundColor Green
    $removed = $true
}

if (-not $removed) {
    Write-Host "No autostart entry found." -ForegroundColor Yellow
}
