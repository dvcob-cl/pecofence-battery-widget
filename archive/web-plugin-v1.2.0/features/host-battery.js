(function (global) {
  "use strict";

  if (!global.PecoBatteryFeatures) return;

  global.PecoBatteryFeatures.register("host-battery", function (ctx) {
    var cachedSysBattery = null;

    async function pollSysBattery() {
      if (!global.pf || !global.pf.sys || !global.pf.sys.battery) return;
      try {
        cachedSysBattery = await global.pf.sys.battery();
      } catch (err) {
        cachedSysBattery = null;
      }
    }

    return {
      init: function () {
        pollSysBattery();
      },
      onDevicesUpdated: function () {
        pollSysBattery();
      },
      getExtraDevices: function (state) {
        if (!state || !state.settings || !state.settings.showHostBattery) return [];

        var src = cachedSysBattery || state.hostBattery;
        if (!src || typeof src.capacity !== "number") {
          if (src && typeof src.percent === "number") {
            return [{
              id: "host:battery",
              name: global.PecoI18n ? global.PecoI18n.t("hostBatteryName") : "System Battery",
              vendor: "Windows",
              kind: "host",
              transport: "internal",
              driver: "acpi",
              capacity: src.percent,
              charging: !!src.plugged,
              status: src.plugged ? "charging" : "online",
              readingAgeSec: 0,
              sparkline: [],
              isVirtualHost: true
            }];
          }
          return [];
        }

        return [{
          id: "host:battery",
          name: global.PecoI18n ? global.PecoI18n.t("hostBatteryName") : "System Battery",
          vendor: "Windows",
          kind: "host",
          transport: "internal",
          driver: "acpi",
          capacity: src.capacity,
          charging: !!src.charging,
          status: src.charging ? "charging" : "online",
          readingAgeSec: 0,
          sparkline: [],
          isVirtualHost: true
        }];
      }
    };
  });
})(window);
