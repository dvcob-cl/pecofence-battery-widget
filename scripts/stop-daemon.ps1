$ErrorActionPreference = "SilentlyContinue"
$procs = Get-CimInstance Win32_Process | Where-Object {
    ($_.Name -eq "PecoBatteryDaemonNative.exe") -or
    ($_.Name -eq "PecoBatteryDaemon.exe") -or
    ($_.Name -eq "dotnet.exe" -and $_.CommandLine -like "*PecoBatteryDaemon.dll*")
}

if (-not $procs) {
    Write-Host "PecoBatteryDaemon is not running." -ForegroundColor Yellow
    exit 0
}

foreach ($p in $procs) {
    Stop-Process -Id $p.ProcessId -Force
    Write-Host "Stopped $($p.Name) (PID $($p.ProcessId))." -ForegroundColor Green
}
