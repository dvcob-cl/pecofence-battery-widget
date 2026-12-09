(function (global) {
  "use strict";

  var pollTimer = null;
  var selectedCand = null;

  function clearEl(el) {
    while (el.firstChild) el.removeChild(el.firstChild);
  }

  function makeEl(tag, cls, text) {
    var el = document.createElement(tag);
    if (cls) el.className = cls;
    if (text !== undefined && text !== null) el.textContent = text;
    return el;
  }

  function stopPoll() {
    if (pollTimer) {
      clearInterval(pollTimer);
      pollTimer = null;
    }
  }

  function openWizard(container, onClose, onSaved) {
    selectedCand = null;
    renderWizard(container, { active: false, remainingSec: 0, candidates: [] }, onClose, onSaved);
  }

  async function beginScan(container, onClose, onSaved) {
    stopPoll();
    try {
      await global.PecoApiClient.startScan();
      pollTimer = setInterval(async function () {
        try {
          var status = await global.PecoApiClient.getScanStatus();
          renderWizard(container, status, onClose, onSaved);
          if (!status.active) stopPoll();
        } catch (err) {
          stopPoll();
        }
      }, 1000);
      var first = await global.PecoApiClient.getScanStatus();
      renderWizard(container, first, onClose, onSaved);
    } catch (err) {
      renderWizard(container, { active: false, error: err.message, candidates: [] }, onClose, onSaved);
    }
  }

  function renderWizard(container, status, onClose, onSaved) {
    var t = global.PecoI18n.t;
    clearEl(container);

    var header = makeEl("div", "detail-header");
    header.appendChild(makeEl("div", "offline-title", t("scanTitle")));
    var closeBtn = makeEl("button", "secondary-btn", t("back"));
    closeBtn.type = "button";
    closeBtn.addEventListener("click", function () {
      stopPoll();
      onClose();
    });
    header.appendChild(closeBtn);
    container.appendChild(header);

    container.appendChild(makeEl("div", "offline-desc", t("scanDesc")));

    var bar = makeEl("div", "topbar-actions");
    var startBtn = makeEl("button", "primary-btn", status.active
      ? t("scanRunning", { n: status.remainingSec, c: (status.candidates || []).length })
      : t("scanStart"));
    startBtn.type = "button";
    startBtn.disabled = !!status.active;
    startBtn.addEventListener("click", function () {
      beginScan(container, onClose, onSaved);
    });
    bar.appendChild(startBtn);
    container.appendChild(bar);

    if (selectedCand) {
      renderCalibrateForm(container, selectedCand, onClose, onSaved);
      return;
    }

    var list = makeEl("div", "scan-list");
    var cands = status.candidates || [];
    if (cands.length === 0) {
      list.appendChild(makeEl("div", "empty-hint", t("scanEmpty")));
    } else {
      cands.forEach(function (c) {
        var row = makeEl("div", "scan-item");
        var info = makeEl("div");
        info.appendChild(makeEl("div", "card-name", c.name + " [" + c.reportKind + " #" + c.reportId + " @" + c.byteOffset + "]"));
        info.appendChild(makeEl("div", "card-eta", "val=" + c.rawValue + " | seen=[" + (c.observedValues || []).join(",") + "]"));
        var pickBtn = makeEl("button", "secondary-btn", t("scanPick"));
        pickBtn.type = "button";
        pickBtn.addEventListener("click", function () {
          selectedCand = c;
          renderWizard(container, status, onClose, onSaved);
        });
        row.appendChild(info);
        row.appendChild(pickBtn);
        list.appendChild(row);
      });
    }
    container.appendChild(list);
  }

  function renderCalibrateForm(container, cand, onClose, onSaved) {
    var t = global.PecoI18n.t;
    var form = makeEl("div", "scan-form");

    var nameInput = makeEl("input", "field-input");
    nameInput.type = "text";
    nameInput.value = cand.name || "";
    nameInput.placeholder = t("calName");

    var kindSelect = makeEl("select", "field-select");
    [
      ["mouse", t("kindMouse")],
      ["keyboard", t("kindKeyboard")],
      ["headset", t("kindHeadset")],
      ["controller", t("kindController")],
      ["other", t("kindOther")]
    ].forEach(function (opt) {
      var o = document.createElement("option");
      o.value = opt[0];
      o.textContent = opt[1];
      kindSelect.appendChild(o);
    });

    var actualInput = makeEl("input", "field-input");
    actualInput.type = "number";
    actualInput.min = "1";
    actualInput.max = "100";
    actualInput.placeholder = t("calActual") + " (" + cand.rawValue + ")";

    form.appendChild(nameInput);
    form.appendChild(kindSelect);
    form.appendChild(actualInput);
    container.appendChild(form);

    var actions = makeEl("div", "modal-actions");
    var cancelBtn = makeEl("button", "secondary-btn", t("cancel"));
    cancelBtn.type = "button";
    cancelBtn.addEventListener("click", function () {
      selectedCand = null;
      renderWizard(container, { active: false, candidates: [cand] }, onClose, onSaved);
    });

    var saveBtn = makeEl("button", "primary-btn", t("calSave"));
    saveBtn.type = "button";
    saveBtn.addEventListener("click", async function () {
      var actualVal = parseInt(actualInput.value, 10);
      await global.PecoApiClient.calibrate({
        candidateId: cand.candidateId,
        name: nameInput.value.trim() || cand.name,
        kind: kindSelect.value,
        vendorId: cand.vendorId,
        productId: cand.productId,
        usagePage: cand.usagePage,
        usage: cand.usage,
        reportKind: cand.reportKind,
        reportId: cand.reportId,
        readLength: cand.readLength,
        byteOffset: cand.byteOffset,
        rawValue: cand.rawValue,
        actualPercent: Number.isFinite(actualVal) ? actualVal : null,
        scaleMin: 0,
        scaleMax: 100
      });
      stopPoll();
      onSaved();
    });

    actions.appendChild(cancelBtn);
    actions.appendChild(saveBtn);
    container.appendChild(actions);
  }

  global.PecoScanWizard = {
    open: openWizard,
    stop: stopPoll
  };
})(window);
