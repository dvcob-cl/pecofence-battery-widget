# Battery Monitor · 本机电池监控

A pure, ultra-lightweight battery monitor for laptops and tablets running inside PecoFence's built-in `light` layer (`QuickJS` + native `canvas` + `chart`). **No external companion program, no network access, no browser engine.**

---

## Features

- **Native Canvas Ring Gauge**: Smooth circular battery gauge with color-coded status (green / orange / red / charging blue), current percentage, power source (`BATTERY` / `AC POWER`), estimated time remaining or time to full, mini sparkline, and last full-charge timestamp.
- **24h / 7d Local History Chart**: Records battery samples locally via `pf.data` (`battery-history.json`, capped to 7 days) and calculates real drain rate (`%/h`), charging rate, high/low bounds, and ETA.
- **Hover-Only Controls**: By default (`hoverControls`), the top bar hides automatically when your pointer leaves the fence. Pair with PecoFence fence options **Background Opacity = Transparent** and **Title Bar = Show on hover** for a clean floating battery card.
- **Desktop Friendly**: On desktops or devices without a battery (`pf.sys.battery()` returns `null`), it displays a quiet status card with zero errors.
- **Low & Full Charge Alerts**: Optional Windows notifications when discharging drops to your threshold (30-minute cooldown) or when charging reaches your target percentage (once per plug-in cycle).
- **Rolled-Up Title Caption**: Shows compact status like `⚡ 88%` or `🔋 82% · 5h20m` in the fence title bar when rolled up.

## Permissions & Privacy

- **`notify`**: Displays Windows notifications when the battery reaches the low or full threshold you configure.
- **`background`**: Keeps battery polling and alerts active while the fence is rolled up or hidden.
- **No network, no external programs, no clipboard or file system access**: All battery readings come from PecoFence's built-in `pf.sys.battery()` API and history stays strictly inside the plugin's local data folder (`battery-history.json`).

---

纯内置 API 的超轻量本机/笔记本电池监控小工具，直接运行于 PecoFence `light` 层（`QuickJS` + 原生 `canvas` + `chart`）。**无需下载任何外部程序、零联网请求、零 WebView2 内存开销。**

- **彩色圆环电量与续航估算**：基于原生画布绘制圆角卡片、彩色进度圆环（绿/橙/红/充电蓝）、供电状态（电池供电 / 接通电源）、预计剩余续航或预计充满时间、近期趋势 Sparkline 及上次充满时间。
- **24h / 7 天本地历史曲线**：通过 `pf.data` 本地保存最多 7 天电量采样（`battery-history.json`），实时计算平均耗电/充电速率（`%/h`）与区间最高/最低电量。
- **悬停显示控制栏 & 透明悬浮**：默认开启 `hoverControls`，移开鼠标后隐藏顶栏仅展示电池卡片；配合栅栏选项「背景透明度：全透明」与「标题栏：悬停时显示」即可实现极简悬浮效果。
- **低电量与充满电双提醒**：支持自定义低电量阈值（30 分钟冷却，回升 +5% 重置）与充满电阈值提醒（每次插电周期提醒一次），可选提示音。
- **台式机自动适配**：无电池设备（`pf.sys.battery()` 返回 `null`）自动显示简洁提示卡片，无任何报错。
- **权限说明**：仅申请 `notify`（低电/充满桌面提醒）与 `background`（收起或隐藏栅栏时继续监测提醒），**无任何网络访问、不依赖外部程序、不读取其他文件**，所有数据仅留在本机。
