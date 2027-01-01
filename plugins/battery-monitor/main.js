// Battery Monitor (v1.0.0) — Pure PecoFence Light Layer Plugin
// Uses only PecoFence's built-in pf.sys.battery() API. Zero external programs, zero network access.
"use strict";

const HISTORY_FILE = "battery-history.json";
const MAX_AGE_MS = 7 * 24 * 60 * 60 * 1000;
const HEARTBEAT_MS = 15 * 60 * 1000;
const LOW_COOLDOWN_MS = 30 * 60 * 1000;
const MAX_POINTS = 600;

const I18N = {
  en: {
    title: "Battery Monitor",
    battery: "Battery",
    acPower: "AC Power",
    charging: "Charging",
    fullyCharged: "Fully Charged",
    discharging: "On Battery",
    noBattery: "No battery detected",
    noBatteryHint: "Desktop PCs have no built-in battery. Connect one or run on a laptop.",
    loading: "Reading battery status…",
    etaLeft: "Est. {0} left",
    etaFull: "Est. {0} to full",
    sampling: "Estimating runtime…",
    lastFull: "Full: {0}",
    noFullYet: "No full charge yet",
    justNow: "Just now",
    minAgo: "{0}m ago",
    hourAgo: "{0}h ago",
    back: "Back",
    trendTitle: "Battery History ({0})",
    noHistory: "Keep PecoFence running to collect history samples.",
    drainRate: "Drain rate: {0}%/h",
    chargeRate: "Charge rate: +{0}%/h",
    rangeStats: "High {0}%  ·  Low {1}%  ·  {2} pts",
    clearHistory: "Clear history",
    refreshNow: "Refresh now",
    view24h: "24h History",
    view7d: "7d History",
    tipChart: "View 24h / 7d battery history",
    tipRefresh: "Read battery status now",
    tipCard: "Click for 24h / 7d trend chart",
    lowTitle: "Low Battery",
    lowBody: "Battery is down to {0}%. Plug in your charger.",
    fullTitle: "Battery Charged",
    fullBody: "Battery reached {0}%. You can unplug your charger.",
    hUnit: "h",
    mUnit: "m",
    footerBat: "BATTERY",
    footerAc: "AC POWER",
    footerSys: "BUILTIN",
  },
  "zh-CN": {
    title: "本机电池监控",
    battery: "本机电池",
    acPower: "电源供电",
    charging: "正在充电",
    fullyCharged: "已充满",
    discharging: "使用电池中",
    noBattery: "未检测到内置电池",
    noBatteryHint: "当前设备为台式机或无电池环境，在笔记本上可自动显示电量与续航。",
    loading: "正在读取电池状态…",
    etaLeft: "预计可用 {0}",
    etaFull: "预计 {0} 后充满",
    sampling: "估算采集中…",
    lastFull: "上次充满: {0}",
    noFullYet: "暂无充满记录",
    justNow: "刚刚",
    minAgo: "{0}分钟前",
    hourAgo: "{0}小时前",
    back: "返回",
    trendTitle: "电量变化曲线（{0}）",
    noHistory: "保持运行后会自动记录历史电量采样点。",
    drainRate: "平均耗电: {0}%/小时",
    chargeRate: "平均充电: +{0}%/小时",
    rangeStats: "最高 {0}%  ·  最低 {1}%  ·  {2} 个采样点",
    clearHistory: "清空历史",
    refreshNow: "立即刷新",
    view24h: "24h 曲线",
    view7d: "7 天曲线",
    tipChart: "查看 24h / 7 天历史电量曲线",
    tipRefresh: "立即重新读取电池状态",
    tipCard: "点击查看 24h / 7 天历史曲线",
    lowTitle: "低电量提醒",
    lowBody: "本机电池仅剩 {0}%，请及时接通电源。",
    fullTitle: "已充满提醒",
    fullBody: "本机电池已充至 {0}%，可以拔掉电源。",
    hUnit: "小时",
    mUnit: "分",
    footerBat: "BATTERY",
    footerAc: "AC POWER",
    footerSys: "BUILTIN",
  },
  "zh-TW": {
    title: "本機電池監控",
    battery: "本機電池",
    acPower: "電源供電",
    charging: "正在充電",
    fullyCharged: "已充滿",
    discharging: "使用電池中",
    noBattery: "未偵測到內建電池",
    noBatteryHint: "目前裝置為桌機或無電池環境，在筆電上可自動顯示電量與續航。",
    loading: "正在讀取電池狀態…",
    etaLeft: "預計可用 {0}",
    etaFull: "預計 {0} 後充滿",
    sampling: "估算採集中…",
    lastFull: "上次充滿: {0}",
    noFullYet: "暫無充滿紀錄",
    justNow: "剛剛",
    minAgo: "{0}分鐘前",
    hourAgo: "{0}小時前",
    back: "返回",
    trendTitle: "電量變化曲線（{0}）",
    noHistory: "保持執行後會自動記錄歷史電量採樣點。",
    drainRate: "平均耗電: {0}%/小時",
    chargeRate: "平均充電: +{0}%/小時",
    rangeStats: "最高 {0}%  ·  最低 {1}%  ·  {2} 個採樣點",
    clearHistory: "清除歷史",
    refreshNow: "立即重新整理",
    view24h: "24h 曲線",
    view7d: "7 天曲線",
    tipChart: "檢視 24h / 7 天歷史電量曲線",
    tipRefresh: "立即重新讀取電池狀態",
    tipCard: "點擊檢視 24h / 7 天歷史曲線",
    lowTitle: "低電量提醒",
    lowBody: "本機電池僅剩 {0}%，請及時接上電源。",
    fullTitle: "已充滿提醒",
    fullBody: "本機電池已充至 {0}%，可以拔除電源。",
    hUnit: "小時",
    mUnit: "分",
    footerBat: "BATTERY",
    footerAc: "AC POWER",
    footerSys: "BUILTIN",
  },
  ja: {
    title: "バッテリーモニター",
    battery: "バッテリー",
    acPower: "AC 電源",
    charging: "充電中",
    fullyCharged: "満充電",
    discharging: "バッテリー駆動",
    noBattery: "バッテリーが見つかりません",
    noBatteryHint: "デスクトップ PC には内蔵バッテリーがありません。",
    loading: "バッテリー情報を取得中…",
    etaLeft: "残り約 {0}",
    etaFull: "満充電まで約 {0}",
    sampling: "予測を計算中…",
    lastFull: "前回満充電: {0}",
    noFullYet: "満充電記録なし",
    justNow: "たった今",
    minAgo: "{0}分前",
    hourAgo: "{0}時間前",
    back: "戻る",
    trendTitle: "バッテリー履歴 ({0})",
    noHistory: "実行を続けると履歴データが記録されます。",
    drainRate: "消費速度: {0}%/h",
    chargeRate: "充電速度: +{0}%/h",
    rangeStats: "最高 {0}%  ·  最低 {1}%  ·  {2} 件",
    clearHistory: "履歴を消去",
    refreshNow: "今すぐ更新",
    view24h: "24時間履歴",
    view7d: "7日間履歴",
    tipChart: "24h / 7日間の履歴を表示",
    tipRefresh: "今すぐバッテリーを取得",
    tipCard: "クリックで履歴グラフを表示",
    lowTitle: "バッテリー残量低下",
    lowBody: "残量が {0}% になりました。充電してください。",
    fullTitle: "充電完了",
    fullBody: "バッテリーが {0}% に達しました。",
    hUnit: "時間",
    mUnit: "分",
    footerBat: "BATTERY",
    footerAc: "AC POWER",
    footerSys: "BUILTIN",
  },
  ko: {
    title: "배터리 모니터",
    battery: "배터리",
    acPower: "AC 전원",
    charging: "충전 중",
    fullyCharged: "완충됨",
    discharging: "배터리 사용 중",
    noBattery: "배터리를 찾을 수 없음",
    noBatteryHint: "데스크톱 PC에는 내장 배터리가 없습니다.",
    loading: "배터리 상태를 읽는 중…",
    etaLeft: "약 {0} 남음",
    etaFull: "완충까지 약 {0}",
    sampling: "예상 시간 계산 중…",
    lastFull: "마지막 완충: {0}",
    noFullYet: "완충 기록 없음",
    justNow: "방금",
    minAgo: "{0}분 전",
    hourAgo: "{0}시간 전",
    back: "뒤로",
    trendTitle: "배터리 기록 ({0})",
    noHistory: "실행을 유지하면 기록이 자동으로 저장됩니다.",
    drainRate: "소모 속도: {0}%/h",
    chargeRate: "충전 속도: +{0}%/h",
    rangeStats: "최고 {0}%  ·  최저 {1}%  ·  {2}개",
    clearHistory: "기록 지우기",
    refreshNow: "지금 새로고침",
    view24h: "24시간 기록",
    view7d: "7일 기록",
    tipChart: "24h / 7일 기록 보기",
    tipRefresh: "지금 배터리 상태 확인",
    tipCard: "클릭하여 기록 그래프 보기",
    lowTitle: "배터리 부족",
    lowBody: "배터리가 {0}% 남았습니다. 충전기를 연결하세요.",
    fullTitle: "충전 완료",
    fullBody: "배터리가 {0}%에 도달했습니다.",
    hUnit: "시간",
    mUnit: "분",
    footerBat: "BATTERY",
    footerAc: "AC POWER",
    footerSys: "BUILTIN",
  },
};

