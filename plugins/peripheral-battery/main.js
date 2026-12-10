// PecoFence Light Layer Plugin v2.0.1 — Peripheral Battery Monitor
// Zero WebView2 / Zero external heavy runtime: renders native canvas card grid + charts via PecoFence QuickJS.
"use strict";

const DAEMON_BASE = "http://127.0.0.1:19215";
const RELEASE_URL = "https://github.com/dvcob-cl/pecofence-battery-widget/releases/latest";
const PREFS_DATA_FILE = "prefs.json";
const LOW_COOLDOWN_MS = 30 * 60 * 1000;

const I18N = {
  "zh-CN": {
    title: "外设电量监控",
    onlineCount: "{0} 台在线",
    daemonOffline: "采集服务未启动",
    daemonHint: "下载并运行 PecoBatteryDaemonNative.exe 后将自动配置开机自启并实时连接 (19215)",
    downloadDaemon: "下载采集服务",
    retryConnect: "重试连接",
    noDevices: "暂无已连接外设",
    noDevicesHint: "可点击右上角 + 运行 30 秒按键探测向导",
    asleepHiddenHint: "已隐藏 {0} 台休眠/待机外设（连接唤醒后自动显示，点击临时查看）",
    showAsleepMenu: "显示休眠外设 ({0})",
    hideAsleepMenu: "隐藏休眠外设",
    charging: "充电中",
    etaPrefix: "预计可用 ",
    etaUnknown: "估算采集中",
    sleep: "休眠或关机",
    activeNoBat: "按键工作中 (无电量接口)",
    idleNoBat: "仅接收器待机",
    justNow: "刚刚",
    secAgo: "{0}秒前",
    minAgo: "{0}分钟前",
    hourAgo: "{0}小时前",
    back: "返回",
    scanTitle: "无线外设探测向导 (30s)",
    scanStart: "开始扫描",
    scanAbort: "停止扫描",
    scanIdle: "点击「开始扫描」后，连续按压外设按键或移动鼠标，捕获未知 HID 协议包。",
    scanRunning: "正在被动监听 HID 通道… 请操作目标无线外设（已探测 {0} 秒）",
    scanDone: "扫描完成",
    hideDev: "隐藏此设备",
    unhideAll: "显示全部隐藏设备 ({0})",
    refreshNow: "立即刷新",
    openScan: "探测未知外设 (30s)",
    viewDetail: "详情: {0}",
    lastCharged: "上次充满: {0}",
    drainRate: "平均功耗: {0}%/h",
    trendTitle: "{0} 电量曲线 ({1})",
    noHistory: "暂无该时间段历史采样点，保持外设在线后会自动记录。",
    lowTitle: "外设低电量提醒",
    lowBody: "{0} 当前电量仅剩 {1}%",
    hostName: "本机电池",
    tipScan: "打开 30 秒未知外设探测向导",
    tipRefresh: "立即重新扫描外设",
    tipDetail: "点击查看 {0} 详情与历史曲线",
  },
  en: {
    title: "Peripheral Battery",
    onlineCount: "{0} online",
    daemonOffline: "Collector Offline",
    daemonHint: "Download & run PecoBatteryDaemonNative.exe once; it registers autostart and connects locally (19215)",
    downloadDaemon: "Download Collector",
    retryConnect: "Retry",
    noDevices: "No connected peripherals",
    noDevicesHint: "Click + at the top right to run the 30s probe wizard",
    asleepHiddenHint: "{0} asleep/idle peripheral(s) hidden until connected (click to preview)",
    showAsleepMenu: "Show asleep devices ({0})",
    hideAsleepMenu: "Hide asleep devices",
    charging: "Charging",
    etaPrefix: "Est. ",
    etaUnknown: "Sampling…",
    sleep: "Asleep / Off",
    activeNoBat: "Active (No battery report)",
    idleNoBat: "Dongle idle",
    justNow: "Just now",
    secAgo: "{0}s ago",
    minAgo: "{0}m ago",
    hourAgo: "{0}h ago",
    back: "Back",
    scanTitle: "Wireless Device Probe (30s)",
    scanStart: "Start Scan",
    scanAbort: "Stop",
    scanIdle: "Click Start Scan, then press keys or move mouse on the target peripheral.",
    scanRunning: "Listening on HID channels… operate your peripheral ({0}s elapsed)",
    scanDone: "Scan finished",
    hideDev: "Hide device",
    unhideAll: "Show hidden devices ({0})",
    refreshNow: "Refresh now",
    openScan: "Probe unknown device (30s)",
    viewDetail: "Detail: {0}",
    lastCharged: "Last charged: {0}",
    drainRate: "Drain rate: {0}%/h",
    trendTitle: "{0} Battery Trend ({1})",
    noHistory: "No samples yet for this range. Keep the device active to record history.",
    lowTitle: "Low Peripheral Battery",
    lowBody: "{0} is at {1}%",
    hostName: "Host Battery",
    tipScan: "Open 30s probe wizard",
    tipRefresh: "Refresh all peripherals now",
    tipDetail: "Click to inspect {0} history chart",
  },
};

function txt(key) {
  const isZh = String(pf.lang || "").toLowerCase().indexOf("zh") === 0;
  const pack = isZh ? I18N["zh-CN"] : I18N.en;
  let s = pack[key] || I18N.en[key] || key;
  for (let i = 1; i < arguments.length; i++) {
    s = s.replace("{" + (i - 1) + "}", String(arguments[i]));
  }
  return s;
}

function isZhLang() {
  return String(pf.lang || "").toLowerCase().indexOf("zh") === 0;
}

