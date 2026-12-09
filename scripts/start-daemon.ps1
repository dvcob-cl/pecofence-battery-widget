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

function Test-LocalHealth {
    param([int]$TargetPort)
    try {
        $req = [System.Net.HttpWebRequest]::Create("http://127.0.0.1:$TargetPort/api/health")
        $req.Method = "GET"
        $req.Proxy = $null
        $req.Timeout = 1500
        $req.ReadWriteTimeout = 1500
        $resp = $req.GetResponse()
        try {
            $sr = New-Object System.IO.StreamReader($resp.GetResponseStream())
            $body = $sr.ReadToEnd()
            return ($body | ConvertFrom-Json)
        } finally {
            $resp.Close()
        }
    } catch {
        return $null
    }
}

$existing = Test-LocalHealth -TargetPort $Port
if ($existing -and $existing.ok) {
    Write-Host "PecoBatteryDaemon already running on port $Port (uptime: $($existing.uptimeSec)s)." -ForegroundColor Green
    exit 0
}

$dotnet = (Get-Command dotnet).Source
Write-Host "Starting PecoBatteryDaemon (headless via dotnet exec, port $Port, interval ${Interval}s)..." -ForegroundColor Cyan
$proc = Start-Process -FilePath $dotnet -ArgumentList @("exec", "`"$dll`"", "--port", "$Port", "--interval", "$Interval") -WindowStyle Hidden -PassThru

$ready = $false
for ($i = 0; $i -lt 25; $i++) {
    Start-Sleep -Milliseconds 300
    if ($proc.HasExited) {
        throw "PecoBatteryDaemon exited unexpectedly with code $($proc.ExitCode)"
    }
    $h = Test-LocalHealth -TargetPort $Port
    if ($h -and $h.ok) {
        $ready = $true
        break
    }
}

if ($ready) {
    Write-Host "PecoBatteryDaemon is online (PID $($proc.Id)) at http://127.0.0.1:$Port/api/devices" -ForegroundColor Green
} else {
    throw "PecoBatteryDaemon started (PID $($proc.Id)) but did not respond on http://127.0.0.1:$Port/api/health"
}
