(function (global) {
  "use strict";

  // 独立附加模块安全注册器：
  // 1. 主体仅通过此注册器调用扩展点，不硬编码引用任何 features/*；
  // 2. 任意附加模块文件缺失、关闭或报错 >= 3 次自动熔断降级，核心主体仍保持 100% 正常运转。
  var MAX_ERRORS = 3;
  var modules = [];

  function register(name, factory) {
    if (!name || typeof factory !== "function") return;
    modules.push({
      name: name,
      factory: factory,
      instance: null,
      errorCount: 0,
      degraded: false
    });
  }

  function safeCall(mod, fnName, args) {
    if (!mod || mod.degraded || !mod.instance) return undefined;
    var fn = mod.instance[fnName];
    if (typeof fn !== "function") return undefined;
    try {
      return fn.apply(mod.instance, args || []);
    } catch (err) {
      mod.errorCount += 1;
      if (mod.errorCount >= MAX_ERRORS) {
        mod.degraded = true;
      }
      if (global.console && console.warn) {
        console.warn("[SafeFeatureRegistry]", mod.name, fnName, err);
      }
      return undefined;
    }
  }

  function initAll(ctx) {
    modules.forEach(function (mod) {
      if (mod.degraded || mod.instance) return;
      try {
        mod.instance = mod.factory(ctx) || {};
        if (typeof mod.instance.init === "function") {
          mod.instance.init(ctx);
        }
      } catch (err) {
        mod.degraded = true;
        if (global.console && console.warn) {
          console.warn("[SafeFeatureRegistry] init failed:", mod.name, err);
        }
      }
    });
  }

  function runHook(fnName, arg) {
    modules.forEach(function (mod) {
      safeCall(mod, fnName, [arg]);
    });
  }

  function runTransform(fnName, initialValue, extra) {
    var current = initialValue;
    modules.forEach(function (mod) {
      var next = safeCall(mod, fnName, [current, extra]);
      if (next !== undefined && next !== null) {
        current = next;
      }
    });
    return current;
  }

  function collectArray(fnName, arg) {
    var out = [];
    modules.forEach(function (mod) {
      var res = safeCall(mod, fnName, [arg]);
      if (Array.isArray(res)) {
        res.forEach(function (item) { out.push(item); });
      }
    });
    return out;
  }

  function getStatus() {
    return modules.map(function (m) {
      return { name: m.name, degraded: m.degraded, errors: m.errorCount };
    });
  }

  global.PecoBatteryFeatures = {
    register: register,
    initAll: initAll,
    runHook: runHook,
    runTransform: runTransform,
    collectArray: collectArray,
    getStatus: getStatus
  };
})(window);