// ---------------------------------------------------------------------------
// State & Preferences
// ---------------------------------------------------------------------------
const state = {
  view: "grid", // "grid" | "detail" | "scan"
  selectedId: null,
  historyRange: "24h", // "24h" | "7d"
  historyPoints: [],
  devices: [],
  hostBattery: null,
  fallbackHostBattery: null,
  updatedAt: 0,
  daemonOnline: false,
  busy: false,
  hiddenIds: {},
  aliases: {},
  tempShowAsleep: false,
  hiddenAsleepCount: 0,
  isHovered: false,
  leaveTimerId: null,
  bootRetryScheduled: false,
  bootRetryTimerId: null,
  scanState: { active: false, done: false, remainingSec: 30, probedDevices: 0, candidates: [] },
  scanTimerId: null,
  pollTimerId: null,
  lastRenderedJson: "",
  notifiedAt: {},
};

// ---------------------------------------------------------------------------
// Modular Registry (isolates auxiliary modules cleanly)
// ---------------------------------------------------------------------------
const FeatureRegistry = {
  modules: [],
  register(name, fn) {
    this.modules.push({ name: name, fn: fn });
  },
  runHook(data) {
    for (let i = 0; i < this.modules.length; i++) {
      try {
        this.modules[i].fn(data);
      } catch (_) {}
    }
  },
};

// Module 1: Low-Battery Desktop Notification
FeatureRegistry.register("low-battery-notify", function (devices) {
  const s = pf.settings || {};
  if (s.enableNotify === false) return;
  const threshold = Math.max(5, Math.min(95, Number(s.lowThreshold) || 20));
  const now = pf.time.now();

  for (let i = 0; i < devices.length; i++) {
    const dev = devices[i];
    if (!dev || dev.status !== "online" || dev.charging) continue;
    if (typeof dev.capacity !== "number") continue;
    if (dev.capacity <= threshold) {
      const prev = state.notifiedAt[dev.id] || 0;
      if (now - prev >= LOW_COOLDOWN_MS) {
        state.notifiedAt[dev.id] = now;
        try {
          pf.notify(txt("lowTitle"), txt("lowBody", displayName(dev), dev.capacity), {
            sound: !!s.notifySound,
          });
        } catch (_) {}
      }
    } else if (dev.capacity >= threshold + 5) {
      delete state.notifiedAt[dev.id];
    }
  }
});

// ---------------------------------------------------------------------------
// Formatting & Theme Helpers
// ---------------------------------------------------------------------------
function getPalette() {
  const isLight = String(pf.theme || "").toLowerCase() === "light";
  if (isLight) {
    return {
      cardBg: "#f3f6fb",
      cardBorder: "#d2dce9",
      cardBorderAlert: "#ef4444",
      cardBgMuted: "#edf1f7",
      divider: "#dde5f0",
      ringTrack: "#d8e2ef",
      textMain: "#0f172a",
      textSub: "#475569",
      textDim: "#64748b",
      green: "#16a34a",
      orange: "#d97706",
      red: "#dc2626",
      blue: "#0284c7",
      purple: "#7c3aed",
      gray: "#94a3b8",
    };
  }
  return {
    cardBg: "#182130",
    cardBorder: "#2a364b",
    cardBorderAlert: "#ef4444",
    cardBgMuted: "#131a26",
    divider: "#243044",
    ringTrack: "#2f3b50",
    textMain: "#eef3fb",
    textSub: "#94a3b8",
    textDim: "#64748b",
    green: "#22c55e",
    orange: "#f59e0b",
    red: "#ef4444",
    blue: "#38bdf8",
    purple: "#a78bfa",
    gray: "#64748b",
  };
}

function kindIcon(kind) {
  switch (kind) {
    case "mouse": return "🖱";
    case "keyboard": return "⌨";
    case "headset": return "🎧";
    case "controller": return "🎮";
    case "host": return "💻";
    default: return "🔋";
  }
}

function displayName(dev) {
  if (!dev) return "";
  if (state.aliases[dev.id]) return state.aliases[dev.id];
  return dev.name || dev.id || "Device";
}

function clipText(str, maxVisualUnits) {
  if (!str) return "";
  let units = 0;
  let out = "";
  for (let i = 0; i < str.length; i++) {
    const ch = str.charAt(i);
    const code = str.charCodeAt(i);
    const w = code > 127 ? 1.85 : 1.0;
    if (units + w > maxVisualUnits) {
      return out + "…";
    }
    units += w;
    out += ch;
  }
  return out;
}

function formatAge(sec) {
  if (typeof sec !== "number" || sec < 0) return "";
  if (sec < 6) return txt("justNow");
  if (sec < 60) return txt("secAgo", Math.floor(sec));
  if (sec < 3600) return txt("minAgo", Math.floor(sec / 60));
  return txt("hourAgo", Math.floor(sec / 3600));
}

function formatEta(minutes) {
  if (typeof minutes !== "number" || minutes <= 0) return "";
  const totalMin = Math.round(minutes);
  const h = Math.floor(totalMin / 60);
  const m = totalMin % 60;
  if (isZhLang()) {
    if (h > 0 && m > 0) return txt("etaPrefix") + h + "小时" + m + "分";
    if (h > 0) return txt("etaPrefix") + h + "小时";
    return txt("etaPrefix") + m + "分钟";
  }
  if (h > 0 && m > 0) return txt("etaPrefix") + h + "h " + m + "m";
  if (h > 0) return txt("etaPrefix") + h + "h";
  return txt("etaPrefix") + m + "m";
}

