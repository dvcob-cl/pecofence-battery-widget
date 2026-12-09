# Peripheral Battery · 外设电量监控 (`v2.0.0`)

Real-time battery monitor for wireless peripherals (mice, keyboards, headsets, and game controllers) rendered natively inside PecoFence's `light` layer (`QuickJS` + `canvas` + `chart`). Zero browser engine (`WebView2`) and zero `.NET`/Python runtime overhead.

---

## Features

- **Native Card Grid (`canvas`)**: Colored circular battery rings, charging indicators, estimated battery life (`drainRatePerHour` / ETA), mini sparklines, and vendor/freshness footers (`RAZER`, `FLYDIGI`, `LOGITECH`, `BLE-GATT`, etc.).
- **Multi-Protocol Support via `PecoBatteryDaemon` (`C++17` Native)**:
  - USB 2.4G HID wireless dongles & mice/keyboards/headsets (`Razer`, `Logitech HID++ 2.0`, `Flydigi` gamepads with charging dock exclusion, `DualSense / DS4 / Switch Pro / 8BitDo`, and `Universal Chipset` probes for Telink/Compx/VIA/QMK/PMO).
  - Windows Bluetooth Classic HFP & BLE GATT (`PecoBleReader.exe` helper).
  - RawInput (`RID_HEADER`) zero-keylog activity state detection to distinguish idle dongles from active wireless keyboards/mice that do not expose battery bytes.
- **24h / 7d History Chart**: Click any device card (or select it from the fence menu) to inspect battery drain curves and charging timestamps.
- **30-Second Probe Wizard**: Click `+` to scan newly toggled or unlisted wireless devices.
- **Background Low-Battery Alerts**: Fires Windows notifications when online peripheral battery drops to or below your threshold.

---

## Local Loopback Disclosure (`127.0.0.1:19215`)

This plugin communicates exclusively over local loopback (`http://127.0.0.1:19215`) with the companion native Windows daemon **`PecoBatteryDaemon`** (`PecoBatteryDaemonNative.exe`). No external servers or cloud telemetry are contacted.

- `GET http://127.0.0.1:19215/api/devices` — Fetches current peripheral battery percentages, charging state, connection activity state (`connected` / `asleep` / `active` / `dongle_idle`), ETA, and sparkline arrays.
- `GET http://127.0.0.1:19215/api/devices/:id/history?range=24h|7d` — Fetches historical battery samples for the selected device.
- `POST http://127.0.0.1:19215/api/devices/refresh` — Triggers an immediate device rescan.
- `POST http://127.0.0.1:19215/api/scan/start`, `GET http://127.0.0.1:19215/api/scan/status` — Runs and polls the 30-second passive HID packet probe for unrecognized devices.

---

## Running `PecoBatteryDaemon`

1. Build or deploy `PecoBatteryDaemonNative.exe` via `scripts/start-daemon.ps1`.
2. Verify it is listening on `http://127.0.0.1:19215/api/health`.
3. Enable **Peripheral Battery** in PecoFence (supports folded `caption` summary and right-click quick device switch).
