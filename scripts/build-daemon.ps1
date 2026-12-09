param(
    [switch]$DebugBuild
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$csproj = Join-Path $root "daemon\src\PecoBatteryDaemon\PecoBatteryDaemon.csproj"
$config = if ($DebugBuild) { "Debug" } else { "Release" }
$outDir = Join-Path $root "daemon\publish"

Write-Host "Publishing PecoBatteryDaemon ($config) -> $outDir" -ForegroundColor Cyan
dotnet publish $csproj -c $config -r win-x64 --self-contained false --nologo -o $outDir
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE"
}

$dll = Join-Path $outDir "PecoBatteryDaemon.dll"
if (-not (Test-Path $dll)) {
    throw "Expected assembly not found: $dll"
}
Write-Host "Build succeeded: $dll" -ForegroundColor Green
