(function (global) {
  "use strict";

  var DICT = {
    en: {
      title: "Peripheral Battery",
      onlineCount: "{n} online",
      daemonOffline: "Local collector service is not running",
      daemonOfflineDesc: "Start PecoBatteryDaemon (http://127.0.0.1:19215) to read Bluetooth, BLE, and 2.4G wireless peripherals.",
      daemonCmdHint: "Run scripts/start-daemon.ps1 in the project folder",
      retry: "Retry",
      refresh: "Refresh",
      scanBtn: "Add / Scan",
      noDevices: "No wireless peripherals detected yet.",
      charging: "Charging",
      asleep: "Asleep or off",
      unsupported: "No battery API",
      activeNoBattery: "Active · No battery API",
      dongleIdle: "Dongle only · Idle",
      unsupportedHint: "Switch to Bluetooth or run 30s Scan",
      offline: "Disconnected",
      justNow: "just now",
      secAgo: "{n}s ago",
      minAgo: "{n}m ago",
      hourAgo: "{n}h ago",
      etaLeft: "~{t} left",
      drainRate: "Drain rate",
      estLeft: "Est. remaining",
      lastCharged: "Last charged",
      unknown: "N/A",
      back: "Back",
      range24h: "24h",
      range7d: "7d",
      noHistory: "Waiting for more samples to draw chart...",
      scanTitle: "Unknown Device 30s Scan",
      scanDesc: "Start scanning, then turn your wireless peripheral off and on once.",
      scanStart: "Start 30s Scan",
      scanRunning: "Scanning... {n}s left ({c} candidates)",
      scanPick: "Select",
      scanEmpty: "No changing HID bytes captured yet. Keep toggling your device.",
      calName: "Device name",
      calKind: "Device type",
      calActual: "Real battery % (optional)",
      calSave: "Save & Monitor",
      cancel: "Cancel",
      save: "Save",
      rename: "Rename",
      iconType: "Device icon",
      lowAlertAt: "Low-battery threshold (%)",
      hideDevice: "Hide card",
      restoreHidden: "Hidden ({n})",
      restoreBtn: "Restore",
      noHidden: "No hidden devices.",
      lowNotifyTitle: "Low Peripheral Battery",
      lowNotifyBody: "{name} is at {cap}%",
      hostBatteryName: "System Battery",
      kindMouse: "Mouse",
      kindKeyboard: "Keyboard",
      kindHeadset: "Headset",
      kindController: "Controller",
      kindHost: "Laptop / Host",
      kindOther: "Device"
    },
    "zh-CN": {
      title: "外设电量监控",
      onlineCount: "{n} 台在线",
      daemonOffline: "本地外设采集服务未启动",
      daemonOfflineDesc: "请先启动 PecoBatteryDaemon（127.0.0.1:19215）以采集蓝牙、BLE 与 2.4G 无线外设电量。",
      daemonCmdHint: "在项目目录运行 scripts/start-daemon.ps1",
      retry: "重新连接",
      refresh: "立即刷新",
      scanBtn: "扫描未知设备",
      noDevices: "暂未发现无线外设，可点击右上角「+」扫描未知设备。",
      charging: "充电中",
      asleep: "休眠或已关机",
      unsupported: "已接入 · 未报电量",
      activeNoBattery: "已接入(活跃) · 无电量接口",
      dongleIdle: "仅接收器 · 未活跃",
      unsupportedHint: "可尝试切蓝牙模式或 30s 扫描校准",
      offline: "已断开",
      justNow: "刚刚",
      secAgo: "{n}秒前",
      minAgo: "{n}分钟前",
      hourAgo: "{n}小时前",
      etaLeft: "预计可用 {t}",
      drainRate: "耗电速率",
      estLeft: "预计续航",
      lastCharged: "上次充满",
      unknown: "暂无",
      back: "返回",
      range24h: "24小时",
      range7d: "7天",
      noHistory: "采样点积累中，稍后将呈现耗电曲线...",
      scanTitle: "未知设备 30 秒扫描向导",
      scanDesc: "点击开始扫描后，请将目标无线外设关机再开机一次。",
      scanStart: "开始 30 秒扫描",
      scanRunning: "正在扫描... 剩余 {n} 秒（已捕获 {c} 个候选字段）",
      scanPick: "选择校准",
      scanEmpty: "尚未捕获到变化报文，请开关一次外设电源或插拔接收器。",
      calName: "设备名称",
      calKind: "设备类型",
      calActual: "当前实际电量 %（可选）",
      calSave: "保存并监控",
      cancel: "取消",
      save: "保存",
      rename: "重命名",
      iconType: "设备图标",
      lowAlertAt: "独立低电量阈值（%）",
      hideDevice: "隐藏卡片",
      restoreHidden: "已隐藏 ({n})",
      restoreBtn: "恢复",
      noHidden: "当前没有已隐藏的设备。",
      lowNotifyTitle: "外设低电量提醒",
      lowNotifyBody: "{name} 当前电量仅剩 {cap}%",
      hostBatteryName: "本机电池",
      kindMouse: "鼠标",
      kindKeyboard: "键盘",
      kindHeadset: "耳机",
      kindController: "手柄",
      kindHost: "本机",
      kindOther: "外设"
    }
  };

  function getLang() {
    var lang = (global.pf && global.pf.lang) || navigator.language || "zh-CN";
    if (String(lang).toLowerCase().indexOf("zh") === 0) return "zh-CN";
    return "en";
  }

  function t(key, vars) {
    var table = DICT[getLang()] || DICT.en;
    var text = table[key] || DICT.en[key] || key;
    if (vars) {
      Object.keys(vars).forEach(function (k) {
        text = text.split("{" + k + "}").join(String(vars[k]));
      });
    }
    return text;
  }

  function formatDuration(minutes) {
    if (typeof minutes !== "number" || minutes <= 0) return t("unknown");
    var h = Math.floor(minutes / 60);
    var m = minutes % 60;
    if (getLang() === "zh-CN") {
      return h > 0 ? (h + "小时" + (m > 0 ? m + "分" : "")) : (m + "分钟");
    }
    return h > 0 ? (h + "h " + (m > 0 ? m + "m" : "")) : (m + "m");
  }

  function formatAge(sec) {
    if (typeof sec !== "number" || sec < 5) return t("justNow");
    if (sec < 60) return t("secAgo", { n: sec });
    if (sec < 3600) return t("minAgo", { n: Math.floor(sec / 60) });
    return t("hourAgo", { n: Math.floor(sec / 3600) });
  }

  global.PecoI18n = {
    t: t,
    getLang: getLang,
    formatDuration: formatDuration,
    formatAge: formatAge
  };
})(window);
