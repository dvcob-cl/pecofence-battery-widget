# Peripheral Battery (`peripheral-battery`)

Real-time PecoFence desktop widget for monitoring the battery level of all connected wireless peripherals (mice, keyboards, headsets, and game controllers), modeled after [battery-hub/battery-hub](https://github.com/battery-hub/battery-hub).

外设电量实时监控 PecoFence 桌面小工具：集中显示无线鼠标、键盘、耳机、手柄的实时电量环、24 小时/7 天历史曲线、耗电速率与预计续航时间，并支持未知设备 30 秒扫描校准与低电量桌面提醒。

---

## Features / 核心功能

- **Live Battery Rings**: Color-coded charge rings (green / amber / red / charging blue / asleep gray) and reading age.
- **24h & 7d History**: Sparklines on each card, click any device to inspect its 24h / 7d usage chart, drain rate (`%/h`), estimated remaining time, and last-charged timestamp.
- **30s Unknown Device Scan**: Guided scan wizard to calibrate unrecognized wireless HID devices.
- **Modular Add-ons (Fault-Isolated)**:
  - Low-battery desktop alerts (including background monitoring while the fence is rolled up / hidden).
  - Card customization: rename, icon override, per-device alert threshold, hide/restore, and drag-to-reorder.
  - Responsive layout density (`auto` / `compact` / `comfortable`) synced with PecoFence light/dark glass themes and `zh-CN` / `en` languages.
  - Optional host / laptop battery card (automatically hidden on desktop PCs).

---

## Local Service & Permissions / 本地服务与权限说明

Because PecoFence plugins run inside a strict WebView2 sandbox without raw USB HID / Bluetooth GATT access, this plugin communicates **only** with the companion headless local service **`PecoBatteryDaemon`** listening on **`http://127.0.0.1:19215`** (loopback only, zero external internet traffic).

- **`local.loopback` (`port 19215`, `PecoBatteryDaemon`)**: Sends read/refresh/scan requests to `PecoBatteryDaemon` on `127.0.0.1:19215` and receives JSON device battery levels, 24h/7d history points, and scan candidates. Nothing leaves your PC.
- **`notify`**: Displays PecoFence corner notification cards (with optional sound) when a peripheral drops below your low-battery threshold.
- **`background`**: Allows the lightweight `main.js` observer to continue checking `PecoBatteryDaemon` (`127.0.0.1:19215`) and firing low-battery alerts while the fence is rolled up or hidden.

---

## Quick Start / 快速使用

1. Build and start the headless local collector daemon from the repository root:
   ```powershell
   .\scripts\build-daemon.ps1
   .\scripts\start-daemon.ps1
   ```
2. Install or load `plugins/peripheral-battery` in PecoFence (Settings → 小工具), or launch a local test feed with `.\scripts\deploy-local-pecofence.ps1`.
3. Optionally register silent user-login startup for the daemon via `.\scripts\install-autostart.ps1`.

---

## License & Attribution / 开源协议与致谢

- Licensed under the **MIT License**.
- Protocol concepts, Bluetooth/BLE native readers, and rolling history design are adapted from the MIT-licensed [battery-hub/battery-hub](https://github.com/battery-hub/battery-hub) project.
