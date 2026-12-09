$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$pluginDir = Join-Path $root "plugins\peripheral-battery"
$checkCache = Join-Path $env:TEMP "pecofence-store-tools"
New-Item -ItemType Directory -Force -Path $checkCache | Out-Null

$checkPy = Join-Path $checkCache "check.py"
$webCheckPy = Join-Path $checkCache "web-check.py"
$agentsMd = Join-Path $checkCache "AGENTS.md"

if (-not (Test-Path $checkPy)) {
    Invoke-WebRequest -Uri "https://raw.githubusercontent.com/DayuanJiang/PecoFence-plugins/main/tools/check.py" -OutFile $checkPy -TimeoutSec 10
}
if (-not (Test-Path $webCheckPy)) {
    Invoke-WebRequest -Uri "https://raw.githubusercontent.com/DayuanJiang/PecoFence-plugins/main/tools/web-check.py" -OutFile $webCheckPy -TimeoutSec 10
}
if (-not (Test-Path $agentsMd)) {
    Invoke-WebRequest -Uri "https://raw.githubusercontent.com/DayuanJiang/PecoFence-plugins/main/AGENTS.md" -OutFile $agentsMd -TimeoutSec 10
}

Write-Host "=== 1. Running PecoFence-plugins tools/check.py ===" -ForegroundColor Cyan
$fakeRepo = Join-Path $checkCache "repo"
$fakeTools = Join-Path $fakeRepo "tools"
$fakePlugin = Join-Path $fakeRepo "plugins\peripheral-battery"
if (Test-Path $fakeRepo) { Remove-Item $fakeRepo -Recurse -Force }
New-Item -ItemType Directory -Force -Path $fakeTools, $fakePlugin | Out-Null
Copy-Item -Path (Join-Path $pluginDir "*") -Destination $fakePlugin -Recurse -Force
Copy-Item -Path $agentsMd -Destination (Join-Path $fakeRepo "AGENTS.md") -Force
Copy-Item -Path $checkPy -Destination (Join-Path $fakeTools "check.py") -Force
Copy-Item -Path $webCheckPy -Destination (Join-Path $fakeTools "web-check.py") -Force

Push-Location $fakeRepo
try {
    python "tools\check.py" "plugins/peripheral-battery"
    if ($LASTEXITCODE -ne 0) {
        throw "check.py reported failure!"
    }
} finally {
    Pop-Location
}

Write-Host "`n=== 2. Checking Playwright availability for web-check.py ===" -ForegroundColor Cyan
$hasPw = $false
try {
    python -c "import playwright" 2>$null
    if ($LASTEXITCODE -eq 0) { $hasPw = $true }
} catch {}

if ($hasPw) {
    Push-Location $fakeRepo
    try {
        python "tools\web-check.py" "plugins/peripheral-battery"
        if ($LASTEXITCODE -ne 0) { throw "web-check.py reported failure!" }
    } finally {
        Pop-Location
    }
} else {
    Write-Host "Playwright not installed locally; running static CSP & JS hygiene checks instead." -ForegroundColor Yellow
    $html = Get-Content (Join-Path $pluginDir "index.html") -Raw -Encoding UTF8
    if ($html -match "(?is)<style\b|\sstyle\s*=|\son[a-z]+\s*=|<script(?![^>]*\bsrc=)[^>]*>\s*\S") {
        throw "Static CSP check failed: inline script/style/handler detected in index.html"
    }
    Write-Host "Static CSP check PASSED (zero inline script, style, or on* handlers)." -ForegroundColor Green
}

Write-Host "`n=== 3. Running Headless Edge Feature-Isolation & Circuit-Breaker Checks ===" -ForegroundColor Cyan
$edge = "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe"
if (-not (Test-Path $edge)) {
    Write-Host "Edge not found; skipping headless UI isolation check." -ForegroundColor Yellow
    exit 0
}

