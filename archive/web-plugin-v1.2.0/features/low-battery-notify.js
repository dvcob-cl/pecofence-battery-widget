(function (global) {
  "use strict";

  if (!global.PecoBatteryFeatures) return;

  var COOLDOWN_MS = 30 * 60 * 1000;

  global.PecoBatteryFeatures.register("low-battery-notify", function () {
    var lastAlertAt = {};

    function sendNotice(title, body, sound) {
      if (global.pf && global.pf.notify) {
        return global.pf.notify(title, body, { sound: !!sound }).catch(function () {});
      }
      if (global.Notification) {
        if (global.Notification.permission === "granted") {
          new global.Notification(title, { body: body });
        } else if (global.Notification.permission !== "denied") {
          global.Notification.requestPermission().then(function (perm) {
            if (perm === "granted") new global.Notification(title, { body: body });
          }).catch(function () {});
        }
      }
    }

    return {
      onDevicesUpdated: function (payload) {
        if (!payload || !payload.settings || !payload.settings.enableNotify) return;
        var globalThr = Math.max(5, Math.min(95, Number(payload.settings.lowThreshold) || 20));
        var now = Date.now();
        var t = global.PecoI18n.t;

        (payload.devices || []).forEach(function (dev) {
          if (dev.status !== "online" || dev.charging) {
            if (dev.charging) delete lastAlertAt[dev.id];
            return;
          }
          if (typeof dev.capacity !== "number") return;
          var thr = typeof dev.customThreshold === "number" ? dev.customThreshold : globalThr;
          if (dev.capacity <= thr) {
            var last = lastAlertAt[dev.id] || 0;
            if (now - last >= COOLDOWN_MS) {
              lastAlertAt[dev.id] = now;
              sendNotice(
                t("lowNotifyTitle"),
                t("lowNotifyBody", { name: dev.name, cap: dev.capacity }),
                payload.settings.notifySound
              );
            }
          } else if (dev.capacity >= thr + 5) {
            delete lastAlertAt[dev.id];
          }
        });
      }
    };
  });
})(window);
