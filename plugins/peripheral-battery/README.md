# Peripheral Battery · 外设电量监控

Real-time battery dashboard for wireless peripherals (mice, keyboards, headsets, and game controllers) rendered natively inside PecoFence's `light` layer (`canvas` + `chart` + `cells`).

> **Companion Daemon Required**: Install and run `PecoBatteryDaemonNative.exe` on your PC so this plugin can read USB 2.4G HID, Bluetooth Classic, BLE GATT, and XInput battery telemetry locally.
> Download & source code: https://github.com/dvcob-cl/pecofence-battery-widget/releases

---

## What It Does

- **Native Card Grid (`canvas`)**: Colored circular battery rings, charging status, estimated remaining runtime, mini sparklines, and vendor/freshness footers.
- **24h / 7d History Chart**: Click any device card pill (or select it from the fence menu) to view battery discharge curves and last full-charge timestamps.
- **30-Second Probe Wizard**: Click `+` to scan newly toggled or unrecognized wireless HID devices.
- **Low-Battery Alerts**: Sends desktop notifications when an online peripheral drops to or below your threshold.

## Permissions & Privacy Disclosure

- **`local.loopback` (`127.0.0.1:19215`, app `PecoBatteryDaemon`)**:
  - `GET http://127.0.0.1:19215/api/devices` — Reads current peripheral battery percentages, charging state, connection state, ETA, and sparkline points.
  - `GET http://127.0.0.1:19215/api/devices/:id/history?range=24h|7d` — Reads historical battery samples for the selected device.
  - `POST http://127.0.0.1:19215/api/devices/refresh` — Triggers an immediate device rescan when you click refresh.
  - `POST http://127.0.0.1:19215/api/scan/start` & `GET http://127.0.0.1:19215/api/scan/status` — Starts and polls the 30-second passive HID packet probe for unlisted devices.
  - All data stays strictly on this computer; no external servers or telemetry endpoints are contacted.
- **`notify`**: Displays Windows notifications (with optional sound) when a wireless peripheral reaches low battery.
- **`background`**: Keeps low-battery monitoring active when the desktop fence is rolled up or hidden.

---

在桌面栅栏中以 PecoFence 原生 `light` 画布实时显示无线外设电量（鼠标、键盘、耳机、手柄），支持彩色圆环电量、Sparkline 趋势线、24h/7 天历史曲线、30 秒未知设备探测与低电量提醒。

- **配套本地采集程序**：本插件需配合电脑本地运行的 `PecoBatteryDaemonNative.exe`（仅监听本机回环 `127.0.0.1:19215`），可在开源仓库下载或源码编译：https://github.com/dvcob-cl/pecofence-battery-widget/releases
- **权限说明**：
  - `local.loopback`（端口 `19215`，`PecoBatteryDaemon`）：仅与本机 `http://127.0.0.1:19215` 通信，读取外设电量快照（`/api/devices`）、24h/7d 历史曲线（`/api/devices/:id/history`）、触发刷新（`/api/devices/refresh`）及 30 秒设备探测（`/api/scan/start`、`/api/scan/status`），任何数据不离开本机，也不连接任何公网服务器。
  - `notify`：当外设电量低于设定阈值时弹出低电量桌面提醒。
  - `background`：栅栏收起或隐藏时仍保留后台低电量检测。
- **使用方式**：启动 `PecoBatteryDaemonNative.exe` 后点击栅栏或等待自动刷新即可显示；若守护进程离线，点击提示行即可重试连接。