function getPack() {
  const lang = String(pf.lang || "en");
  if (I18N[lang]) return I18N[lang];
  if (lang.toLowerCase().indexOf("zh-tw") === 0 || lang.toLowerCase().indexOf("zh-hk") === 0) {
    return I18N["zh-TW"];
  }
  if (lang.toLowerCase().indexOf("zh") === 0) return I18N["zh-CN"];
  const base = lang.split("-")[0];
  return I18N[base] || I18N.en;
}

function txt(key) {
  const pack = getPack();
  let s = pack[key] || I18N.en[key] || key;
  for (let i = 1; i < arguments.length; i++) {
    s = s.replace("{" + (i - 1) + "}", String(arguments[i]));
  }
  return s;
}

// ---------------------------------------------------------------------------
// State
// ---------------------------------------------------------------------------
const state = {
  view: "main", // "main" | "detail"
  range: "24h", // "24h" | "7d"
  battery: undefined, // undefined = loading, null = desktop/no battery, { percent, plugged }
  history: [], // [{ t, p, c }] (t=ms, p=percent, c=0|1 plugged)
  lastUpdated: 0,
  lastLowNotifyAt: 0,
  fullNotifiedThisCharge: false,
  isHovered: false,
  leaveTimerId: null,
  pollTimerId: null,
  busy: false,
  lastRenderedJson: "",
};