function formatClock(ms) {
  if (typeof ms !== "number" || ms <= 0) return "-";
  const d = new Date(ms);
  const mm = String(d.getMonth() + 1).padStart(2, "0");
  const dd = String(d.getDate()).padStart(2, "0");
  const hh = String(d.getHours()).padStart(2, "0");
  const mi = String(d.getMinutes()).padStart(2, "0");
  return mm + "-" + dd + " " + hh + ":" + mi;
}

function statusMeta(dev, pal) {
  if (dev.status === "online") {
    if (dev.charging) {
      return { color: pal.blue, textColor: pal.blue, line1: txt("charging") };
    }
    const thr = Math.max(5, Math.min(95, Number((pf.settings || {}).lowThreshold) || 20));
    const cap = typeof dev.capacity === "number" ? dev.capacity : 0;
    const c = cap <= thr ? pal.red : cap <= 50 ? pal.orange : pal.green;
    const tLabel = String(dev.transport || "2.4g").toUpperCase();
    return { color: c, textColor: pal.textSub, line1: tLabel };
  }
  if (dev.status === "unsupported") {
    if (dev.connectionState === "active") {
      return { color: pal.purple, textColor: pal.purple, line1: txt("activeNoBat") };
    }
    return { color: pal.gray, textColor: pal.textDim, line1: txt("idleNoBat") };
  }
  return { color: pal.gray, textColor: pal.textDim, line1: txt("sleep") };
}

function isDeviceConnected(dev) {
  if (!dev) return false;
  return dev.status === "online" || dev.connectionState === "active";
}

function getVisibleDevices() {
  const s = pf.settings || {};
  const hideAsleep = s.hideAsleep !== false && !state.tempShowAsleep;
  const list = [];
  let asleepFiltered = 0;

  for (let i = 0; i < state.devices.length; i++) {
    const d = state.devices[i];
    if (!d || state.hiddenIds[d.id]) continue;
    if (hideAsleep && !isDeviceConnected(d)) {
      asleepFiltered++;
      continue;
    }
    list.push(d);
  }
  state.hiddenAsleepCount = asleepFiltered;

  const hb = state.daemonOnline ? state.hostBattery : state.fallbackHostBattery;
  if (s.showHostBattery !== false && hb && typeof hb.capacity === "number") {
    const hostDev = {
      id: "host:battery",
      name: txt("hostName"),
      vendor: "SYSTEM",
      kind: "host",
      transport: "acpi",
      capacity: hb.capacity,
      charging: !!hb.charging,
      status: "online",
      connectionState: "connected",
      readingAgeSec: 0,
      estimatedMinutesLeft: hb.estimatedMinutesLeft || null,
      sparkline: [hb.capacity],
    };
    if (!state.hiddenIds[hostDev.id]) list.push(hostDev);
  }
  return list;
}

function countOnline(list) {
  let n = 0;
  for (let i = 0; i < list.length; i++) {
    if (list[i].status === "online" || list[i].connectionState === "active") n++;
  }
  return n;
}

// ---------------------------------------------------------------------------
// Canvas Geometry Helpers (step-budget safe, zero undefined keys)
// ---------------------------------------------------------------------------
function drawRingArc(steps, cx, cy, r, pct, segCount, fgColor, trackColor, strokeW) {
  steps.push({ circle: [Math.round(cx), Math.round(cy), r], color: trackColor, width: strokeW });
  if (typeof pct !== "number" || pct <= 0) return;
  if (pct >= 99.5) {
    steps.push({ circle: [Math.round(cx), Math.round(cy), r], color: fgColor, width: strokeW });
    return;
  }
  const clamped = Math.max(0, Math.min(100, pct));
  const totalAngle = (clamped / 100) * Math.PI * 2;
  const activeSegs = Math.max(2, Math.round((clamped / 100) * segCount));
  const startA = -Math.PI / 2;

  for (let i = 0; i < activeSegs; i++) {
    const a1 = startA + (i / activeSegs) * totalAngle;
    const a2 = startA + ((i + 1) / activeSegs) * totalAngle;
    steps.push({
      line: [
        Math.round((cx + Math.cos(a1) * r) * 10) / 10,
        Math.round((cy + Math.sin(a1) * r) * 10) / 10,
        Math.round((cx + Math.cos(a2) * r) * 10) / 10,
        Math.round((cy + Math.sin(a2) * r) * 10) / 10,
      ],
      color: fgColor,
      width: strokeW,
    });
  }
}

function drawSparkline(steps, x, y, w, h, points, color) {
  if (!Array.isArray(points) || points.length === 0) {
    steps.push({ line: [x, y + h - 2, x + w, y + h - 2], color: color, width: 1.5 });
    return;
  }
  if (points.length === 1) {
    const py = y + h - Math.max(2, Math.min(h - 2, (points[0] / 100) * h));
    steps.push({ line: [x, Math.round(py), x + w, Math.round(py)], color: color, width: 1.8 });
    return;
  }
  const maxPts = 8;
  const sampled = [];
  if (points.length <= maxPts) {
    for (let i = 0; i < points.length; i++) sampled.push(points[i]);
  } else {
    for (let i = 0; i < maxPts; i++) {
      const idx = Math.round((i / (maxPts - 1)) * (points.length - 1));
      sampled.push(points[idx]);
    }
  }
  let minV = 100;
  let maxV = 0;
  for (let i = 0; i < sampled.length; i++) {
    if (sampled[i] < minV) minV = sampled[i];
    if (sampled[i] > maxV) maxV = sampled[i];
  }
  const span = Math.max(12, maxV - minV);
  const padMin = Math.max(0, minV - span * 0.15);
  const padMax = Math.min(100, maxV + span * 0.15);
  const normSpan = Math.max(10, padMax - padMin);

  for (let i = 0; i < sampled.length - 1; i++) {
    const x1 = x + (i / (sampled.length - 1)) * w;
    const x2 = x + ((i + 1) / (sampled.length - 1)) * w;
    const y1 = y + h - ((sampled[i] - padMin) / normSpan) * h;
    const y2 = y + h - ((sampled[i + 1] - padMin) / normSpan) * h;
    steps.push({
      line: [Math.round(x1), Math.round(y1), Math.round(x2), Math.round(y2)],
      color: color,
      width: 1.8,
    });
  }
}

