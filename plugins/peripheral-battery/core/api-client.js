(function (global) {
  "use strict";

  var BASE_URL = "http://127.0.0.1:19215";

  async function request(method, path, payload) {
    var url = BASE_URL + path;
    var hasPfHttp = global.pf && global.pf.http;

    if (hasPfHttp) {
      var resp = method === "POST"
        ? await global.pf.http.post(url, {
            headers: { "Content-Type": "application/json" },
            body: payload ? JSON.stringify(payload) : "{}"
          })
        : await global.pf.http.get(url);

      if (!resp || resp.status >= 400) {
        throw new Error("HTTP " + (resp ? resp.status : "error"));
      }
      return resp.body ? JSON.parse(resp.body) : {};
    }

    // 仅在纯浏览器独立预览调试（非 PecoFence 宿主）时回退原生 fetch
    var opts = { method: method };
    if (method === "POST") {
      opts.headers = { "Content-Type": "application/json" };
      opts.body = payload ? JSON.stringify(payload) : "{}";
    }
    var r = await fetch(url, opts);
    if (!r.ok) throw new Error("HTTP " + r.status);
    return await r.json();
  }

  global.PecoApiClient = {
    getHealth: function () { return request("GET", "/api/health"); },
    getDevices: function () { return request("GET", "/api/devices"); },
    refreshDevices: function () { return request("POST", "/api/devices/refresh", {}); },
    getHistory: function (id, range) {
      return request("GET", "/api/devices/" + encodeURIComponent(id) + "/history?range=" + encodeURIComponent(range || "24h"));
    },
    startScan: function () { return request("POST", "/api/scan/start", {}); },
    getScanStatus: function () { return request("GET", "/api/scan/status"); },
    calibrate: function (payload) { return request("POST", "/api/scan/calibrate", payload); }
  };
})(window);
