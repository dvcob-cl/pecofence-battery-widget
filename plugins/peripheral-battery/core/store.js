(function (global) {
  "use strict";

  var state = {
    daemonOnline: false,
    updatedAt: 0,
    devices: [],
    hostBattery: null,
    selectedDeviceId: null,
    historyRange: "24h",
    scanning: false,
    settings: {
      pollSeconds: 15,
      lowThreshold: 20,
      enableNotify: true,
      notifySound: false,
      enablePersonalize: true,
      density: "auto",
      showHostBattery: true
    }
  };

  function mergeSettings(raw) {
    if (!raw || typeof raw !== "object") return;
    Object.keys(state.settings).forEach(function (k) {
      if (raw[k] !== undefined && raw[k] !== null) {
        state.settings[k] = raw[k];
      }
    });
  }

  global.PecoStore = {
    state: state,
    mergeSettings: mergeSettings
  };
})(window);
