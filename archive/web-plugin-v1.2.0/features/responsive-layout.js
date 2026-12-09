(function (global) {
  "use strict";

  if (!global.PecoBatteryFeatures) return;

  global.PecoBatteryFeatures.register("responsive-layout", function (ctx) {
    function applyTheme(theme) {
      var th = theme || (global.pf && global.pf.theme) || "dark";
      document.body.classList.remove("theme-dark", "theme-light");
      document.body.classList.add(th === "light" ? "theme-light" : "theme-dark");
    }

    function applyDensity(fence) {
      var shell = document.getElementById("app");
      if (!shell) return;
      var pref = (ctx.store && ctx.store.state.settings.density) || "auto";
      var w = (fence && fence.width) || global.innerWidth || 400;

      shell.classList.remove("density-compact", "density-comfortable");
      if (pref === "compact" || (pref === "auto" && w < 360)) {
        shell.classList.add("density-compact");
      } else if (pref === "comfortable" || (pref === "auto" && w >= 420)) {
        shell.classList.add("density-comfortable");
      }
    }

    return {
      init: function () {
        applyTheme();
        applyDensity(global.pf && global.pf.fence);
        if (global.ResizeObserver) {
          var ro = new global.ResizeObserver(function () {
            applyDensity(global.pf && global.pf.fence);
          });
          ro.observe(document.documentElement);
        } else {
          global.addEventListener("resize", function () { applyDensity(); });
        }
      },
      onThemeChanged: function (th) {
        applyTheme(th);
      },
      onResize: function (fence) {
        applyTheme();
        applyDensity(fence);
      }
    };
  });
})(window);