function drawSingleCard(steps, dev, x, y, cardW, cardH, density, maxArcSegs, thr, pal) {
  const meta = statusMeta(dev, pal);
  const isOnline = dev.status === "online";
  const isLow = isOnline && !dev.charging && typeof dev.capacity === "number" && dev.capacity <= thr;

  steps.push({
    rect: [x, y, cardW, cardH],
    fill: isOnline || dev.connectionState === "active" ? pal.cardBg : pal.cardBgMuted,
    color: isLow ? pal.cardBorderAlert : pal.cardBorder,
    width: 1,
    radius: 10,
  });

  const maxTitleChars = Math.max(8, Math.floor((cardW - 56) / 7.5));
  steps.push({
    text: kindIcon(dev.kind) + " " + clipText(displayName(dev), maxTitleChars),
    at: [x + 10, y + 9],
    color: isOnline ? pal.textMain : pal.textSub,
    size: 12,
    bold: true,
  });
  steps.push({
    text: "···",
    at: [x + cardW - 24, y + 9],
    color: pal.textDim,
    size: 12,
  });

  const r = density === "compact" ? 18 : 20;
  const cx = x + 12 + r + 2;
  const cy = y + 31 + r + 2;
  const ringPct = isOnline && typeof dev.capacity === "number"
    ? dev.capacity
    : (dev.connectionState === "active" ? 100 : 0);

  drawRingArc(steps, cx, cy, r, ringPct, maxArcSegs, meta.color, pal.ringTrack, 4.5);

  if (isOnline && typeof dev.capacity === "number") {
    const pctLabel = (dev.charging ? "⚡" : "") + dev.capacity + "%";
    const offsetX = pctLabel.length >= 4 ? -14 : pctLabel.length === 3 ? -11 : -8;
    steps.push({
      text: pctLabel,
      at: [Math.round(cx + offsetX), Math.round(cy - 6)],
      color: pal.textMain,
      size: 11,
      bold: true,
    });
  } else {
    steps.push({
      text: dev.connectionState === "active" ? "ON" : "--",
      at: [Math.round(cx - 8), Math.round(cy - 6)],
      color: meta.color,
      size: 10,
      bold: true,
    });
  }

  const rx = cx + r + 11;
  const rw = Math.max(38, x + cardW - 10 - rx);
  const maxSubChars = Math.max(7, Math.floor(rw / 6.5));

  steps.push({
    text: clipText(meta.line1, maxSubChars),
    at: [rx, y + 32],
    color: meta.textColor,
    size: 11,
    bold: dev.charging || isLow,
  });

  let line2 = "";
  if (isOnline && dev.charging) {
    line2 = dev.vendor ? String(dev.vendor) : txt("charging");
  } else if (isOnline && typeof dev.estimatedMinutesLeft === "number" && dev.estimatedMinutesLeft > 0) {
    line2 = formatEta(dev.estimatedMinutesLeft);
  } else if (isOnline) {
    line2 = txt("etaUnknown");
  } else if (dev.status === "unsupported") {
    line2 = dev.connectionState === "active" ? (dev.vendor || "HID") : txt("sleep");
  } else {
    line2 = dev.vendor || "";
  }

  steps.push({
    text: clipText(line2, maxSubChars),
    at: [rx, y + 48],
    color: pal.textDim,
    size: 10,
  });

  drawSparkline(steps, rx, y + 65, rw, 13, dev.sparkline, meta.color);

  const fy = y + cardH - 21;
  steps.push({
    line: [x + 10, fy, x + cardW - 10, fy],
    color: pal.divider,
    width: 1,
  });
  const vendorTxt = clipText(String(dev.vendor || dev.transport || "").toUpperCase(), 12);
  steps.push({
    text: vendorTxt,
    at: [x + 10, fy + 5],
    color: pal.textDim,
    size: 9,
  });
  const ageStr = isOnline || dev.connectionState === "active" ? formatAge(dev.readingAgeSec) : txt("sleep");
  const estAgeW = Math.min(60, ageStr.length * 6.5);
  steps.push({
    text: ageStr,
    at: [Math.round(x + cardW - 10 - estAgeW), fy + 5],
    color: pal.textDim,
    size: 9,
  });
}

function shortPillName(dev) {
  let n = displayName(dev);
  n = n.replace(/^(Razer|Flydigi|Logitech|Keychron|8BitDo|Sony|Nintendo)\s+/i, "");
  n = n.replace(/\s*\(2023\)|\s*Wireless\s*Dongle/ig, "");
  return clipText(n.trim(), 10);
}

