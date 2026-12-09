(function (global) {
  "use strict";

  if (!global.PecoBatteryFeatures) return;

  var STORAGE_KEY = "peco_battery_personalize_v1";
  var DATA_FILE = "personalize.json";

  global.PecoBatteryFeatures.register("card-personalize", function (ctx) {
    var prefs = {
      order: [],
      aliases: {},
      kinds: {},
      hidden: [],
      thresholds: {}
    };
    var dragSourceId = null;

    function loadPrefs() {
      try {
        var raw = global.localStorage && global.localStorage.getItem(STORAGE_KEY);
        if (raw) {
          var parsed = JSON.parse(raw);
          if (parsed && typeof parsed === "object") Object.assign(prefs, parsed);
        }
      } catch (err) { /* ignore storage errors */ }

      if (global.pf && global.pf.data && global.pf.data.read) {
        global.pf.data.read(DATA_FILE).then(function (txt) {
          if (!txt) return;
          try {
            var p = JSON.parse(txt);
            if (p && typeof p === "object") {
              Object.assign(prefs, p);
              ctx.rerender();
            }
          } catch (e) { /* ignore */ }
        }).catch(function () {});
      }
    }

    function savePrefs() {
      try {
        if (global.localStorage) {
          global.localStorage.setItem(STORAGE_KEY, JSON.stringify(prefs));
        }
      } catch (err) { /* ignore */ }

      if (global.pf && global.pf.data && global.pf.data.write) {
        global.pf.data.write(DATA_FILE, JSON.stringify(prefs)).catch(function () {});
      }
    }

    function isEnabled() {
      return !ctx.store || ctx.store.state.settings.enablePersonalize !== false;
    }

    function openDeviceMenu(dev) {
      var t = global.PecoI18n.t;
      ctx.openModal(function (box, close) {
        var title = document.createElement("div");
        title.className = "offline-title";
        title.textContent = prefs.aliases[dev.id] || dev.name;
        box.appendChild(title);

        var nameLbl = document.createElement("div");
        nameLbl.className = "metric-label";
        nameLbl.textContent = t("rename");
        var nameInput = document.createElement("input");
        nameInput.type = "text";
        nameInput.className = "field-input";
        nameInput.value = prefs.aliases[dev.id] || dev.name;

        var kindLbl = document.createElement("div");
        kindLbl.className = "metric-label";
        kindLbl.textContent = t("iconType");
        var kindSel = document.createElement("select");
        kindSel.className = "field-select";
        [
          ["mouse", t("kindMouse")],
          ["keyboard", t("kindKeyboard")],
          ["headset", t("kindHeadset")],
          ["controller", t("kindController")],
          ["other", t("kindOther")]
        ].forEach(function (pair) {
          var o = document.createElement("option");
          o.value = pair[0];
          o.textContent = pair[1];
          if ((prefs.kinds[dev.id] || dev.kind) === pair[0]) o.selected = true;
          kindSel.appendChild(o);
        });

        var thrLbl = document.createElement("div");
        thrLbl.className = "metric-label";
        thrLbl.textContent = t("lowAlertAt");
        var thrInput = document.createElement("input");
        thrInput.type = "number";
        thrInput.min = "5";
        thrInput.max = "95";
        thrInput.className = "field-input";
        thrInput.placeholder = String(ctx.store.state.settings.lowThreshold || 20);
        if (prefs.thresholds[dev.id] !== undefined) {
          thrInput.value = String(prefs.thresholds[dev.id]);
        }

        box.appendChild(nameLbl);
        box.appendChild(nameInput);
        box.appendChild(kindLbl);
        box.appendChild(kindSel);
        box.appendChild(thrLbl);
        box.appendChild(thrInput);

        var actions = document.createElement("div");
        actions.className = "modal-actions";

        var hideBtn = document.createElement("button");
        hideBtn.type = "button";
        hideBtn.className = "secondary-btn";
        hideBtn.textContent = t("hideDevice");
        hideBtn.addEventListener("click", function () {
          if (prefs.hidden.indexOf(dev.id) === -1) prefs.hidden.push(dev.id);
          savePrefs();
          close();
          ctx.rerender();
        });

        var cancelBtn = document.createElement("button");
        cancelBtn.type = "button";
        cancelBtn.className = "secondary-btn";
        cancelBtn.textContent = t("cancel");
        cancelBtn.addEventListener("click", close);

        var saveBtn = document.createElement("button");
        saveBtn.type = "button";
        saveBtn.className = "primary-btn";
        saveBtn.textContent = t("save");
        saveBtn.addEventListener("click", function () {
          var newName = nameInput.value.trim();
          if (newName && newName !== dev.name) prefs.aliases[dev.id] = newName;
          else delete prefs.aliases[dev.id];
          prefs.kinds[dev.id] = kindSel.value;
          var thrVal = parseInt(thrInput.value, 10);
          if (Number.isFinite(thrVal) && thrVal >= 5 && thrVal <= 95) {
            prefs.thresholds[dev.id] = thrVal;
          } else {
            delete prefs.thresholds[dev.id];
          }
          savePrefs();
          close();
          ctx.rerender();
        });

        actions.appendChild(hideBtn);
        actions.appendChild(cancelBtn);
        actions.appendChild(saveBtn);
        box.appendChild(actions);
      });
    }

    function openHiddenManager(allDevices) {
      var t = global.PecoI18n.t;
      ctx.openModal(function (box, close) {
        var title = document.createElement("div");
        title.className = "offline-title";
        title.textContent = t("restoreHidden", { n: prefs.hidden.length });
        box.appendChild(title);

        var list = document.createElement("div");
        list.className = "hidden-list";
        if (prefs.hidden.length === 0) {
          var empty = document.createElement("div");
          empty.className = "empty-hint";
          empty.textContent = t("noHidden");
          list.appendChild(empty);
        } else {
          prefs.hidden.forEach(function (id) {
            var dev = allDevices.find(function (d) { return d.id === id; });
            var row = document.createElement("div");
            row.className = "hidden-row";
            var span = document.createElement("span");
            span.textContent = prefs.aliases[id] || (dev && dev.name) || id;
            var btn = document.createElement("button");
            btn.type = "button";
            btn.className = "secondary-btn";
            btn.textContent = t("restoreBtn");
            btn.addEventListener("click", function () {
              prefs.hidden = prefs.hidden.filter(function (x) { return x !== id; });
              savePrefs();
              close();
              ctx.rerender();
            });
            row.appendChild(span);
            row.appendChild(btn);
            list.appendChild(row);
          });
        }
        box.appendChild(list);

        var actions = document.createElement("div");
        actions.className = "modal-actions";
        var closeBtn = document.createElement("button");
        closeBtn.type = "button";
        closeBtn.className = "primary-btn";
        closeBtn.textContent = t("back");
        closeBtn.addEventListener("click", close);
        actions.appendChild(closeBtn);
        box.appendChild(actions);
      });
    }

    return {
      init: loadPrefs,
      transformDevices: function (devices) {
        if (!isEnabled()) return devices;
        var filtered = devices.filter(function (d) {
          return prefs.hidden.indexOf(d.id) === -1;
        }).map(function (d) {
          var clone = Object.assign({}, d);
          if (prefs.aliases[d.id]) clone.name = prefs.aliases[d.id];
          if (prefs.kinds[d.id]) clone.kind = prefs.kinds[d.id];
          if (prefs.thresholds[d.id] !== undefined) clone.customThreshold = prefs.thresholds[d.id];
          return clone;
        });

        if (prefs.order.length > 0) {
          filtered.sort(function (a, b) {
            var ia = prefs.order.indexOf(a.id);
            var ib = prefs.order.indexOf(b.id);
            if (ia === -1 && ib === -1) return 0;
            if (ia === -1) return 1;
            if (ib === -1) return -1;
            return ia - ib;
          });
        }
        return filtered;
      },
      decorateCard: function (info) {
        if (!isEnabled() || !info || !info.card || !info.head || !info.device) return;
        var dev = info.device;

        var menuBtn = document.createElement("button");
        menuBtn.type = "button";
        menuBtn.className = "card-menu-btn";
        menuBtn.textContent = "⋯";
        menuBtn.addEventListener("click", function (ev) {
          ev.stopPropagation();
          openDeviceMenu(dev);
        });
        info.head.appendChild(menuBtn);

        info.card.draggable = true;
        info.card.addEventListener("dragstart", function (ev) {
          dragSourceId = dev.id;
          info.card.classList.add("is-dragging");
          if (ev.dataTransfer) ev.dataTransfer.setData("text/plain", dev.id);
        });
        info.card.addEventListener("dragend", function () {
          dragSourceId = null;
          info.card.classList.remove("is-dragging");
        });
        info.card.addEventListener("dragover", function (ev) {
          ev.preventDefault();
          info.card.classList.add("drag-over");
        });
        info.card.addEventListener("dragleave", function () {
          info.card.classList.remove("drag-over");
        });
        info.card.addEventListener("drop", function (ev) {
          ev.preventDefault();
          info.card.classList.remove("drag-over");
          if (!dragSourceId || dragSourceId === dev.id) return;
          var ids = (ctx.store.state.devices || []).map(function (x) { return x.id; });
          prefs.order.forEach(function (id) {
            if (ids.indexOf(id) === -1) ids.push(id);
          });
          var from = ids.indexOf(dragSourceId);
          var to = ids.indexOf(dev.id);
          if (from === -1 || to === -1) return;
          ids.splice(to, 0, ids.splice(from, 1)[0]);
          prefs.order = ids;
          savePrefs();
          info.rerender();
        });
      },
      getHeaderActions: function (state) {
        if (!isEnabled() || prefs.hidden.length === 0) return [];
        return [{
          label: global.PecoI18n.t("restoreHidden", { n: prefs.hidden.length }),
          onClick: function () { openHiddenManager(state.devices || []); }
        }];
      }
    };
  });
})(window);
