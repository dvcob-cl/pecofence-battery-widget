// 独立轻量 QuickJS 后台观察器（仅在启用 background + enableNotify 时负责围栏折叠/隐藏态下的低电量告警）
// 本文件为可选附加模块：即使被移除或守护进程离线，Web 仪表盘主体仍独立完整运行。
const DEVICES_URL = "http://127.0.0.1:19215/api/devices";
const COOLDOWN_MS = 30 * 60 * 1000;
let fenceHidden = false;
const notifiedAt = {};

pf.on("start", function () {
  pf.every(60, checkLowBatteryInBackground);
});

pf.on("hide", function () {
  fenceHidden = true;
});

pf.on("show", function () {
  fenceHidden = false;
});

function checkLowBatteryInBackground() {
  if (!fenceHidden) return;
  const s = pf.settings || {};
  if (s.enableNotify === false) return;

  const threshold = Math.max(5, Math.min(95, Number(s.lowThreshold) || 20));
  pf.http.get(DEVICES_URL).then(function (resp) {
    if (!resp || resp.status !== 200 || !resp.body) return;
    let data;
    try {
      data = JSON.parse(resp.body);
    } catch (_) {
      return;
    }
    const now = pf.time.now();
    const isZh = String(pf.lang || "").indexOf("zh") === 0;
    const list = Array.isArray(data.devices) ? data.devices : [];

    for (let i = 0; i < list.length; i++) {
      const dev = list[i];
      if (!dev || dev.status !== "online" || dev.charging) continue;
      if (typeof dev.capacity !== "number") continue;
      if (dev.capacity <= threshold) {
        const prev = notifiedAt[dev.id] || 0;
        if (now - prev >= COOLDOWN_MS) {
          notifiedAt[dev.id] = now;
          const title = isZh ? "外设低电量提醒" : "Low Peripheral Battery";
          const body = isZh
            ? (dev.name + " 当前电量仅剩 " + dev.capacity + "%")
            : (dev.name + " is at " + dev.capacity + "%");
          try {
            pf.notify(title, body, { sound: !!s.notifySound });
          } catch (_) {}
        }
      } else if (dev.capacity >= threshold + 5) {
        delete notifiedAt[dev.id];
      }
    }
  }).catch(function () {});
}