// ---------------------------------------------------------------------------
// Formatting & Theme Palette
// ---------------------------------------------------------------------------
function getPalette() {
  const isLight = String(pf.theme || "").toLowerCase() === "light";
  if (isLight) {
    return {
      cardBg: "#f4f7fb",
      cardBorder: "#d2dce9",
      cardBorderAlert: "#dc2626",
      divider: "#dde5f0",
      ringTrack: "#d8e2ef",
      textMain: "#0f172a",
      textSub: "#475569",
      textDim: "#64748b",
      green: "#16a34a",
      orange: "#d97706",
      red: "#dc2626",
      blue: "#0284c7",
      gray: "#94a3b8",
    };
  }
  return {
    cardBg: "#182130",
    cardBorder: "#2a364b",
    cardBorderAlert: "#ef4444",
    divider: "#243044",
    ringTrack: "#2f3b50",
    textMain: "#eef3fb",
    textSub: "#94a3b8",
    textDim: "#64748b",
    green: "#22c55e",
    orange: "#f59e0b",
    red: "#ef4444",
    blue: "#38bdf8",
    gray: "#64748b",
  };
}

function formatDuration(minutes) {
  if (typeof minutes !== "number" || minutes <= 0 || !isFinite(minutes)) return "";
  const total = Math.max(1, Math.round(minutes));
  const h = Math.floor(total / 60);
  const m = total % 60;
  if (h > 0 && m > 0) return h + txt("hUnit") + m + txt("mUnit");
  if (h > 0) return h + txt("hUnit");
  return m + txt("mUnit");
}

