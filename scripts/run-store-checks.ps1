$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$pluginDir = Join-Path $root "plugins\battery-monitor"
$manifest = Get-Content (Join-Path $pluginDir "plugin.json") -Raw -Encoding UTF8 | ConvertFrom-Json
$layer = [string]$manifest.layer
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

Write-Host "=== 1. Running PecoFence-plugins tools/check.py (layer=$layer) ===" -ForegroundColor Cyan
$fakeRepo = Join-Path $checkCache "repo"
$fakeTools = Join-Path $fakeRepo "tools"
$fakePlugin = Join-Path $fakeRepo "plugins\battery-monitor"
if (Test-Path $fakeRepo) { Remove-Item $fakeRepo -Recurse -Force }
New-Item -ItemType Directory -Force -Path $fakeTools, $fakePlugin | Out-Null
Copy-Item -Path (Join-Path $pluginDir "*") -Destination $fakePlugin -Recurse -Force
Copy-Item -Path $agentsMd -Destination (Join-Path $fakeRepo "AGENTS.md") -Force
Copy-Item -Path $checkPy -Destination (Join-Path $fakeTools "check.py") -Force
Copy-Item -Path $webCheckPy -Destination (Join-Path $fakeTools "web-check.py") -Force

Push-Location $fakeRepo
try {
    python "tools\check.py" "plugins/battery-monitor" --pr-author dvcob-cl
    if ($LASTEXITCODE -ne 0) {
        throw "check.py reported failure!"
    }
} finally {
    Pop-Location
}