function appendGridCardRows(rows, devices, showPillsStrip) {
  const pal = getPalette();
  const s = pf.settings || {};
  const density = s.density || "auto";
  const fz = pf.fence || { width: 422, height: 300 };
  const availW = Math.max(220, (fz.width || 422) - 16);

  let cols = 2;
  if (density === "compact") {
    cols = availW >= 540 ? 3 : availW >= 290 ? 2 : 1;
  } else if (density === "comfortable") {
    cols = availW >= 660 ? 3 : availW >= 360 ? 2 : 1;
  } else {
    cols = availW >= 600 ? 3 : availW >= 310 ? 2 : 1;
  }
  if (devices.length === 1) cols = 1;

  const gap = 8;
  const cardW = Math.floor((availW - gap * (cols - 1)) / cols);
  const cardH = density === "compact" ? 102 : 112;
  const maxArcSegs = devices.length <= 4 ? 22 : devices.length <= 8 ? 16 : 12;
  const thr = Math.max(5, Math.min(95, Number(s.lowThreshold) || 20));
  const rowCount = Math.ceil(devices.length / cols);

  for (let rIdx = 0; rIdx < rowCount; rIdx++) {
    const steps = [];
    const rowMenu = [];
    const sliceStart = rIdx * cols;
    const sliceEnd = Math.min(devices.length, sliceStart + cols);

    for (let j = sliceStart; j < sliceEnd; j++) {
      const col = j - sliceStart;
      const dev = devices[j];
      const cx = col * (cardW + gap);
      drawSingleCard(steps, dev, cx, 0, cardW, cardH, density, maxArcSegs, thr, pal);
      const capText = dev.status === "online" && typeof dev.capacity === "number" ? " (" + dev.capacity + "%)" : "";
      rowMenu.push({ id: "menu_dev:" + dev.id, title: txt("viewDetail", clipText(displayName(dev), 14) + capText) });
      rowMenu.push({ id: "menu_hide:" + dev.id, title: txt("hideDev") + ": " + clipText(displayName(dev), 12) });
    }

    const rowObj = {
      id: cols === 1 ? ("card:" + devices[sliceStart].id) : ("row:" + rIdx),
      hover: "event",
      canvas: { height: cardH + 4, draw: steps },
    };
    if (rIdx === 0) rowObj.pane = "cards";
    if (rowMenu.length > 0) rowObj.menu = rowMenu.slice(0, 8);
    rows.push(rowObj);
  }

  // Quick device pills strip in multi-column layout (shown on hover when hoverControls is enabled)
  if (showPillsStrip && cols >= 2 && devices.length > 0) {
    const pillCells = [];
    const maxPills = Math.min(6, devices.length);
    for (let i = 0; i < maxPills; i++) {
      const d = devices[i];
      const badge = d.status === "online" && typeof d.capacity === "number"
        ? d.capacity + "%"
        : (d.connectionState === "active" ? "ON" : "--");
      pillCells.push({
        id: "card:" + d.id,
        text: kindIcon(d.kind) + " " + shortPillName(d) + " " + badge,
        align: "center",
        fill: true,
        tip: txt("tipDetail", displayName(d)),
      });
    }
    rows.push({ id: "pills_row", hover: "event", cells: pillCells });
  }
}

// ---------------------------------------------------------------------------
// View Builders (Grid / Detail / Scan)
// ---------------------------------------------------------------------------
function buildCommonMenu(devices) {
  const menu = [];
  const maxDevs = Math.min(3, devices.length);
  for (let i = 0; i < maxDevs; i++) {
    const d = devices[i];
    const capText = d.status === "online" && typeof d.capacity === "number" ? " (" + d.capacity + "%)" : "";
    menu.push({
      id: "menu_dev:" + d.id,
      title: txt("viewDetail", clipText(displayName(d), 16) + capText),
    });
  }
  if (devices.length > 0) menu.push({ separator: true });
  menu.push({ id: "menu_scan", title: txt("openScan") });
  menu.push({ id: "menu_refresh", title: txt("refreshNow") });
  const s = pf.settings || {};
  if (s.hideAsleep !== false) {
    if (state.tempShowAsleep) {
      menu.push({ id: "toggle_asleep", title: txt("hideAsleepMenu") });
    } else if (state.hiddenAsleepCount > 0) {
      menu.push({ id: "toggle_asleep", title: txt("showAsleepMenu", state.hiddenAsleepCount) });
    }
  }
  const hiddenCount = Object.keys(state.hiddenIds).length;
  if (hiddenCount > 0) {
    menu.push({ id: "menu_unhide_all", title: txt("unhideAll", hiddenCount) });
  }
  return menu.slice(0, 8);
}

function buildCaption(devices) {
  const parts = [];
  for (let i = 0; i < devices.length && parts.length < 3; i++) {
    const d = devices[i];
    if (d.status === "online" && typeof d.capacity === "number") {
      parts.push(kindIcon(d.kind) + d.capacity + "%");
    }
  }
  if (parts.length > 0) return parts.join(" ").slice(0, 24);
  if (!state.daemonOnline) return txt("daemonOffline").slice(0, 24);
  return txt("title").slice(0, 24);
}

