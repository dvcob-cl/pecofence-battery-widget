param(
    [int]$Port = 19215,
    [int]$Interval = 15,
    [switch]$LegacyDotnet
)

$ErrorActionPreference = "Stop"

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
    $rt = if ($existing.runtime) { $existing.runtime } else { "dotnet" }
    Write-Host "PecoBatteryDaemon already running on port $Port (runtime: $rt, uptime: $($existing.uptimeSec)s)." -ForegroundColor Green
    exit 0
}

if ($LegacyDotnet) {
    $root = Split-Path -Parent $PSScriptRoot
    $dll = Join-Path $root "daemon\publish\PecoBatteryDaemon.dll"
    if (-not (Test-Path $dll)) {
        & (Join-Path $PSScriptRoot "build-daemon.ps1") -LegacyDotnet
    }
    $dotnet = (Get-Command dotnet).Source
    $cmdLine = "`"$dotnet`" exec `"$dll`" --port $Port --interval $Interval"
    $exePath = $dotnet
    $argList = @("exec", "`"$dll`"", "--port", "$Port", "--interval", "$Interval")
    Write-Host "Starting legacy PecoBatteryDaemon (.NET, port $Port, interval ${Interval}s)..." -ForegroundColor Cyan
} else {
    $exePath = Join-Path $env:LOCALAPPDATA "PecoBatteryDaemon\PecoBatteryDaemonNative.exe"
    if (-not (Test-Path $exePath)) {
        & (Join-Path $PSScriptRoot "build-daemon.ps1")
    }
    $cmdLine = "`"$exePath`" --port $Port --interval $Interval"
    $argList = @("--port", "$Port", "--interval", "$Interval")
    Write-Host "Starting PecoBatteryDaemonNative (C++17, port $Port, interval ${Interval}s)..." -ForegroundColor Cyan
}

$daemonPid = $null
$proc = $null
try {
    $startup = New-CimInstance -ClassName Win32_ProcessStartup -Property @{ ShowWindow = [uint16]0 } -ClientOnly
    $res = Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{
        CommandLine = $cmdLine
        ProcessStartupInformation = $startup
    }
    if ($res.ReturnValue -eq 0 -and $res.ProcessId) {
        $daemonPid = [int]$res.ProcessId
    }
} catch {
    $daemonPid = $null
}

if (-not $daemonPid) {
    $proc = Start-Process -FilePath $exePath -ArgumentList $argList -WindowStyle Hidden -PassThru
    $daemonPid = $proc.Id
}

$ready = $false
for ($i = 0; $i -lt 25; $i++) {
    Start-Sleep -Milliseconds 250
    if ($proc -and $proc.HasExited) {
        throw "PecoBatteryDaemon exited unexpectedly with code $($proc.ExitCode)"
    }
    $alive = Get-Process -Id $daemonPid -ErrorAction SilentlyContinue
    if (-not $alive) {
        throw "PecoBatteryDaemon (PID $daemonPid) exited unexpectedly"
    }
    $h = Test-LocalHealth -TargetPort $Port
    if ($h -and $h.ok) {
        $ready = $true
        break
    }
}

if ($ready) {
    Write-Host "PecoBatteryDaemon is online (PID $daemonPid) at http://127.0.0.1:$Port/api/devices" -ForegroundColor Green
} else {
    throw "PecoBatteryDaemon started (PID $daemonPid) but did not respond on http://127.0.0.1:$Port/api/health"
}
