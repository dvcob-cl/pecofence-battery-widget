# PeccoFenceMod 项目记忆总索引（Project Memory）

> 本文档面向外部 AI Agent、大模型代码审查员及后续维护者，提供项目的完整目标、决策脉络、架构边界、协议细节与一键验证入口。

---

## 1. 项目目标

基于 GitHub MIT 开源项目 [battery-hub/battery-hub](https://github.com/battery-hub/battery-hub)，在 Windows 桌面整理工具 **PecoFence（0.5.5+）** 中实现一款「实时监控全部已连入无线外设电量」的桌面小工具（插件 ID：`peripheral-battery`）。

核心能力要求：
1. **Battery Hub 卡片网格仪表盘（Light 原生画布）**：每台设备卡片展示彩色电量环（绿/橙/红/充电蓝/活跃紫/休眠灰）、充电状态、休眠/活跃/空闲区分、迷你耗电曲线（Sparkline）与厂商/读数新鲜度；点击卡片快捷键或菜单展开 **24 小时 / 7 天历史耗电曲线**（原生 `chart`）、耗电速率（`%/h`）、预计剩余续航与上次充满时间。
2. **全协议采集 + 自助扩展**：覆盖 Windows 蓝牙 Classic、BLE GATT（`0x180F`/`0x2A19`）、XInput、Windows HID Battery (`IOCTL_BATTERY_QUERY_STATUS`) 以及 Razer / Flydigi / Logitech HID++ 2.0 / PlayStation / Nintendo / 8BitDo / SteelSeries / HyperX / Corsair / ASUS ROG / ATK-VXE / MCHOSE / HECATE 与通用芯片族协议，并内置 **未知设备 30 秒扫描校准向导**。
3. **无托盘极简原生后台（C++17）**：`v2.0.0` 底层守护进程已从 `.NET 6` 重构为纯原生 Win32 **C++17** 进程（`PecoBatteryDaemonNative.exe`），零 `.NET`/Python 运行时依赖、常驻物理内存低至 **`0.42~2.27 MB`**（Private **`2.94 MB`**），通过 `http://127.0.0.1:19215` 提供本地 HTTP JSON API。
4. **PecoFence 官方商店合规（`api: 2` Light 层）**：插件严格符合 `DayuanJiang/PecoFence-plugins` 的 **`api: 2` `light` 层规范**（零 WebView2 进程、QuickJS 占用仅 `~0.23 MB`、零公网访问、仅 `local.loopback` + `notify` + `background` 权限）。
5. **内部模块化隔离与可切分**：低电量通知（`FeatureRegistry` Hook）、隐藏/恢复、响应列宽与本机电池展示均在 `main.js` 内做隔离保护；`v1.2.0` Web 插件归档于 `archive/web-plugin-v1.2.0/`。

---

## 2. 关键架构决策记录（ADR）

| 决策项 | 选定方案 | 放弃方案与取舍原因 |
|---|---|---|
| **插件渲染层 (`v2.0.0`)** | PecoFence **Light 层（QuickJS `api: 2` + `canvas` + `chart` + `cells`）** | 抛弃高内存 WebView2 与纯文本列表脚本；利用 PecoFence 原生矢量 `canvas` 多段圆弧与 `rect`/`line`/`text` 还原卡片网格和彩色电量环，QuickJS 内存仅 `236 KB`，降低 >90% 整体开销。 |
| **底层采集架构 (`v2.0.0`)** | 独立 **Win32 C++17 纯原生无界面服务 (`PecoBatteryDaemonNative.exe`)** + WinSock2 `127.0.0.1:19215` | 替代原 `45.5 MB` 的 `.NET 6` 运行时；零外部框架依赖，集成 `SetProcessWorkingSetSize(-1, -1)` 工作集修剪，与桌面端合并实测减少 `96%+` 工作集 / `91%+` 私有内存。 |
| **BLE GATT 实现** | `C++` 守护进程调度 `%LOCALAPPDATA%\PecoBatteryDaemon\PecoBleReader.exe` | 按需短时拉起只读采集 BLE GATT (`0x180F`/`0x2A19`)，不引入庞大常驻运行时。 |
| **Light 层插件容错** | `FeatureRegistry` + 严格字段类型过滤 | 确保可选项不传 `null`/`undefined`、`cells.fill` 仅传布尔值、总 `canvas.draw` 步数远小于 1000 限制。 |
| **未知/未收录无线外设与四态状态机** | `online \| charging \| asleep \| unsupported \| offline` 四态模型 + `connectionState`（`connected \| active \| dongle_idle \| asleep \| disconnected`）+ `UniversalChipsetDriver` + `HidActivityMonitor` | 避免把「从未上报过电量/协议未开放」的无线外设误判为 `asleep` 或静默丢弃；通过零隐私风险 RawInput `RID_HEADER` 鉴别真正在用的设备与空闲接收器/纯底座；对已读出过的鼠键增加 120 秒小憩宽限期。 |

---

## 3. 工作区目录导航

```text
e:\AI\AI_Work\PeccoFenceMod\
├── PROJECT_MEMORY.md                       # 本文件：项目总索引
├── CHANGELOG.md                            # 语义化版本变更与实测内存对比记录
├── docs\
│   ├── 01-goals-and-requirements.md        # 需求规格、用户访谈决策树与模块切分契约
│   ├── 02-architecture-and-execution.md    # 系统架构、故障隔离机制与工程避坑记录
│   ├── 03-protocol-and-http-api.md         # 本地 HTTP API 契约、HID/BT/BLE 协议与本机实测表
│   └── 04-review-and-compliance-guide.md   # 外部 Agent 审查清单与 PecoFence 合规核验表
├── daemon-native\                          # v2.0.0 纯原生 Win32 C++17 采集服务与 32 项单元测试
│   ├── src\                                # types / hid_native / drivers / providers / coordinator / http_server / main
│   └── tests\tests.cpp                     # 原生 C++ 单元测试
├── daemon\                                 # v1.x 历史 .NET 6 本地采集守护服务源码（保留归档）
├── archive\web-plugin-v1.2.0\              # v1.2.0 WebView2 插件完整归档
├── plugins\peripheral-battery\             # PecoFence api: 2 Light 层原生画布插件目录
│   ├── plugin.json                         # api: 2, layer: light, minPecoFence: 0.5.5, local.loopback:19215
│   ├── main.js                             # QuickJS 原生 Canvas 卡片网格 + 24h/7d 曲线 + 30s 探测向导
│   ├── README.md                           # 中英双语商店说明与 19215 回环披露
│   ├── screenshot.png / screenshot.zh.png  # 640x400 官方规范截图
└── scripts\                                # 原生构建、后台启停、开机自启、本地部署与合规校验脚本
```

---

## 4. 常用命令速查（供构建、运行与审查）

```powershell
# 1. 编译部署原生 C++17 守护服务 (MSVC 2022)
.\scripts\build-daemon.ps1

# 2. 运行原生守护服务单元测试 (32 项)
& "$env:LOCALAPPDATA\PecoBatteryDaemon\PecoBatteryDaemonNativeTests.exe"

# 3. 单次采集本机全部连接的外设（输出 JSON，不驻留）
& "$env:LOCALAPPDATA\PecoBatteryDaemon\PecoBatteryDaemonNative.exe" --once

# 4. 启动 / 停止无窗口本地后台采集服务 (127.0.0.1:19215)
.\scripts\start-daemon.ps1
.\scripts\stop-daemon.ps1

# 5. 运行 PecoFence 官方商店静态与 Light 层合规自检
.\scripts\run-store-checks.ps1

# 6. 本地部署到 PecoFence 或启动官方测试源 (127.0.0.1:8731)
.\scripts\deploy-local-pecofence.ps1 -Mode local-install
.\scripts\deploy-local-pecofence.ps1 -Mode test-feed
```

---

## 5. 给外部审查 Agent / 模型的阅读顺序

1. 先读 [docs/01-goals-and-requirements.md](docs/01-goals-and-requirements.md) 了解完整需求边界与用户约束；
2. 再读 [docs/02-architecture-and-execution.md](docs/02-architecture-and-execution.md) 核查前后端隔离架构与关键实现陷阱；
3. 核对 [docs/03-protocol-and-http-api.md](docs/03-protocol-and-http-api.md) 审阅 HTTP API 与 HID/蓝牙协议字节解析；
4. 最后按 [docs/04-review-and-compliance-guide.md](docs/04-review-and-compliance-guide.md) 逐项审计安全、CSP 合规、模块可切分性与测试结果。