function formatShortTime(ms) {
  if (typeof ms !== "number" || ms <= 0) return "";
  const d = new Date(ms);
  const mm = String(d.getMonth() + 1).padStart(2, "0");
  const dd = String(d.getDate()).padStart(2, "0");
  const hh = String(d.getHours()).padStart(2, "0");
  const mi = String(d.getMinutes()).padStart(2, "0");
  return mm + "-" + dd + " " + hh + ":" + mi;
}

function formatAgo(ms) {
  if (typeof ms !== "number" || ms <= 0) return "";
  const sec = Math.max(0, Math.floor((pf.time.now() - ms) / 1000));
  if (sec < 60) return txt("justNow");
  if (sec < 3600) return txt("minAgo", Math.floor(sec / 60));
  return txt("hourAgo", Math.floor(sec / 3600));
}

function statusColor(bat, pal) {
  if (!bat) return pal.gray;
  if (bat.plugged) return bat.percent >= 99 ? pal.green : pal.blue;
  const thr = Math.max(5, Math.min(95, Number((pf.settings || {}).lowThreshold) || 20));
  if (bat.percent <= thr) return pal.red;
  if (bat.percent <= 50) return pal.orange;
  return pal.green;
}

// ---------------------------------------------------------------------------
// History Storage & Analytics
// ---------------------------------------------------------------------------
function loadHistory() {
  if (!pf.data || !pf.data.read) return;
  try {
    pf.data.read(HISTORY_FILE).then(function (raw) {
      if (!raw) return;
      const arr = JSON.parse(raw);
      if (!Array.isArray(arr)) return;
      const cutoff = pf.time.now() - MAX_AGE_MS;
      const cleaned = [];
      for (let i = 0; i < arr.length; i++) {
        const pt = arr[i];
        if (pt && typeof pt.t === "number" && typeof pt.p === "number" && pt.t >= cutoff) {
          cleaned.push({ t: pt.t, p: Math.max(0, Math.min(100, Math.round(pt.p))), c: pt.c ? 1 : 0 });
        }
      }
      state.history = cleaned.slice(-MAX_POINTS);
      render();
    }).catch(function () {});
  } catch (_) {}
}

function saveHistory() {
  if (!pf.data || !pf.data.write) return;
  try {
    pf.data.write(HISTORY_FILE, JSON.stringify(state.history)).catch(function () {});
  } catch (_) {}
}

function recordSample(bat) {
  if (!bat || typeof bat.percent !== "number") return;
  const now = pf.time.now();
  const pct = Math.max(0, Math.min(100, Math.round(bat.percent)));
  const chg = bat.plugged ? 1 : 0;
  const cutoff = now - MAX_AGE_MS;

  const kept = [];
  for (let i = 0; i < state.history.length; i++) {
    const pt = state.history[i];
    if (pt && pt.t >= cutoff) kept.push(pt);
  }

  const last = kept.length > 0 ? kept[kept.length - 1] : null;
  let shouldSave = false;
  if (!last || last.p !== pct || last.c !== chg || now - last.t >= HEARTBEAT_MS) {
    kept.push({ t: now, p: pct, c: chg });
    shouldSave = true;
  }

  if (kept.length > MAX_POINTS) {
    state.history = kept.slice(kept.length - MAX_POINTS);
  } else {
    state.history = kept;
  }
  if (shouldSave) saveHistory();
}