function buildGridView() {
  const pal = getPalette();
  const s = pf.settings || {};
  const devices = getVisibleDevices();
  const onlineN = countOnline(devices);
  const rows = [];
  const showChrome = (s.hoverControls === false) || state.isHovered || !state.daemonOnline || devices.length === 0;

  if (showChrome) {
    const headerColor = state.daemonOnline ? (onlineN > 0 ? pal.green : pal.orange) : pal.red;
    const headerText = state.daemonOnline
      ? txt("title") + "  ·  " + txt("onlineCount", onlineN)
      : txt("title") + "  ·  " + txt("daemonOffline");

    rows.push({
      id: "hdr_row",
      hover: "event",
      cells: [
        { id: "hdr_status", text: "● " + headerText, bold: true, color: headerColor, fill: true },
        { id: "scan", text: "+", width: 30, align: "center", tip: txt("tipScan"), bold: true },
        { id: "refresh", text: "↻", width: 30, align: "center", tip: txt("tipRefresh"), bold: true },
      ],
    });
  }

  if (!state.daemonOnline) {
    if (devices.length > 0) {
      appendGridCardRows(rows, devices, showChrome);
    }
    rows.push({ separator: true });
    rows.push({ id: "offline_title", hover: "event", text: txt("daemonOffline"), color: "red", bold: true, icon: "⚠" });
    rows.push({ id: "offline_hint", hover: "event", text: txt("daemonHint"), size: "small", color: "gray" });
    rows.push({
      id: "offline_actions",
      hover: "event",
      cells: [
        { id: "download_daemon", text: "⬇ " + txt("downloadDaemon"), align: "center", fill: true, color: pal.blue, bold: true },
        { id: "refresh", text: "↻ " + txt("retryConnect"), align: "center", fill: true },
      ],
    });
  } else if (devices.length === 0) {
    rows.push({ separator: true });
    rows.push({ id: "empty_title", hover: "event", text: txt("noDevices"), color: "gray", icon: "💤" });
    if (state.hiddenAsleepCount > 0) {
      rows.push({ id: "toggle_asleep", hover: "event", text: txt("asleepHiddenHint", state.hiddenAsleepCount), size: "small", color: "gray" });
    } else {
      rows.push({ id: "empty_hint", hover: "event", text: txt("noDevicesHint"), size: "small", color: "gray" });
    }
  } else {
    appendGridCardRows(rows, devices, showChrome);
  }

  return {
    rows: rows,
    caption: buildCaption(devices),
    menu: buildCommonMenu(devices),
  };
}

function findDeviceById(id) {
  const list = getVisibleDevices();
  for (let i = 0; i < list.length; i++) {
    if (list[i].id === id) return list[i];
  }
  return null;
}

function buildDetailView() {
  const pal = getPalette();
  const devices = getVisibleDevices();
  const dev = findDeviceById(state.selectedId) || devices[0];
  if (!dev) {
    state.view = "grid";
    return buildGridView();
  }
  const meta = statusMeta(dev, pal);
  const rows = [];

  rows.push({
    cells: [
      { id: "back", text: "← " + txt("back"), width: 70 },
      { text: kindIcon(dev.kind) + " " + clipText(displayName(dev), 18), bold: true, fill: true },
      { id: "r24", text: "24h", width: 42, align: "center", checked: state.historyRange === "24h", bold: state.historyRange === "24h" },
      { id: "r7d", text: "7d", width: 40, align: "center", checked: state.historyRange === "7d", bold: state.historyRange === "7d" },
    ],
  });

  rows.push({ separator: true });

  const capLabel = dev.status === "online" && typeof dev.capacity === "number"
    ? dev.capacity + "%  ·  " + meta.line1
    : meta.line1;

  rows.push({
    text: capLabel,
    size: "large",
    bold: true,
    color: meta.color,
    icon: kindIcon(dev.kind),
  });

  if (typeof dev.capacity === "number" && dev.status === "online") {
    rows.push({ progress: Math.max(0, Math.min(1, dev.capacity / 100)), color: meta.color });
  }

  const infoParts = [];
  if (dev.vendor) infoParts.push(String(dev.vendor).toUpperCase());
  if (dev.transport) infoParts.push(String(dev.transport).toUpperCase());
  if (dev.estimatedMinutesLeft > 0) infoParts.push(formatEta(dev.estimatedMinutesLeft));
  if (infoParts.length > 0) {
    rows.push({ text: infoParts.join("  ·  "), size: "small", color: "gray" });
  }
  if (dev.lastChargedAt) {
    rows.push({ text: txt("lastCharged", formatClock(dev.lastChargedAt)), size: "small", color: "gray" });
  }
  if (typeof dev.drainRatePerHour === "number" && dev.drainRatePerHour > 0) {
    rows.push({ text: txt("drainRate", dev.drainRatePerHour.toFixed(1)), size: "small", color: "gray" });
  }

  rows.push({ separator: true });
  rows.push({ text: txt("trendTitle", displayName(dev), state.historyRange), size: "small", bold: true });

  if (Array.isArray(state.historyPoints) && state.historyPoints.length > 0) {
    const vals = [];
    for (let i = 0; i < state.historyPoints.length; i++) {
      const pt = state.historyPoints[i];
      if (pt && typeof pt.c === "number") vals.push(pt.c);
    }
    if (vals.length > 0) {
      rows.push({ chart: { values: vals, color: meta.color, height: 96 } });
    } else {
      rows.push({ text: txt("noHistory"), size: "small", color: "gray" });
    }
  } else {
    rows.push({ text: txt("noHistory"), size: "small", color: "gray" });
  }

  if (dev.diagnostic || dev.note) {
    rows.push({ text: String(dev.diagnostic || dev.note), size: "small", color: "gray" });
  }

  rows.push({ separator: true });
  rows.push({
    cells: [
      { id: "hide_current", text: txt("hideDev"), align: "center", fill: true },
      { id: "refresh", text: "↻ " + txt("refreshNow"), align: "center", fill: true },
    ],
  });

  return {
    rows: rows,
    caption: buildCaption(devices),
    menu: buildCommonMenu(devices),
  };
}

