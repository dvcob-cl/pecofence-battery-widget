(function (global) {
  "use strict";

  function isLightTheme() {
    return document.body && document.body.classList.contains("theme-light");
  }

  function ringColor(device) {
    if (device.status === "asleep" || device.status === "offline") return "#64748b";
    if (device.charging || device.status === "charging") return "#38bdf8";
    var cap = typeof device.capacity === "number" ? device.capacity : 0;
    if (cap <= 20) return "#ef4444";
    if (cap <= 49) return "#f59e0b";
    return "#22c55e";
  }

  function setupCanvasDpr(canvas, width, height) {
    var dpr = global.devicePixelRatio || 1;
    canvas.width = Math.round(width * dpr);
    canvas.height = Math.round(height * dpr);
    var ctx = canvas.getContext("2d");
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    return ctx;
  }

  function drawRing(canvas, device, size) {
    var s = size || 54;
    var ctx = setupCanvasDpr(canvas, s, s);
    var cx = s / 2;
    var cy = s / 2;
    var r = s / 2 - 5;
    var cap = typeof device.capacity === "number" ? Math.max(0, Math.min(100, device.capacity)) : 0;
    var awake = device.status === "online" || device.status === "charging";
    var color = ringColor(device);
    var light = isLightTheme();

    ctx.clearRect(0, 0, s, s);

    // 底环
    ctx.beginPath();
    ctx.arc(cx, cy, r, 0, Math.PI * 2);
    ctx.strokeStyle = light ? "rgba(15,23,42,0.12)" : "rgba(255,255,255,0.12)";
    ctx.lineWidth = 4.5;
    ctx.stroke();

    // 进度弧
    if (cap > 0) {
      var start = -Math.PI / 2;
      var end = start + (Math.PI * 2 * (cap / 100));
      ctx.beginPath();
      ctx.arc(cx, cy, r, start, end);
      ctx.strokeStyle = awake ? color : (light ? "rgba(100,116,139,0.55)" : "rgba(148,163,184,0.45)");
      ctx.lineWidth = 4.5;
      ctx.lineCap = "round";
      ctx.stroke();
    }

    // 中心文字
    ctx.fillStyle = light ? "#0f172a" : "#f4f6fb";
    ctx.textAlign = "center";
    ctx.textBaseline = "middle";
    if (typeof device.capacity === "number") {
      ctx.font = "600 " + (s < 48 ? "11px" : "12.5px") + " Segoe UI, sans-serif";
      var label = cap + "%";
      if (device.charging) label = "⚡" + cap;
      ctx.fillText(label, cx, cy + 0.5);
    } else {
      ctx.font = "600 12px Segoe UI, sans-serif";
      ctx.fillStyle = light ? "#64748b" : "#94a3b8";
      ctx.fillText("--", cx, cy + 0.5);
    }
  }

  function drawSparkline(canvas, values, device) {
    var w = canvas.clientWidth || 150;
    var h = canvas.clientHeight || 22;
    var ctx = setupCanvasDpr(canvas, w, h);
    ctx.clearRect(0, 0, w, h);

    if (!Array.isArray(values) || values.length < 2) {
      ctx.beginPath();
      ctx.moveTo(2, h - 5);
      ctx.lineTo(w - 2, h - 5);
      ctx.strokeStyle = isLightTheme() ? "rgba(15,23,42,0.1)" : "rgba(255,255,255,0.1)";
      ctx.lineWidth = 1;
      ctx.stroke();
      return;
    }

    var color = ringColor(device);
    ctx.beginPath();
    for (var i = 0; i < values.length; i++) {
      var x = 2 + (i / (values.length - 1)) * (w - 4);
      var y = h - 3 - (Math.max(0, Math.min(100, values[i])) / 100) * (h - 6);
      if (i === 0) ctx.moveTo(x, y);
      else ctx.lineTo(x, y);
    }
    ctx.strokeStyle = color;
    ctx.lineWidth = 1.6;
    ctx.lineJoin = "round";
    ctx.stroke();
  }

  function drawHistoryChart(canvas, points, range) {
    var w = canvas.clientWidth || 320;
    var h = canvas.clientHeight || 156;
    var ctx = setupCanvasDpr(canvas, w, h);
    var light = isLightTheme();
    ctx.clearRect(0, 0, w, h);

    var padL = 32;
    var padR = 10;
    var padT = 10;
    var padB = 22;
    var cw = Math.max(40, w - padL - padR);
    var ch = Math.max(40, h - padT - padB);

    // 水平参考网格 (0, 50, 100)
    ctx.font = "10.5px Segoe UI, sans-serif";
    ctx.textAlign = "right";
    ctx.textBaseline = "middle";
    [0, 50, 100].forEach(function (v) {
      var y = padT + ch - (v / 100) * ch;
      ctx.beginPath();
      ctx.moveTo(padL, y);
      ctx.lineTo(w - padR, y);
      ctx.strokeStyle = light ? "rgba(15,23,42,0.1)" : "rgba(255,255,255,0.1)";
      ctx.lineWidth = 1;
      ctx.stroke();
      ctx.fillStyle = light ? "rgba(15,23,42,0.5)" : "rgba(244,246,251,0.5)";
      ctx.fillText(v + "%", padL - 5, y);
    });

    if (!Array.isArray(points) || points.length === 0) {
      ctx.textAlign = "center";
      ctx.fillStyle = light ? "rgba(15,23,42,0.55)" : "rgba(244,246,251,0.55)";
      ctx.fillText(global.PecoI18n.t("noHistory"), padL + cw / 2, padT + ch / 2);
      return;
    }

    var minT = points[0].t;
    var maxT = points[points.length - 1].t;
    if (maxT <= minT) minT = maxT - 3600000;

    // 渐变填充
    ctx.beginPath();
    var firstX = padL;
    var lastX = padL + cw;
    for (var i = 0; i < points.length; i++) {
      var px = padL + ((points[i].t - minT) / (maxT - minT)) * cw;
      var py = padT + ch - (Math.max(0, Math.min(100, points[i].c)) / 100) * ch;
      if (i === 0) {
        firstX = px;
        ctx.moveTo(px, py);
      } else {
        ctx.lineTo(px, py);
      }
      lastX = px;
    }

    ctx.strokeStyle = "#38bdf8";
    ctx.lineWidth = 2;
    ctx.lineJoin = "round";
    ctx.stroke();

    ctx.lineTo(lastX, padT + ch);
    ctx.lineTo(firstX, padT + ch);
    ctx.closePath();
    var grad = ctx.createLinearGradient(0, padT, 0, padT + ch);
    grad.addColorStop(0, "rgba(56,189,248,0.28)");
    grad.addColorStop(1, "rgba(56,189,248,0.02)");
    ctx.fillStyle = grad;
    ctx.fill();

    // 充电点高亮标记
    points.forEach(function (pt) {
      if (pt.ch === 1) {
        var cx = padL + ((pt.t - minT) / (maxT - minT)) * cw;
        var cy = padT + ch - (pt.c / 100) * ch;
        ctx.beginPath();
        ctx.arc(cx, cy, 2.8, 0, Math.PI * 2);
        ctx.fillStyle = "#22c55e";
        ctx.fill();
      }
    });

    // 时间轴首尾标签
    ctx.textAlign = "left";
    ctx.textBaseline = "top";
    ctx.fillStyle = light ? "rgba(15,23,42,0.55)" : "rgba(244,246,251,0.55)";
    ctx.fillText(formatAxisTime(minT, range), padL, padT + ch + 5);
    ctx.textAlign = "right";
    ctx.fillText(formatAxisTime(maxT, range), w - padR, padT + ch + 5);
  }

  function formatAxisTime(ms, range) {
    var d = new Date(ms);
    if (range === "7d") {
      return (d.getMonth() + 1) + "/" + d.getDate() + " " + pad2(d.getHours()) + ":00";
    }
    return pad2(d.getHours()) + ":" + pad2(d.getMinutes());
  }

  function pad2(n) {
    return n < 10 ? "0" + n : String(n);
  }

  global.PecoCharts = {
    drawRing: drawRing,
    drawSparkline: drawSparkline,
    drawHistoryChart: drawHistoryChart
  };
})(window);
