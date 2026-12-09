param(
    [ValidateSet("test-feed", "local-install")]
    [string]$Mode = "local-install",
    [int]$FeedPort = 8731
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$pluginSrc = Join-Path $root "plugins\peripheral-battery"
$manifest = Get-Content (Join-Path $pluginSrc "plugin.json") -Raw -Encoding UTF8 | ConvertFrom-Json
$pluginId = $manifest.id
$version = $manifest.version

if ($Mode -eq "local-install") {
    $cliCmd = Get-Command pecofence-cli -ErrorAction SilentlyContinue
    $cli = if ($cliCmd) { $cliCmd.Source } else { Join-Path ((Get-AppxPackage *PecoFence*).InstallLocation) "pecofence-cli.exe" }
    if (-not (Test-Path $cli)) { throw "pecofence-cli.exe not found" }
    $pecoData = (& $cli paths | ConvertFrom-Json).configDir
    $destBase = Join-Path $pecoData "plugins\$pluginId"
    $destVer = Join-Path $destBase $version
    if (Test-Path $destVer) { Remove-Item $destVer -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $destVer | Out-Null
    Copy-Item -Path (Join-Path $pluginSrc "*") -Destination $destVer -Recurse -Force
    # Write UTF-8 without BOM so PecoFence host reads exact version folder name
    [System.IO.File]::WriteAllText((Join-Path $destBase "current.txt"), $version, (New-Object System.Text.UTF8Encoding($false)))
    Write-Host "Synced plugin files ($version) to $destVer" -ForegroundColor Green
    exit 0
}

# test-feed 模式：构建符合 PecoFence 官方结构的本地测试源
$feedOut = Join-Path $root "scratch_feed"
$repoTemp = Join-Path $feedOut "repo\plugins\$pluginId"
New-Item -ItemType Directory -Force -Path $repoTemp | Out-Null
Copy-Item -Path (Join-Path $pluginSrc "*") -Destination $repoTemp -Recurse -Force

$buildIndex = Join-Path $feedOut "build-index.py"
if (-not (Test-Path $buildIndex)) {
    Invoke-WebRequest -Uri "https://raw.githubusercontent.com/DayuanJiang/PecoFence-plugins/main/tools/build-index.py" -OutFile $buildIndex -TimeoutSec 10
}

$serveDir = Join-Path $feedOut "www"
New-Item -ItemType Directory -Force -Path $serveDir | Out-Null
$localCommit = "0000000000000000000000000000000000000001"
python $buildIndex --out $serveDir --plugin $repoTemp --serial 100 --commit $localCommit
if ($LASTEXITCODE -ne 0) { throw "build-index.py failed" }

Write-Host "Local test feed ready at http://127.0.0.1:$FeedPort/index.json" -ForegroundColor Green
Write-Host "Run a test PecoFence instance in another terminal:" -ForegroundColor Cyan
Write-Host "  `$env:PECOFENCE_INSTANCE = 'plugin-test'"
Write-Host "  `$env:PECOFENCE_PLUGINS_URL = 'http://127.0.0.1:$FeedPort/index.json'"
Write-Host "  & `"`$((Get-AppxPackage *PecoFence*).InstallLocation)\pecofence.exe`""
Write-Host "Serving now (Ctrl+C to stop)..."
python -m http.server $FeedPort --bind 127.0.0.1 --directory $serveDir