function buildScanView() {
  const pal = getPalette();
  const devices = getVisibleDevices();
  const st = state.scanState || {};
  const running = !!st.active;
  const elapsed = running ? Math.max(0, 30 - (Number(st.remainingSec) || 0)) : 0;
  const rows = [];

  rows.push({
    cells: [
      { id: "back", text: "← " + txt("back"), width: 70 },
      { text: txt("scanTitle"), bold: true, fill: true },
      running
        ? { id: "scan_abort", text: txt("scanAbort"), width: 78, align: "center", color: pal.red, bold: true }
        : { id: "scan_start", text: txt("scanStart"), width: 84, align: "center", color: pal.blue, bold: true },
    ],
  });

  rows.push({ separator: true });

  if (running) {
    const prog = Math.max(0.05, Math.min(1, elapsed / 30));
    rows.push({ text: txt("scanRunning", elapsed), color: pal.blue, icon: "📡" });
    rows.push({ progress: prog, color: pal.blue });
  } else if (st.done) {
    rows.push({ text: txt("scanDone"), color: pal.green, bold: true, icon: "✅" });
  } else {
    rows.push({ text: txt("scanIdle"), size: "small", color: "gray", icon: "💡" });
  }

  if (typeof st.probedDevices === "number" && st.probedDevices > 0) {
    rows.push({ text: "HID: " + st.probedDevices, size: "small", color: "gray" });
  }

  if (Array.isArray(st.candidates) && st.candidates.length > 0) {
    rows.push({ separator: true });
    for (let i = 0; i < st.candidates.length && i < 6; i++) {
      const c = st.candidates[i];
      const val = typeof c.currentValue === "number" ? " (" + c.currentValue + "%)" : "";
      rows.push({
        text: (c.name || c.vidPid || "HID") + val,
        size: "small",
        color: pal.green,
        icon: "🔌",
      });
    }
  }

  return {
    rows: rows,
    caption: buildCaption(devices),
    menu: buildCommonMenu(devices),
  };
}

function render() {
  let view;
  if (state.view === "detail") view = buildDetailView();
  else if (state.view === "scan") view = buildScanView();
  else view = buildGridView();

  const json = JSON.stringify(view);
  if (json !== state.lastRenderedJson) {
    state.lastRenderedJson = json;
    pf.show(view);
  }
}

// ---------------------------------------------------------------------------
// Storage (pf.data) & HTTP Client
// ---------------------------------------------------------------------------
function loadPrefs() {
  if (!pf.data || !pf.data.read) return;
  try {
    pf.data.read(PREFS_DATA_FILE).then(function (raw) {
      if (!raw) return;
      const obj = typeof raw === "string" ? JSON.parse(raw) : raw;
      if (obj && obj.hiddenIds) state.hiddenIds = obj.hiddenIds;
      if (obj && obj.aliases) state.aliases = obj.aliases;
      render();
    }).catch(function () {});
  } catch (_) {}
}

function savePrefs() {
  if (!pf.data || !pf.data.write) return;
  try {
    const payload = JSON.stringify({ hiddenIds: state.hiddenIds, aliases: state.aliases });
    pf.data.write(PREFS_DATA_FILE, payload).catch(function () {});
  } catch (_) {}
}

function refreshFallbackHostBattery() {
  if (!pf.sys || !pf.sys.battery) return;
  try {
    pf.sys.battery().then(function (bat) {
      if (bat && typeof bat.percent === "number") {
        state.fallbackHostBattery = { capacity: bat.percent, charging: !!bat.plugged };
      } else {
        state.fallbackHostBattery = null;
      }
      render();
    }).catch(function () {});
  } catch (_) {}
}

function fetchDevices(forceRescan) {
  if (state.busy && !forceRescan) return Promise.resolve();
  state.busy = true;

  const req = forceRescan
    ? pf.http.post(DAEMON_BASE + "/api/devices/refresh", { body: "{}" })
    : pf.http.get(DAEMON_BASE + "/api/devices");

  return req.then(function (resp) {
    if (!resp || resp.status !== 200 || !resp.body) {
      state.daemonOnline = false;
      refreshFallbackHostBattery();
      return;
    }
    const data = JSON.parse(resp.body);
    state.daemonOnline = true;
    state.devices = Array.isArray(data.devices) ? data.devices : [];
    state.hostBattery = data.hostBattery || null;
    state.updatedAt = data.updatedAt || pf.time.now();
    FeatureRegistry.runHook(state.devices);
  }).catch(function () {
    state.daemonOnline = false;
    refreshFallbackHostBattery();
    if (!state.bootRetryScheduled) {
      state.bootRetryScheduled = true;
      state.bootRetryTimerId = pf.after(6, function () {
        state.bootRetryTimerId = null;
        if (!state.daemonOnline) fetchDevices(false);
      });
    }
  }).finally(function () {
    state.busy = false;
    render();
  });
}

function openDeviceDetail(deviceId) {
  state.selectedId = deviceId;
  state.view = "detail";
  state.historyPoints = [];
  render();
  fetchHistory(deviceId, state.historyRange);
}

function fetchHistory(deviceId, range) {
  if (!deviceId || deviceId === "host:battery") {
    state.historyPoints = [];
    render();
    return;
  }
  const url = DAEMON_BASE + "/api/devices/" + encodeURIComponent(deviceId) + "/history?range=" + encodeURIComponent(range);
  pf.http.get(url).then(function (resp) {
    if (!resp || resp.status !== 200 || !resp.body) return;
    const data = JSON.parse(resp.body);
    if (state.view === "detail" && state.selectedId === deviceId) {
      state.historyPoints = Array.isArray(data.points) ? data.points : [];
      render();
    }
  }).catch(function () {});
}

function pollScanStatus() {
  pf.http.get(DAEMON_BASE + "/api/scan/status").then(function (resp) {
    if (!resp || resp.status !== 200 || !resp.body) return;
    const wasRunning = !!(state.scanState && state.scanState.active);
    const data = JSON.parse(resp.body);
    state.scanState = {
      active: !!(data && data.active),
      done: wasRunning && !(data && data.active),
      remainingSec: (data && typeof data.remainingSec === "number") ? data.remainingSec : 0,
      probedDevices: (data && typeof data.probedDevices === "number") ? data.probedDevices : 0,
      candidates: (data && Array.isArray(data.candidates)) ? data.candidates : [],
    };
    if (!state.scanState.active && state.scanTimerId) {
      pf.cancel(state.scanTimerId);
      state.scanTimerId = null;
    }
    render();
  }).catch(function () {});
}