function computeStats(bat) {
  const res = {
    drainRatePerHour: null,
    chargeRatePerHour: null,
    etaLeftMin: null,
    etaFullMin: null,
    lastFullAt: null,
  };
  const hist = state.history;
  for (let i = hist.length - 1; i >= 0; i--) {
    if (hist[i].p >= 99) {
      res.lastFullAt = hist[i].t;
      break;
    }
  }
  if (!bat || hist.length < 2) return res;

  // Estimate rate using consecutive same-mode points in the last 3 hours
  const cutoff = pf.time.now() - 3 * 60 * 60 * 1000;
  const recent = [];
  for (let i = hist.length - 1; i >= 0; i--) {
    if (hist[i].t < cutoff) break;
    if (hist[i].c !== (bat.plugged ? 1 : 0)) break;
    recent.unshift(hist[i]);
  }
  if (recent.length >= 2) {
    const first = recent[0];
    const last = recent[recent.length - 1];
    const dtHours = (last.t - first.t) / 3600000;
    const dp = last.p - first.p;
    if (dtHours >= 0.08) {
      if (!bat.plugged && dp < -0.5) {
        const rate = -dp / dtHours;
        if (rate >= 0.5 && rate <= 80) {
          res.drainRatePerHour = rate;
          res.etaLeftMin = (bat.percent / rate) * 60;
        }
      } else if (bat.plugged && dp > 0.5 && bat.percent < 100) {
        const rate = dp / dtHours;
        if (rate >= 1 && rate <= 200) {
          res.chargeRatePerHour = rate;
          res.etaFullMin = ((100 - bat.percent) / rate) * 60;
        }
      }
    }
  }
  return res;
}

function getFilteredHistory(rangeKey) {
  const spanMs = rangeKey === "7d" ? MAX_AGE_MS : 24 * 60 * 60 * 1000;
  const cutoff = pf.time.now() - spanMs;
  const out = [];
  for (let i = 0; i < state.history.length; i++) {
    if (state.history[i].t >= cutoff) out.push(state.history[i]);
  }
  return out;
}

function getSparklinePoints() {
  const pts = getFilteredHistory("24h");
  const vals = [];
  for (let i = 0; i < pts.length; i++) vals.push(pts[i].p);
  if (vals.length === 0 && state.battery) vals.push(state.battery.percent);
  return vals;
}

// ---------------------------------------------------------------------------
// Alerts (Low & Full Battery)
// ---------------------------------------------------------------------------
function checkAlerts(bat) {
  if (!bat || typeof bat.percent !== "number") return;
  const s = pf.settings || {};
  const now = pf.time.now();
  const sound = !!s.notifySound;

  if (!bat.plugged) {
    state.fullNotifiedThisCharge = false;
    if (s.enableLowNotify !== false) {
      const lowThr = Math.max(5, Math.min(95, Number(s.lowThreshold) || 20));
      if (bat.percent <= lowThr && now - state.lastLowNotifyAt >= LOW_COOLDOWN_MS) {
        state.lastLowNotifyAt = now;
        try {
          pf.notify(txt("lowTitle"), txt("lowBody", bat.percent), { sound: sound });
        } catch (_) {}
      } else if (bat.percent >= lowThr + 5) {
        state.lastLowNotifyAt = 0;
      }
    }
  } else {
    state.lastLowNotifyAt = 0;
    if (s.enableFullNotify === true) {
      const fullThr = Math.max(50, Math.min(100, Number(s.fullThreshold) || 100));
      if (bat.percent >= fullThr && !state.fullNotifiedThisCharge) {
        state.fullNotifiedThisCharge = true;
        try {
          pf.notify(txt("fullTitle"), txt("fullBody", bat.percent), { sound: sound });
        } catch (_) {}
      }
    }
  }
}

// ---------------------------------------------------------------------------
// Canvas Drawing Helpers (step-budget safe, zero undefined fields)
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
    steps.push({ line: [x, Math.round(py), x + w, Math.round(py)], color: color, width: 2 });
    return;
  }
  const maxPts = 12;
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
      width: 2,
    });
  }
}

