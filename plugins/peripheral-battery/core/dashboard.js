(function (global) {
  "use strict";

  var pollTimer = null;
  var isHidden = false;
  var KIND_ICONS = {
    mouse: "🖱️",
    keyboard: "⌨️",
    headset: "🎧",
    controller: "🎮",
    host: "💻",
    other: "🔋"
  };

  function el(id) {
    return document.getElementById(id);
  }

  function clearEl(node) {
    while (node.firstChild) node.removeChild(node.firstChild);
  }

  function make(tag, cls, text) {
    var n = document.createElement(tag);
    if (cls) n.className = cls;
    if (text !== undefined && text !== null) n.textContent = text;
    return n;
  }

  function formatStatusText(dev) {
    var t = global.PecoI18n.t;
    if (dev.status === "charging" || dev.charging) return t("charging");
    if (dev.status === "asleep") return t("asleep");
    if (dev.status === "unsupported") {
      return dev.connectionState === "active" ? t("activeNoBattery") : t("dongleIdle");
    }
    if (dev.status === "offline") return t("offline");
    if (typeof dev.capacity === "number" && dev.capacity <= 20) return t("lowAlertAt") ? (dev.capacity + "%") : "Low";
    return (dev.transport || "2.4G").toUpperCase();
  }

  function renderOfflineBanner() {
    var t = global.PecoI18n.t;
    var banner = el("offline-banner");
    clearEl(banner);
    banner.appendChild(make("div", "offline-title", t("daemonOffline")));
    banner.appendChild(make("div", "offline-desc", t("daemonOfflineDesc")));
    banner.appendChild(make("div", "code-pill", t("daemonCmdHint")));
    var actions = make("div", "modal-actions");
    var retryBtn = make("button", "primary-btn", t("retry"));
    retryBtn.type = "button";
    retryBtn.addEventListener("click", refreshNow);
    actions.appendChild(retryBtn);
    banner.appendChild(actions);
    banner.classList.remove("hidden");
  }

  function renderHeader() {
    var t = global.PecoI18n.t;
    var st = global.PecoStore.state;
    el("topbar-title").textContent = t("title");
    el("btn-scan").title = t("scanBtn");
    el("btn-refresh").title = t("refresh");

    var dot = el("daemon-dot");
    dot.classList.remove("online", "offline");
    dot.classList.add(st.daemonOnline ? "online" : "offline");

    var onlineCount = st.devices.filter(function (d) {
      return d.status === "online" || d.status === "charging";
    }).length;
    el("topbar-meta").textContent = st.daemonOnline ? t("onlineCount", { n: onlineCount }) : "";

    // 清理并重绘附加模块提供的顶部扩展按钮
    var actionsBar = el("topbar-actions");
    var oldExtras = actionsBar.querySelectorAll(".feature-header-btn");
    oldExtras.forEach(function (n) { n.remove(); });
    var extras = global.PecoBatteryFeatures.collectArray("getHeaderActions", st);
    extras.forEach(function (act) {
      var btn = make("button", "icon-btn feature-header-btn", act.label);
      btn.type = "button";
      btn.title = act.title || act.label;
      btn.addEventListener("click", act.onClick);
      actionsBar.insertBefore(btn, actionsBar.firstChild);
    });
  }

  function buildEffectiveDevices() {
    var st = global.PecoStore.state;
    var base = st.devices.slice();
    var extra = global.PecoBatteryFeatures.collectArray("getExtraDevices", st);
    extra.forEach(function (d) {
      if (d && d.id && !base.some(function (x) { return x.id === d.id; })) {
        base.push(d);
      }
    });
    return global.PecoBatteryFeatures.runTransform("transformDevices", base, st);
  }

  function renderCards() {
    var t = global.PecoI18n.t;
    var st = global.PecoStore.state;
    var grid = el("cards-grid");
    var detail = el("detail-panel");
    var scan = el("scan-panel");

    if (st.scanning) {
      grid.classList.add("hidden");
      detail.classList.add("hidden");
      scan.classList.remove("hidden");
      return;
    }
    scan.classList.add("hidden");

    if (st.selectedDeviceId) {
      grid.classList.add("hidden");
      detail.classList.remove("hidden");
      return;
    }
    detail.classList.add("hidden");
    grid.classList.remove("hidden");

    clearEl(grid);
    var devices = buildEffectiveDevices();

    if (devices.length === 0 && st.daemonOnline) {
      grid.appendChild(make("div", "empty-hint", t("noDevices")));
      return;
    }

    var isCompact = el("app").classList.contains("density-compact");
    devices.forEach(function (dev) {
      var card = make("div", "device-card");
      card.dataset.deviceId = dev.id;
      if (dev.status === "asleep") card.classList.add("is-asleep");
      if (dev.status === "unsupported") {
        card.classList.add("is-unsupported");
        if (dev.connectionState === "active") card.classList.add("is-active-nobat");
        else card.classList.add("is-dongle-idle");
      }
      if (dev.status === "offline") card.classList.add("is-offline");

      var head = make("div", "card-head");
      var titleWrap = make("div", "card-title-wrap");
      titleWrap.appendChild(make("span", "device-kind-badge", KIND_ICONS[dev.kind] || KIND_ICONS.other));
      titleWrap.appendChild(make("span", "card-name", dev.name));
      head.appendChild(titleWrap);
      card.appendChild(head);

      var body = make("div", "card-body");
      var ringWrap = make("div", "ring-wrap");
      var ringCanvas = make("canvas", "ring-canvas");
      ringWrap.appendChild(ringCanvas);
      body.appendChild(ringWrap);

      var stats = make("div", "card-stats");
      var statusEl = make("div", "card-status-text", formatStatusText(dev));
      if (dev.charging || dev.status === "charging") statusEl.classList.add("status-charging");
      else if (dev.status === "unsupported") {
        statusEl.classList.add(dev.connectionState === "active" ? "status-active-nobat" : "status-unsupported");
      }
      else if (typeof dev.capacity === "number" && dev.capacity <= 20) statusEl.classList.add("status-low");
      stats.appendChild(statusEl);

      var etaText = dev.status === "unsupported"
        ? t("unsupportedHint")
        : (dev.estimatedMinutesLeft
          ? t("etaLeft", { t: global.PecoI18n.formatDuration(dev.estimatedMinutesLeft) })
          : (dev.vendor || ""));
      stats.appendChild(make("div", "card-eta", etaText));

      var spark = make("canvas", "sparkline-canvas");
      stats.appendChild(spark);
      body.appendChild(stats);
      card.appendChild(body);

      var foot = make("div", "card-foot");
      foot.appendChild(make("span", null, (dev.driver || "").toUpperCase()));
      foot.appendChild(make("span", null, global.PecoI18n.formatAge(dev.readingAgeSec)));
      card.appendChild(foot);

      card.addEventListener("click", function () {
        if (dev.isVirtualHost) return;
        openDetail(dev.id);
      });

      global.PecoBatteryFeatures.runHook("decorateCard", {
        card: card,
        head: head,
        device: dev,
        rerender: renderAll
      });

      grid.appendChild(card);
      global.PecoCharts.drawRing(ringCanvas, dev, isCompact ? 44 : 54);
      global.PecoCharts.drawSparkline(spark, dev.sparkline || [], dev);
    });
  }

  async function openDetail(deviceId) {
    var st = global.PecoStore.state;
    st.selectedDeviceId = deviceId;
    var dev = buildEffectiveDevices().find(function (d) { return d.id === deviceId; });
    if (!dev) {
      st.selectedDeviceId = null;
      renderAll();
      return;
    }

    var panel = el("detail-panel");
    renderCards();
    clearEl(panel);
    var t = global.PecoI18n.t;

    var header = make("div", "detail-header");
    var left = make("div", "card-title-wrap");
    left.appendChild(make("span", "device-kind-badge", KIND_ICONS[dev.kind] || KIND_ICONS.other));
    left.appendChild(make("span", "offline-title", dev.name));
    header.appendChild(left);

    var backBtn = make("button", "secondary-btn", t("back"));
    backBtn.type = "button";
    backBtn.addEventListener("click", function () {
      st.selectedDeviceId = null;
      renderAll();
    });
    header.appendChild(backBtn);
    panel.appendChild(header);

    var metrics = make("div", "detail-metrics");
    var rateText = dev.drainRatePerHour ? (dev.drainRatePerHour + "%/h") : t("unknown");
    var etaText = dev.estimatedMinutesLeft ? global.PecoI18n.formatDuration(dev.estimatedMinutesLeft) : t("unknown");
    var chargedText = dev.lastChargedAt ? new Date(dev.lastChargedAt).toLocaleString() : t("unknown");

    [
      [t("drainRate"), rateText],
      [t("estLeft"), etaText],
      [t("lastCharged"), chargedText]
    ].forEach(function (pair) {
      var box = make("div", "metric-box");
      box.appendChild(make("div", "metric-label", pair[0]));
      box.appendChild(make("div", "metric-value", pair[1]));
      metrics.appendChild(box);
    });
    panel.appendChild(metrics);

    var tabs = make("div", "range-tabs");
    ["24h", "7d"].forEach(function (r) {
      var btn = make("button", "range-tab" + (st.historyRange === r ? " active" : ""), t(r === "24h" ? "range24h" : "range7d"));
      btn.type = "button";
      btn.addEventListener("click", function () {
        st.historyRange = r;
        openDetail(deviceId);
      });
      tabs.appendChild(btn);
    });
    panel.appendChild(tabs);

    var chartCanvas = make("canvas", "history-canvas");
    panel.appendChild(chartCanvas);

    try {
      var hist = await global.PecoApiClient.getHistory(deviceId, st.historyRange);
      global.PecoCharts.drawHistoryChart(chartCanvas, hist.points || [], st.historyRange);
    } catch (err) {
      global.PecoCharts.drawHistoryChart(chartCanvas, [], st.historyRange);
    }
  }

  function renderAll() {
    renderHeader();
    if (!global.PecoStore.state.daemonOnline && global.PecoStore.state.devices.length === 0) {
      renderOfflineBanner();
    } else {
      el("offline-banner").classList.add("hidden");
    }
    renderCards();
    global.PecoBatteryFeatures.runHook("onResize", null);
  }

  async function refreshNow() {
    var st = global.PecoStore.state;
    try {
      var data = await global.PecoApiClient.getDevices();
      st.daemonOnline = true;
      st.updatedAt = data.updatedAt || Date.now();
      st.devices = Array.isArray(data.devices) ? data.devices : [];
      st.hostBattery = data.hostBattery || null;
      await global.PecoBatteryFeatures.runHook("onDevicesUpdated", {
        devices: st.devices,
        hostBattery: st.hostBattery,
        settings: st.settings
      });
      renderAll();
    } catch (err) {
      st.daemonOnline = false;
      renderAll();
    }
  }

  function restartTimer() {
    if (pollTimer) {
      clearInterval(pollTimer);
      pollTimer = null;
    }
    if (isHidden) return;
    var sec = Math.max(5, Number(global.PecoStore.state.settings.pollSeconds) || 15);
    pollTimer = setInterval(refreshNow, sec * 1000);
  }

  function bindHostEvents() {
    el("btn-refresh").addEventListener("click", function () {
      global.PecoApiClient.refreshDevices().then(refreshNow).catch(refreshNow);
    });

    el("btn-scan").addEventListener("click", function () {
      var st = global.PecoStore.state;
      st.scanning = true;
      renderCards();
      global.PecoScanWizard.open(
        el("scan-panel"),
        function () {
          st.scanning = false;
          renderAll();
        },
        function () {
          st.scanning = false;
          refreshNow();
        }
      );
    });

    if (global.pf && global.pf.on) {
      global.pf.on("hide", function () {
        isHidden = true;
        restartTimer();
        global.PecoScanWizard.stop();
      });
      global.pf.on("show", function () {
        isHidden = false;
        refreshNow();
        restartTimer();
      });
      global.pf.on("settings", function (s) {
        global.PecoStore.mergeSettings(s);
        restartTimer();
        renderAll();
      });
      global.pf.on("theme", function () {
        global.PecoBatteryFeatures.runHook("onThemeChanged", global.pf.theme);
        renderAll();
      });
      global.pf.on("lang", function () {
        renderAll();
      });
      global.pf.on("resize", function () {
        global.PecoBatteryFeatures.runHook("onResize", global.pf.fence);
        renderCards();
      });
    }
  }

  function openModal(buildFn) {
    var backdrop = el("modal-backdrop");
    var box = el("modal-box");
    clearEl(box);
    buildFn(box, function close() {
      backdrop.classList.add("hidden");
      clearEl(box);
    });
    backdrop.classList.remove("hidden");
  }

  function bootstrap() {
    if (global.pf && global.pf.settings) {
      global.PecoStore.mergeSettings(global.pf.settings);
    }
    global.PecoBatteryFeatures.initAll({
      store: global.PecoStore,
      openModal: openModal,
      rerender: renderAll,
      refreshNow: refreshNow
    });
    bindHostEvents();
    refreshNow();
    restartTimer();
  }

  if (document.readyState === "loading") {
    document.addEventListener("DOMContentLoaded", bootstrap);
  } else {
    bootstrap();
  }
})(window);