function startScanFlow() {
  pf.http.post(DAEMON_BASE + "/api/scan/start", { body: "{}" }).then(function (resp) {
    if (!resp || resp.status !== 200) return;
    state.scanState = { active: true, done: false, remainingSec: 30, probedDevices: 0, candidates: [] };
    if (state.scanTimerId) pf.cancel(state.scanTimerId);
    state.scanTimerId = pf.every(2, pollScanStatus);
    render();
  }).catch(function () {});
}

function abortScanFlow() {
  if (state.scanTimerId) {
    pf.cancel(state.scanTimerId);
    state.scanTimerId = null;
  }
  state.scanState = { active: false, done: false, remainingSec: 0, probedDevices: 0, candidates: [] };
  render();
}

// ---------------------------------------------------------------------------
// Interactive Events & Lifecycle
// ---------------------------------------------------------------------------
function handleAction(actionId) {
  if (!actionId) return;

  if (actionId === "download_daemon") {
    try { pf.open(RELEASE_URL); } catch (_) {}
    return;
  }
  if (actionId === "toggle_asleep") {
    state.tempShowAsleep = !state.tempShowAsleep;
    render();
    return;
  }
  if (actionId === "refresh" || actionId === "menu_refresh") {
    fetchDevices(true);
    return;
  }
  if (actionId === "scan" || actionId === "menu_scan") {
    state.view = "scan";
    pollScanStatus();
    render();
    return;
  }
  if (actionId === "back") {
    if (state.scanTimerId) {
      pf.cancel(state.scanTimerId);
      state.scanTimerId = null;
    }
    state.view = "grid";
    render();
    return;
  }
  if (actionId === "scan_start") {
    startScanFlow();
    return;
  }
  if (actionId === "scan_abort") {
    abortScanFlow();
    return;
  }
  if (actionId === "r24" || actionId === "r7d") {
    state.historyRange = actionId === "r7d" ? "7d" : "24h";
    if (state.selectedId) fetchHistory(state.selectedId, state.historyRange);
    render();
    return;
  }
  if (actionId === "hide_current") {
    if (state.selectedId) {
      state.hiddenIds[state.selectedId] = true;
      savePrefs();
      state.view = "grid";
      render();
    }
    return;
  }
  if (actionId === "menu_unhide_all") {
    state.hiddenIds = {};
    savePrefs();
    render();
    return;
  }
  if (actionId.indexOf("menu_hide:") === 0) {
    const devId = actionId.slice("menu_hide:".length);
    if (devId) {
      state.hiddenIds[devId] = true;
      savePrefs();
      render();
    }
    return;
  }
  if (actionId.indexOf("menu_dev:") === 0) {
    openDeviceDetail(actionId.slice("menu_dev:".length));
    return;
  }
  if (actionId.indexOf("card:") === 0) {
    openDeviceDetail(actionId.slice("card:".length));
    return;
  }
  if (actionId.indexOf("row:") === 0) {
    const rowIdx = parseInt(actionId.slice("row:".length), 10) || 0;
    const vis = getVisibleDevices();
    const s = pf.settings || {};
    const density = s.density || "auto";
    const availW = Math.max(220, ((pf.fence && pf.fence.width) ? pf.fence.width : 422) - 16);
    let cols = density === "compact" ? (availW >= 540 ? 3 : availW >= 290 ? 2 : 1)
      : density === "comfortable" ? (availW >= 660 ? 3 : availW >= 360 ? 2 : 1)
      : (availW >= 600 ? 3 : availW >= 310 ? 2 : 1);
    if (vis.length === 1) cols = 1;
    const target = vis[rowIdx * cols] || vis[0];
    if (target) openDeviceDetail(target.id);
  }
}

function resetPollTimer() {
  if (state.pollTimerId) {
    pf.cancel(state.pollTimerId);
    state.pollTimerId = null;
  }
  const sec = Math.max(15, Math.min(300, Number((pf.settings || {}).pollSeconds) || 60));
  state.pollTimerId = pf.every(sec, function () {
    fetchDevices(false);
  });
}

pf.on("start", function () {
  loadPrefs();
  render();
  fetchDevices(false);
  resetPollTimer();
});

pf.on("show", function () {
  fetchDevices(false);
});

pf.on("resize", render);
pf.on("theme", render);
pf.on("lang", render);
pf.on("settings", function () {
  resetPollTimer();
  render();
});

pf.on("click", function (e) {
  handleAction(e && e.id);
});

pf.on("command", function (e) {
  handleAction(e && e.id);
});

pf.on("enter", function () {
  if (state.leaveTimerId) {
    pf.cancel(state.leaveTimerId);
    state.leaveTimerId = null;
  }
  if (!state.isHovered) {
    state.isHovered = true;
    render();
  }
});

pf.on("leave", function () {
  if (!state.leaveTimerId) {
    state.leaveTimerId = pf.after(1, function () {
      state.leaveTimerId = null;
      if (state.isHovered) {
        state.isHovered = false;
        render();
      }
    });
  }
});

pf.on("stop", function () {
  if (state.pollTimerId) pf.cancel(state.pollTimerId);
  if (state.scanTimerId) pf.cancel(state.scanTimerId);
  if (state.leaveTimerId) pf.cancel(state.leaveTimerId);
  if (state.bootRetryTimerId) pf.cancel(state.bootRetryTimerId);
});