function buildMainCardCanvas(bat, stats) {
  const pal = getPalette();
  const fz = pf.fence || { width: 320, height: 180 };
  const availW = Math.max(200, (fz.width || 320) - 16);
  const cardH = Math.max(122, Math.min(156, (fz.height || 180) - 48));
  const steps = [];
  const fg = statusColor(bat, pal);
  const isLow = bat && !bat.plugged && bat.percent <= (Number((pf.settings || {}).lowThreshold) || 20);

  // Outer rounded card
  steps.push({
    rect: [0, 0, availW, cardH],
    fill: pal.cardBg,
    color: isLow ? pal.cardBorderAlert : pal.cardBorder,
    width: 1,
    radius: 12,
  });

  // Top label inside card
  const titleText = bat
    ? (bat.plugged ? "🔌 " : "🔋 ") + txt("battery")
    : "🖥 " + txt("battery");
  steps.push({
    text: titleText,
    at: [14, 12],
    color: pal.textMain,
    size: 13,
    bold: true,
  });
  steps.push({
    text: "···",
    at: [availW - 28, 12],
    color: pal.textDim,
    size: 13,
  });

  if (!bat) {
    steps.push({
      text: state.battery === undefined ? txt("loading") : txt("noBattery"),
      at: [14, Math.round(cardH * 0.42)],
      color: pal.textSub,
      size: 13,
      bold: true,
    });
    steps.push({
      text: txt("footerSys"),
      at: [14, cardH - 20],
      color: pal.textDim,
      size: 10,
    });
    return { height: cardH + 4, draw: steps };
  }

  // Left circular gauge
  const r = cardH >= 140 ? 30 : 25;
  const cx = 18 + r;
  const cy = Math.round(cardH * 0.50) + 4;
  drawRingArc(steps, cx, cy, r, bat.percent, 28, fg, pal.ringTrack, 5.5);

  const pctLabel = (bat.plugged && bat.percent < 99 ? "⚡" : "") + bat.percent + "%";
  const offsetX = pctLabel.length >= 4 ? -20 : pctLabel.length === 3 ? -16 : -12;
  steps.push({
    text: pctLabel,
    at: [Math.round(cx + offsetX), Math.round(cy - 8)],
    color: pal.textMain,
    size: r >= 30 ? 14 : 12,
    bold: true,
  });

  // Right status info & sparkline
  const rx = cx + r + 18;
  const rw = Math.max(60, availW - 16 - rx);

  const stateLine = bat.plugged
    ? (bat.percent >= 99 ? txt("fullyCharged") : txt("charging"))
    : txt("discharging");
  steps.push({
    text: stateLine,
    at: [rx, Math.round(cardH * 0.28)],
    color: bat.plugged || isLow ? fg : pal.textMain,
    size: 13,
    bold: true,
  });

  let etaLine = txt("sampling");
  if (bat.plugged) {
    if (bat.percent >= 99) etaLine = txt("footerAc");
    else if (stats.etaFullMin) etaLine = txt("etaFull", formatDuration(stats.etaFullMin));
  } else if (stats.etaLeftMin) {
    etaLine = txt("etaLeft", formatDuration(stats.etaLeftMin));
  }
  steps.push({
    text: etaLine,
    at: [rx, Math.round(cardH * 0.46)],
    color: pal.textSub,
    size: 11,
  });

  drawSparkline(steps, rx, Math.round(cardH * 0.62), rw, 18, getSparklinePoints(), fg);

  // Footer divider + source + freshness/last full
  const fy = cardH - 25;
  steps.push({
    line: [14, fy, availW - 14, fy],
    color: pal.divider,
    width: 1,
  });
  steps.push({
    text: bat.plugged ? txt("footerAc") : txt("footerBat"),
    at: [14, fy + 6],
    color: pal.textDim,
    size: 10,
  });
  const rightMeta = stats.lastFullAt
    ? txt("lastFull", formatShortTime(stats.lastFullAt))
    : formatAgo(state.lastUpdated);
  const metaW = Math.min(130, rightMeta.length * 6.5);
  steps.push({
    text: rightMeta,
    at: [Math.round(availW - 14 - metaW), fy + 6],
    color: pal.textDim,
    size: 10,
  });

  return { height: cardH + 4, draw: steps };
}