$isoDir = Join-Path $checkCache "isolation"
New-Item -ItemType Directory -Force -Path $isoDir | Out-Null
$pluginUriBase = "file:///" + $pluginDir.Replace("\", "/")
$mockJs = Join-Path $isoDir "mock.js"
@"
window.__uncaughtErrors = [];
window.addEventListener("error", function (e) { window.__uncaughtErrors.push(e.message || String(e)); });
window.pf = {
  lang: "zh-CN",
  theme: "dark",
  fence: { id: "iso-fence", width: 420, height: 320 },
  settings: { pollSeconds: 60, lowThreshold: 20, enableNotify: true, enablePersonalize: true, density: "auto", showHostBattery: true },
  on: function () {},
  http: {
    get: async function (url) {
      if (url.indexOf("/api/devices") >= 0) {
        return {
          status: 200,
          body: JSON.stringify({
            updatedAt: Date.now(),
            devices: [
              { id: "hid:1532:00b3", name: "Razer Mouse", vendor: "Razer", kind: "mouse", transport: "2.4g", driver: "razer", capacity: 97, charging: false, status: "online", readingAgeSec: 2, sparkline: [98,97] }
            ],
            hostBattery: null
          })
        };
      }
      return { status: 404, body: "{}" };
    },
    post: async function () { return { status: 200, body: "{}" }; }
  },
  data: { read: async function () { return null; }, write: async function () {} },
  notify: async function () {}
};
"@ | Set-Content -Path $mockJs -Encoding UTF8

# 3A: 纯主体运行（完全剥离所有 features/*.js 与 main.js）
$coreOnlyHtml = Join-Path $isoDir "core_only.html"
@"
<!DOCTYPE html>
<html><head><meta charset="utf-8" /><link rel="stylesheet" href="$pluginUriBase/styles/base.css" /></head>
<body class="theme-dark">
  <div id="app" class="app-shell">
    <header class="topbar"><div class="topbar-left"><span class="status-dot" id="daemon-dot"></span><span class="topbar-title" id="topbar-title"></span><span class="topbar-meta" id="topbar-meta"></span></div><div class="topbar-actions" id="topbar-actions"><button type="button" class="icon-btn" id="btn-scan">+</button><button type="button" class="icon-btn" id="btn-refresh">R</button></div></header>
    <main id="main-content" class="main-content"><div id="offline-banner" class="offline-card hidden"></div><div id="cards-grid" class="cards-grid"></div><section id="detail-panel" class="detail-panel hidden"></section><section id="scan-panel" class="scan-panel hidden"></section></main>
    <div id="modal-backdrop" class="modal-backdrop hidden"><div id="modal-box" class="modal-box"></div></div>
  </div>
  <div id="iso-report"></div>
  <script src="mock.js"></script>
  <script src="$pluginUriBase/core/i18n.js"></script>
  <script src="$pluginUriBase/core/module-registry.js"></script>
  <script src="$pluginUriBase/core/api-client.js"></script>
  <script src="$pluginUriBase/core/store.js"></script>
  <script src="$pluginUriBase/core/charts.js"></script>
  <script src="$pluginUriBase/core/scan-wizard.js"></script>
  <script src="$pluginUriBase/core/dashboard.js"></script>
  <script>
    setTimeout(function () {
      var cards = document.querySelectorAll("#cards-grid .device-card").length;
      document.getElementById("iso-report").textContent = "CORE_ONLY_CARDS=" + cards + ";ERRORS=" + window.__uncaughtErrors.length;
    }, 600);
  </script>
</body></html>
"@ | Set-Content -Path $coreOnlyHtml -Encoding UTF8

$prevEap = $ErrorActionPreference
$ErrorActionPreference = "Continue"
$dom1 = & $edge --headless --disable-gpu --disable-extensions --log-level=3 --virtual-time-budget=1800 --dump-dom ("file:///" + $coreOnlyHtml.Replace("\", "/")) 2>$null | Out-String
$ErrorActionPreference = $prevEap
if ($dom1 -notmatch "CORE_ONLY_CARDS=1;ERRORS=0") {
    throw "Core-only isolation check failed! Output snippet: $($dom1.Substring([Math]::Max(0, $dom1.Length - 400)))"
}
Write-Host "Isolation Check A (zero feature modules loaded): PASS (CORE_ONLY_CARDS=1, ERRORS=0)" -ForegroundColor Green

# 3B: 注入故意抛错附加模块，验证 3 次触发后自动熔断 (degraded=true) 且主体仍正常工作
$faultHtml = Join-Path $isoDir "fault_breaker.html"
@"
<!DOCTYPE html>
<html><head><meta charset="utf-8" /><link rel="stylesheet" href="$pluginUriBase/styles/base.css" /></head>
<body class="theme-dark">
  <div id="app" class="app-shell">
    <header class="topbar"><div class="topbar-left"><span class="status-dot" id="daemon-dot"></span><span class="topbar-title" id="topbar-title"></span><span class="topbar-meta" id="topbar-meta"></span></div><div class="topbar-actions" id="topbar-actions"><button type="button" class="icon-btn" id="btn-scan">+</button><button type="button" class="icon-btn" id="btn-refresh">R</button></div></header>
    <main id="main-content" class="main-content"><div id="offline-banner" class="offline-card hidden"></div><div id="cards-grid" class="cards-grid"></div><section id="detail-panel" class="detail-panel hidden"></section><section id="scan-panel" class="scan-panel hidden"></section></main>
    <div id="modal-backdrop" class="modal-backdrop hidden"><div id="modal-box" class="modal-box"></div></div>
  </div>
  <div id="iso-report"></div>
  <script src="mock.js"></script>
  <script src="$pluginUriBase/core/i18n.js"></script>
  <script src="$pluginUriBase/core/module-registry.js"></script>
  <script src="$pluginUriBase/core/api-client.js"></script>
  <script src="$pluginUriBase/core/store.js"></script>
  <script src="$pluginUriBase/core/charts.js"></script>
  <script src="$pluginUriBase/core/scan-wizard.js"></script>
  <script>
    window.PecoBatteryFeatures.register("faulty-test-addon", function () {
      return {
        transformDevices: function () { throw new Error("simulated failure"); }
      };
    });
  </script>
  <script src="$pluginUriBase/features/responsive-layout.js"></script>
  <script src="$pluginUriBase/core/dashboard.js"></script>
  <script>
    setTimeout(function () {
      window.PecoBatteryFeatures.runTransform("transformDevices", []);
      window.PecoBatteryFeatures.runTransform("transformDevices", []);
      window.PecoBatteryFeatures.runTransform("transformDevices", []);
      var st = window.PecoBatteryFeatures.getStatus().find(function (m) { return m.name === "faulty-test-addon"; });
      var cards = document.querySelectorAll("#cards-grid .device-card").length;
      document.getElementById("iso-report").textContent = "FAULT_CARDS=" + cards + ";DEGRADED=" + (st && st.degraded) + ";ERRORS=" + window.__uncaughtErrors.length;
    }, 600);
  </script>
</body></html>
"@ | Set-Content -Path $faultHtml -Encoding UTF8

$prevEap2 = $ErrorActionPreference
$ErrorActionPreference = "Continue"
$dom2 = & $edge --headless --disable-gpu --disable-extensions --log-level=3 --virtual-time-budget=1800 --dump-dom ("file:///" + $faultHtml.Replace("\", "/")) 2>$null | Out-String
$ErrorActionPreference = $prevEap2
if ($dom2 -notmatch "FAULT_CARDS=1;DEGRADED=true;ERRORS=0") {
    throw "Circuit-breaker isolation check failed! Output snippet: $($dom2.Substring([Math]::Max(0, $dom2.Length - 400)))"
}
Write-Host "Isolation Check B (faulty addon circuit breaker): PASS (FAULT_CARDS=1, DEGRADED=true, ERRORS=0)" -ForegroundColor Green
