# 04 - 外部 Agent 审查清单与 PecoFence 合规自检指南

本文档为后续介入审查本项目的其他 Agent 或大模型提供逐条核验清单。

---

## 1. 安全与权限边界核验（PecoFence `AGENTS.md` Section 5）

- [ ] **最小权限原则**：`plugins/peripheral-battery/plugin.json` 仅声明 `permissions.local.loopback`（端口 `19215`、`PecoBatteryDaemon`）、`notify`、`background`；**未声明** `network`、`system`、`clipboard`、`folders`、`camera`、`screen` 等任何敏感权限。
- [ ] **零公网流量**：所有 JS/HTML/CSS 文件无任何 `https://` / `http://` 公网请求、无 CDN 资源引用、无遥测。
- [ ] **本地回环唯一通信通道**：Web 插件中通过 `pf.http` 请求 `http://127.0.0.1:19215/api/*`；`LocalHttpServer` 仅监听 `http://127.0.0.1:19215/`，不监听 `0.0.0.0` 或局域网网卡。
- [ ] **严禁插件修改系统自启**：自启脚本 `scripts/install-autostart.ps1` 位于插件包之外，由用户显式运行；插件内部 JS 没有任何系统修改逻辑。
- [ ] **隐私保护**：两张商店截图 `screenshot.png` / `screenshot.zh.png` 使用演示设备数据生成，无用户真实姓名、邮箱、IP、MAC 或凭证。

---

## 2. CSP 与代码规范核验（PecoFence `AGENTS.md` Section 1, 2, 4, 6）

- [ ] `index.html` 中不存在 `<script>...</script>` 内联代码、`<style>` 标签、`style="..."` 属性、`on*=` 事件属性、`data:`/`blob:` URL、`<iframe>`。
- [ ] 全部 JS 文件无 `eval`、`new Function`、`Function(...)`、字符串形式 `setTimeout/setInterval`、动态 `import()`。
- [ ] 全部文本文件为 UTF-8，除 `README.md` 外文件名全部小写，单行长度 `<= 1000` 字符，无代码压缩或混淆。
- [ ] `README.md` 明确说明向 `PecoBatteryDaemon`（端口 `19215`）发送的请求与用途，并包含 MIT 协议及 `battery-hub/battery-hub` 致谢。
- [ ] `screenshot.png` 与 `screenshot.zh.png` 为标准 PNG，尺寸严格等于 `640 × 400 px`，文件大小 `< 300 KB`。
- [ ] 围栏隐藏节能：`pf.on("hide")` 时 `dashboard.js` 立即停止轮询定时器，`pf.on("show")` 时恢复。

---

## 3. 附加模块独立性与容错核验

审查时可执行以下破坏性验证：
1. 临时移除或禁用任意一个附加模块脚本（`features/low-battery-notify.js`、`features/card-personalize.js`、`features/responsive-layout.js`、`features/host-battery.js`、`main.js`）；
2. 在无头 Edge / WebView2 中打开 `plugins/peripheral-battery/index.html`；
3. 确认：
   - 控制台 0 未捕获异常；
   - 设备列表、彩色电量环、Sparkline、点击展开 24h/7d 历史曲线、30s 扫描向导均正常运转；
   - 在任意模块注入故意抛错的测试钩子，连续触发 3 次后 `PecoBatteryFeatures.getStatus()` 显示该模块为 `degraded: true`，主体画面无闪烁或崩溃。

---

## 4. 开源协议合规核验

- 参考项目 `battery-hub/battery-hub` 采用 **MIT License**。
- 本仓库所有移植自 `battery-hub` 的驱动与原生封装文件头部均保留 MIT 声明注释，且 `plugins/peripheral-battery/README.md` 已明确致谢来源。