// ---------------------------------------------------------------------------
// Views, Menu & Caption
// ---------------------------------------------------------------------------
function buildMenu() {
  const menu = [
    { id: "menu_24h", title: txt("view24h") },
    { id: "menu_7d", title: txt("view7d") },
    { separator: true },
    { id: "refresh", title: txt("refreshNow") },
  ];
  if (state.history.length > 0) {
    menu.push({ id: "clear_history", title: txt("clearHistory") });
  }
  return menu;
}

function buildCaption(stats) {
  const bat = state.battery;
  if (!bat) return txt("title").slice(0, 24);
  const icon = bat.plugged ? "⚡ " : "🔋 ";
  if (!bat.plugged && stats.etaLeftMin) {
    return (icon + bat.percent + "% · " + formatDuration(stats.etaLeftMin)).slice(0, 24);
  }
  return (icon + bat.percent + "%").slice(0, 24);
}

function buildMainView() {
  const pal = getPalette();
  const s = pf.settings || {};
  const bat = state.battery;
  const stats = computeStats(bat);
  const rows = [];
  const showChrome = (s.hoverControls === false) || state.isHovered || !bat;

  if (showChrome) {
    const hdrColor = bat ? statusColor(bat, pal) : pal.gray;
    const hdrText = bat
      ? "● " + txt("title") + "  ·  " + bat.percent + "%"
      : "● " + txt("title");
    rows.push({
      id: "hdr_row",
      hover: "event",
      cells: [
        { id: "open_detail", text: hdrText, bold: true, color: hdrColor, fill: true, tip: txt("tipChart") },
        { id: "open_detail", text: "📈", width: 30, align: "center", tip: txt("tipChart") },
        { id: "refresh", text: "↻", width: 30, align: "center", tip: txt("tipRefresh"), bold: true },
      ],
    });
  }

  rows.push({
    id: "main_card",
    hover: "event",
    tip: bat ? txt("tipCard") : undefined,
    canvas: buildMainCardCanvas(bat, stats),
  });

  if (bat === null) {
    rows.push({ id: "no_bat_hint", hover: "event", text: txt("noBatteryHint"), size: "small", color: "gray" });
  }

  return {
    rows: rows,
    caption: buildCaption(stats),
    menu: buildMenu(),
  };
}

function buildDetailView() {
  const pal = getPalette();
  const bat = state.battery;
  const stats = computeStats(bat);
  const pts = getFilteredHistory(state.range);
  const fg = statusColor(bat, pal);
  const rows = [];

  rows.push({
    id: "detail_hdr",
    hover: "event",
    cells: [
      { id: "back", text: "← " + txt("back"), width: 68 },
      { text: txt("battery"), bold: true, fill: true },
      { id: "r24", text: "24h", width: 42, align: "center", checked: state.range === "24h", bold: state.range === "24h" },
      { id: "r7d", text: "7d", width: 40, align: "center", checked: state.range === "7d", bold: state.range === "7d" },
    ],
  });

  rows.push({ separator: true });

  if (bat) {
    const modeLabel = bat.plugged
      ? (bat.percent >= 99 ? txt("fullyCharged") : txt("charging"))
      : txt("discharging");
    rows.push({
      text: bat.percent + "%  ·  " + modeLabel,
      size: "large",
      bold: true,
      color: fg,
      icon: bat.plugged ? "⚡" : "🔋",
    });
    rows.push({ progress: Math.max(0, Math.min(1, bat.percent / 100)), color: fg });

    if (stats.drainRatePerHour) {
      rows.push({ text: txt("drainRate", stats.drainRatePerHour.toFixed(1)), size: "small", color: "gray" });
    } else if (stats.chargeRatePerHour) {
      rows.push({ text: txt("chargeRate", stats.chargeRatePerHour.toFixed(1)), size: "small", color: "gray" });
    }
    if (stats.lastFullAt) {
      rows.push({ text: txt("lastFull", formatShortTime(stats.lastFullAt)), size: "small", color: "gray" });
    } else {
      rows.push({ text: txt("noFullYet"), size: "small", color: "gray" });
    }
  } else {
    rows.push({ text: txt("noBattery"), color: "gray", icon: "🖥" });
  }

  rows.push({ separator: true });
  rows.push({ text: txt("trendTitle", state.range), size: "small", bold: true });

  if (pts.length >= 2) {
    const vals = [];
    let minP = 100;
    let maxP = 0;
    for (let i = 0; i < pts.length; i++) {
      const p = pts[i].p;
      vals.push(p);
      if (p < minP) minP = p;
      if (p > maxP) maxP = p;
    }
    rows.push({ chart: { values: vals, color: fg, height: 100 } });
    rows.push({ text: txt("rangeStats", maxP, minP, pts.length), size: "small", color: "gray" });
  } else {
    rows.push({ text: txt("noHistory"), size: "small", color: "gray" });
  }

  rows.push({ separator: true });
  rows.push({
    id: "detail_actions",
    hover: "event",
    cells: [
      { id: "clear_history", text: txt("clearHistory"), align: "center", fill: true },
      { id: "refresh", text: "↻ " + txt("refreshNow"), align: "center", fill: true },
    ],
  });

  return {
    rows: rows,
    caption: buildCaption(stats),
    menu: buildMenu(),
  };
}

