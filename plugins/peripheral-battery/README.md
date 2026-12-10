# Peripheral Battery · 外设电量监控

Real-time battery dashboard for wireless peripherals (mice, keyboards, headsets, and game controllers) rendered natively inside PecoFence's `light` layer (`canvas` + `chart` + `cells`).

> **Companion Daemon**: Download and run `PecoBatteryDaemonNative.exe` once from [GitHub Releases](https://github.com/dvcob-cl/pecofence-battery-widget/releases/latest). It installs itself into `%LOCALAPPDATA%\PecoBatteryDaemon\`, registers silent login autostart (`HKCU\...\Run`), and stays headless on `127.0.0.1:19215`.

---

## Features (`v2.0.1`)

- **Native Card Grid (`canvas`)**: Colored circular battery rings, charging status, estimated remaining runtime, mini sparklines, and vendor/freshness footers.
- **Hover-Only Controls & Borderless Look**: By default (`hoverControls`), the top status bar and bottom switcher pills appear only when hovering over the fence. Pair with PecoFence fence options **Background Opacity = Transparent** and **Title Bar = Show on hover** to display floating peripheral cards with a clean desktop background.
- **Hide Asleep Peripherals**: By default (`hideAsleep`), sleeping or idle devices stay hidden until they reconnect or wake up (toggle preview anytime via the fence menu).
- **24h / 7d History Chart & 30s Probe Wizard**: Click any device pill (or use the fence menu) to inspect battery drain curves, or click `+` to scan unrecognized wireless HID devices.
- **Low-Battery Alerts & Graceful Fallback**: Sends Windows notifications when an online peripheral drops below your threshold, and falls back to `pf.sys.battery()` on laptops if the daemon is not running yet.

## Permissions & Privacy Disclosure

- **`local.loopback` (`127.0.0.1:19215`, app `PecoBatteryDaemon`)**:
  - `GET http://127.0.0.1:19215/api/devices` — Reads peripheral battery levels, charging state, connection state, ETA, and sparklines.
  - `GET http://127.0.0.1:19215/api/devices/:id/history?range=24h|7d` — Reads 24h/7d history samples for a selected device.
  - `POST http://127.0.0.1:19215/api/devices/refresh` — Triggers an immediate device rescan on click.
  - `POST http://127.0.0.1:19215/api/scan/start` & `GET http://127.0.0.1:19215/api/scan/status` — Starts and polls the 30-second passive HID packet probe.
  - All telemetry stays strictly on this computer; no data leaves localhost.
- **`links` (`github.com`)**: Only opens `https://github.com/dvcob-cl/pecofence-battery-widget/releases/latest` in your browser when you explicitly click the "Download Collector" button on the offline card.
- **`notify`**: Displays Windows low-battery notifications (with optional sound).
- **`background`**: Keeps low-battery checks active when the fence is rolled up or hidden.

---

在桌面栅栏中以 PecoFence 原生 `light` 画布实时监控无线外设电量（鼠标、键盘、耳机、手柄），支持彩色圆环电量、Sparkline 趋势线、24h/7 天历史曲线、30 秒探测向导与低电量提醒。

- **悬停显示控制栏 & 无背景悬浮卡片**：默认仅在鼠标悬停时显示顶栏与快捷切换栏，移开鼠标仅保留外设卡片；配合 PecoFence 栅栏选项中的「背景透明度：全透明」与「标题栏：悬停时显示」，可实现移开鼠标后全透明隐藏背景、仅悬浮显示外设卡片的效果。
- **自动隐藏休眠外设**：默认自动隐藏处于休眠或仅接收器待机的外设卡片，待机设备重新连入唤醒后会自动恢复显示（也可在右键菜单临时切换显示休眠设备）。
- **零门槛自启**：在离线提示卡片点击「下载采集服务」或从 https://github.com/dvcob-cl/pecofence-battery-widget/releases/latest 获取 `PecoBatteryDaemonNative.exe` 并运行一次，程序会自动驻留 `127.0.0.1:19215` 并配置当前用户登录自启；笔记本电脑在未启动采集服务时也会降级展示本机电池。
- **权限说明**：
  - `local.loopback`（端口 `19215`，`PecoBatteryDaemon`）：仅访问本机 `http://127.0.0.1:19215` 的 `/api/devices`、`/api/devices/:id/history`、`/api/devices/refresh`、`/api/scan/start` 与 `/api/scan/status`，不连接任何外部数据服务器。
  - `links`（`github.com`）：仅在您主动点击离线卡片的「下载采集服务」按钮时打开上述 GitHub Releases 下载页面。
  - `notify`：低电量桌面提醒；`background`：折叠或隐藏状态下保持后台低电检测。