if ($layer -eq "light") {
    Write-Host "`n=== 2. Running Light Layer Static & Sandbox Simulation Checks ===" -ForegroundColor Cyan
    $mainJsPath = Join-Path $pluginDir "main.js"
    $sizeBytes = (Get-Item $mainJsPath).Length
    if ($sizeBytes -gt 200 * 1024) {
        throw "main.js exceeds 200 KB light-layer limit ($sizeBytes bytes)"
    }
    $mainContent = Get-Content $mainJsPath -Raw -Encoding UTF8
    if ($mainContent -match "\b(document|window|localStorage)\.") {
        throw "main.js uses Web DOM globals (document/window/localStorage) unavailable in QuickJS light layer"
    }
    Write-Host "Static Light-Layer hygiene PASSED (size: $sizeBytes bytes <= 200 KB)." -ForegroundColor Green

    $nodeCmd = Get-Command node -ErrorAction SilentlyContinue
    if ($nodeCmd) {
        $simScript = Join-Path $checkCache "sim_light.js"
        @"
const fs = require('fs');
const vm = require('vm');
const code = fs.readFileSync(process.argv[2], 'utf8');
const handlers = {};
const views = [];
let nextTimer = 1;
const pf = {
  lang: 'zh-CN',
  theme: 'dark',
  fence: { id: 'sim-fence-1234', width: 422, height: 320 },
  settings: { pollSeconds: 15, lowThreshold: 20, enableNotify: true, notifySound: false, density: 'auto', showHostBattery: true },
  time: { now: () => Date.now(), format: () => '12:00' },
  data: { read: async () => null, write: async () => null, remove: async () => null, list: async () => [] },
  notify: () => {},
  every: () => nextTimer++,
  after: () => nextTimer++,
  cancel: () => {},
  on: (ev, fn) => { handlers[ev] = handlers[ev] || []; handlers[ev].push(fn); },
  show: (view) => {
    if (!view || !Array.isArray(view.rows)) throw new Error('view.rows missing');
    if (view.rows.length > 300) throw new Error('rows > 300');
    if (typeof view.caption === 'string' && view.caption.length > 24) throw new Error('caption > 24 chars: ' + view.caption);
    if (Array.isArray(view.menu) && view.menu.length > 8) throw new Error('menu > 8');
    let totalSteps = 0;
    for (const r of view.rows) {
      if (Array.isArray(r.cells)) {
        for (const c of r.cells) {
          if (c.fill !== undefined && typeof c.fill !== 'boolean') {
            throw new Error('cell.fill must be boolean, got: ' + JSON.stringify(c.fill));
          }
        }
      }
      if (r.canvas && Array.isArray(r.canvas.draw)) {
        totalSteps += r.canvas.draw.length;
        if (r.canvas.draw.length > 1000) throw new Error('canvas.draw > 1000');
      }
    }
    if (totalSteps > 1000) throw new Error('total canvas steps > 1000: ' + totalSteps);
    views.push({ rows: view.rows.length, steps: totalSteps, caption: view.caption || '' });
  },
  http: {
    get: async (url) => {
      if (url.includes('/api/devices')) {
        return {
          status: 200,
          body: JSON.stringify({
            updatedAt: Date.now(),
            devices: [
              { id: 'hid:1532:00b3', name: 'Razer HyperPolling', vendor: 'Razer', kind: 'mouse', transport: '2.4g', capacity: 95, charging: false, status: 'online', readingAgeSec: 1, estimatedMinutesLeft: 1800, sparkline: [98,96,95] },
              { id: 'hid:1532:0555', name: 'Razer BlackShark V2 Pro', vendor: 'Razer', kind: 'headset', transport: '2.4g', capacity: 18, charging: false, status: 'online', readingAgeSec: 5, estimatedMinutesLeft: 210, sparkline: [25,20,18] },
              { id: 'hid:37d7:2502', name: 'Flydigi APEX 6', vendor: 'Flydigi', kind: 'controller', transport: '2.4g', capacity: 100, charging: true, status: 'online', readingAgeSec: 0, sparkline: [90,100] },
              { id: 'hid:36b0:3002', name: 'EVO80 2.4G', vendor: 'RDMCTMZT', kind: 'keyboard', transport: '2.4g', capacity: null, charging: null, status: 'unsupported', connectionState: 'active', readingAgeSec: 2, sparkline: [] }
            ],
            hostBattery: null
          })
        };
      }
      if (url.includes('/history')) {
        return { status: 200, body: JSON.stringify({ points: [{ t: Date.now() - 3600000, c: 98 }, { t: Date.now(), c: 95 }] }) };
      }
      if (url.includes('/api/scan/status')) {
        return { status: 200, body: JSON.stringify({ active: false, remainingSec: 0, probedDevices: 0, candidates: [] }) };
      }
      return { status: 404, body: '{}' };
    },
    post: async (url) => {
      if (url.includes('/api/devices')) {
        return pf.http.get('/api/devices');
      }
      return { status: 200, body: JSON.stringify({ ok: true, sessionId: 'sim', durationSec: 30 }) };
    }
  }
};
(async () => {
  vm.runInNewContext(code, { pf, Promise, JSON, Math, String, Number, Array, Object, Date, parseInt, encodeURIComponent, console });
  for (const fn of (handlers.start || [])) fn();
  await new Promise(r => setTimeout(r, 40));
  for (const fn of (handlers.click || [])) fn({ id: 'card:hid:1532:00b3' });
  await new Promise(r => setTimeout(r, 30));
  for (const fn of (handlers.click || [])) fn({ id: 'r7d' });
  await new Promise(r => setTimeout(r, 20));
  for (const fn of (handlers.click || [])) fn({ id: 'scan' });
  await new Promise(r => setTimeout(r, 20));
  for (const fn of (handlers.click || [])) fn({ id: 'scan_start' });
  await new Promise(r => setTimeout(r, 20));
  for (const fn of (handlers.click || [])) fn({ id: 'back' });
  pf.theme = 'light';
  for (const fn of (handlers.theme || [])) fn('light');
  pf.lang = 'en';
  for (const fn of (handlers.lang || [])) fn('en');
  if (views.length < 4) throw new Error('expected multiple rendered views, got ' + views.length);
  const last = views[views.length - 1];
  console.log('LIGHT_SIM_OK views=' + views.length + ' lastSteps=' + last.steps + ' caption=' + JSON.stringify(last.caption));
})().catch(err => { console.error(err); process.exit(1); });
"@ | Set-Content -Path $simScript -Encoding UTF8
        & $nodeCmd.Source $simScript $mainJsPath
        if ($LASTEXITCODE -ne 0) {
            throw "Light-layer Node simulation failed!"
        }
        Write-Host "Light-Layer QuickJS contract & canvas steps simulation PASSED." -ForegroundColor Green
    } else {
        Write-Host "Node.js not found; skipped QuickJS runtime contract simulation." -ForegroundColor Yellow
    }
    exit 0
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
    Write-Host "Playwright not installed locally; running static CSP check instead." -ForegroundColor Yellow
    $html = Get-Content (Join-Path $pluginDir "index.html") -Raw -Encoding UTF8
    if ($html -match "(?is)<style\b|\sstyle\s*=|\son[a-z]+\s*=|<script(?![^>]*\bsrc=)[^>]*>\s*\S") {
        throw "Static CSP check failed: inline script/style/handler detected in index.html"
    }
    Write-Host "Static CSP check PASSED." -ForegroundColor Green
}