function render() {
  const view = state.view === "detail" ? buildDetailView() : buildMainView();
  // Strip undefined keys before sending to PecoFence host
  const json = JSON.stringify(view);
  if (json !== state.lastRenderedJson) {
    state.lastRenderedJson = json;
    pf.show(JSON.parse(json));
  }
}

// ---------------------------------------------------------------------------
// Polling & Events
// ---------------------------------------------------------------------------
function pollBattery() {
  if (state.busy || !pf.sys || !pf.sys.battery) return;
  state.busy = true;
  try {
    pf.sys.battery().then(function (bat) {
      if (bat && typeof bat.percent === "number") {
        state.battery = {
          percent: Math.max(0, Math.min(100, Math.round(bat.percent))),
          plugged: !!bat.plugged,
        };
        state.lastUpdated = pf.time.now();
        recordSample(state.battery);
        checkAlerts(state.battery);
      } else {
        state.battery = null;
        state.lastUpdated = pf.time.now();
      }
    }).catch(function () {
      state.battery = null;
    }).finally(function () {
      state.busy = false;
      render();
    });
  } catch (_) {
    state.busy = false;
  }
}

function resetPollTimer() {
  if (state.pollTimerId) {
    pf.cancel(state.pollTimerId);
    state.pollTimerId = null;
  }
  const sec = Math.max(10, Math.min(300, Number((pf.settings || {}).pollSeconds) || 30));
  state.pollTimerId = pf.every(sec, pollBattery);
}

function handleAction(id) {
  if (!id) return;
  if (id === "refresh") {
    pollBattery();
    return;
  }
  if (id === "open_detail" || id === "main_card") {
    if (state.battery) {
      state.view = "detail";
      render();
    } else {
      pollBattery();
    }
    return;
  }
  if (id === "back") {
    state.view = "main";
    render();
    return;
  }
  if (id === "r24" || id === "menu_24h") {
    state.range = "24h";
    state.view = "detail";
    render();
    return;
  }
  if (id === "r7d" || id === "menu_7d") {
    state.range = "7d";
    state.view = "detail";
    render();
    return;
  }
  if (id === "clear_history") {
    state.history = [];
    if (state.battery) {
      state.history.push({ t: pf.time.now(), p: state.battery.percent, c: state.battery.plugged ? 1 : 0 });
    }
    saveHistory();
    render();
  }
}

pf.on("start", function () {
  loadHistory();
  render();
  pollBattery();
  resetPollTimer();
});

pf.on("show", pollBattery);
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
  if (state.leaveTimerId) pf.cancel(state.leaveTimerId);
});
