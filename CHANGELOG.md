# Changelog

本项目遵循 [Semantic Versioning](https://semver.org/) 语义化版本规范。所有版本均在 Git 中保留完整提交与 Tag（`vX.Y.Z`），支持一键回滚。

---

## [v3.0.0] - 2027-01-02

### 官方商店审核反馈重构：纯内置 API 本机电池监控 (`plugins/battery-monitor/` `1.0.0`)
响应 `DayuanJiang/PecoFence-plugins` PR #53 审核反馈（商店不收录需在商店外下载外部程序的插件，但明确欢迎纯内置 `pf.sys.battery()` 的本机/笔记本电池版）：

- **移除全部外部程序与网络权限**：`plugins/` 替换为全新的 `plugins/battery-monitor/`（`id: "battery-monitor"`, `version: "1.0.0"`, `api: 1`, `layer: "light"`, `minPecoFence: "0.5.0"`），仅声明 `notify` 与 `background` 两项权限，**零网络、零 `loopback`、零 `links`、零外部程序**。
- **核心功能**：
  - 原生 `canvas` 绘制圆角卡片、28 段平滑彩色电量环（充电蓝/绿/橙/红）、供电状态、预计剩余续航或预计充满时间、近期 Sparkline 与上次充满时间；
  - `pf.data` 本地持久化 7 天历史采样（`battery-history.json`），支持原生 `chart` 24h / 7d 曲线、平均充/放电速率与最高/最低统计；
  - 保留 `hoverControls`（默认仅悬停显示顶栏与按钮）、多语言（`en` / `zh-CN` / `zh-TW` / `ja` / `ko`）、低电量 & 充满电双提醒、折叠 `caption` 与台式机无电池静默降级；
  - 重新生成严格 `640×400` PNG 双语商店截图（`screenshot.png` `49,757 B`、`screenshot.zh.png` `52,890 B`）。
- **校验与宿主实测**：
  - 最新官方 `tools/check.py plugins/battery-monitor --pr-author dvcob-cl`：`RESULT: PASS`；
  - 隔离 PecoFence `0.5.5` QuickJS 宿主实测：`2 ms` 启动，内存仅占用 `221,247 bytes`（`~0.21 MB`），零 JS/字段警告；
  - 无头 Edge 沙箱逻辑全分支仿真通过（`restRows: 1`, `hoverRows: 2`, `drawSteps: 37`, `hasChart: true`, `alerts: 2`, `desktopSafe: true`）。

### 回滚方式 (Rollback)
如需回退至带外部外设采集守护进程的 `v2.0.1` 版本：
```powershell
git checkout v2.0.1
```

---

## [v2.0.1] - 2026-12-10

### 优化内容 (Added & Changed)
1. **悬停显示背景与控制栏，移开仅保留外设卡片**
   - Light 插件新增 `hoverControls`（默认开启），结合 PecoFence 围栏 `enter` / `leave` 事件与 1 秒防抖：鼠标移开时自动隐藏顶栏与底部设备切换胶囊，仅展示纯外设卡片 `canvas`；配合 PecoFence 栅栏 `opacity: transparent` + `transparentOnHover: false` + `titleOnHover: hover`，移开后整窗透明无背景，悬停时浮现玻璃背景、标题栏与操作按钮。
2. **默认隐藏休眠或待机外设卡片，连入后自动显示**
   - Light 插件新增 `hideAsleep`（默认开启），[scripts/pecofence-battery-widget.py](scripts/pecofence-battery-widget.py) 亦同步默认 `show_asleep = False`；所有处于 `asleep` / `dongle_idle` / `offline` 的外设默认自动隐藏，一旦开机或唤醒连入即自动浮现卡片；右键菜单或空态提示支持随时临时展开预览。
3. **解决新用户开机「守护进程未连接」问题**
   - **原生守护进程无黑框 + 首次运行自动注册自启**：`PecoBatteryDaemonNative.exe` 改用 `/SUBSYSTEM:WINDOWS` 链接（命令行带 `--once` / `--list-hid` 时仍可管道或附着输出），首次直接运行会自动复制到 `%LOCALAPPDATA%\PecoBatteryDaemon\PecoBatteryDaemonNative.exe` 并注册 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\PecoBatteryDaemon` 登录自启（支持 `--no-autostart` / `--uninstall-autostart`）。
   - **插件侧自愈与无缝降级**：Light 插件开机首轮请求失败会在 6 秒后自动静默重试，未运行守护进程时提供一键打开 `GitHub Releases` 下载按钮与重试按钮，并在笔记本电脑上通过 `pf.sys.battery()` 降级显示本机电池；流式脚本围栏 [scripts/pecofence-battery-widget.py](scripts/pecofence-battery-widget.py) 离线时也会自动无窗口拉起 `PecoBatteryDaemonNative.exe`。
   - **实测运行指标**：`PecoBatteryDaemonNative.exe`（`version: 2.0.1`）静默期 WorkingSet **`0.41 MB`**（热态 `2.40 MB`）、Private **`2.63~2.91 MB`**，32 项单元测试与 `tools/check.py` 全部通过。

### 回滚方式 (Rollback)
如需回退至 `v2.0.0`：
```powershell
.\scripts\stop-daemon.ps1
git checkout v2.0.0
.\scripts\build-daemon.ps1
.\scripts\start-daemon.ps1
```

---

## [v2.0.0] - 2026-12-09

### 核心架构重构：Light 原生画布 UI + 纯原生 C++17 守护进程（内存降低 > 90%）
针对桌面 UI 需对齐 Web 卡片网格预览图、同时将常驻内存开销压缩 **90% 以上**的目标，本版本完成全栈架构升级：

1. **内存占用实测对比（降幅超过 90%）**
   | 维度 | 优化前 (`v1.2.0`: `.NET 6` + `Python`) | 优化后 (`v2.0.0`: `C++17 Native` + `Light QuickJS`) | 降幅 |
   |---|---|---|---|
   | **常驻物理内存 (WorkingSet)** | `64.91 MB`（`45.52` + `19.39`） | **`0.42 ~ 2.27 MB`** + `0.23 MB`（QuickJS 沙箱） | **96.15% ~ 99.35%** |
   | **私有内存 (Private)** | `37.43 MB`（`25.11` + `12.32`） | **`2.94 MB`** + `0.23 MB`（QuickJS 沙箱） | **91.53% ~ 92.15%** |
   | **常驻重型运行时** | `dotnet.exe` + `python.exe` | **0 个**（纯 Win32 原生二进制） | **彻底消除** |

2. **PecoFence `layer: "light"` 原生画布界面 (`plugins/peripheral-battery/`)**
   - 彻底告别纯文字流式列表与高内存 WebView2，直接基于 PecoFence `api: 2` `light` 层 (`QuickJS` + 原生 `canvas` + `chart` + `cells`) 还原目标卡片网格预览图（`archive/web-plugin-v1.2.0/` 归档旧版 Web 插件）：
     - 自适应 1/2/3 列深色/浅色主题圆角卡片网格，支持紧凑/标准/自动密度切换；
     - 多段矢量线绘制彩色圆环电量弧线（绿/橙/红/充电蓝/活跃紫/休眠灰）与 Sparkline 迷你曲线；
     - 卡片页脚展示厂商标签与数据新鲜度，顶栏保留状态点与 `+`（30s 未知外设探测）/ `↻`（立即刷新）按钮；
     - 点击底部设备胶囊按钮或右键菜单秒开 **24h/7d 历史曲线**（原生 `chart`）、隐藏/恢复设备、卷起标题 `caption` 与低电量桌面通知。
   - **重要部署细节修正**：`scripts/deploy-local-pecofence.ps1` 改用无 BOM UTF-8 写入 `current.txt`（避免 PowerShell 5.1 默认 BOM 导致 PecoFence 拼接路径失败）。

3. **纯原生 Win32 C++17 守护进程 (`daemon-native/`)**
   - 零 `.NET` 依赖（MSVC 2022 + WinSDK C++17 编译产出 `PecoBatteryDaemonNative.exe`），完整复刻 `v1.2.0` 全部驱动与服务：
     - `RazerDriver`（90B + BlackShark `PA`/`PI` + MediaTek/Avnera）、`FlydigiDriver`（已过滤 `CD2` 充电底座）、`LogitechHidppDriver`、`ControllersDriver`、`TabledHidDriver`、`UniversalChipsetDriver`（含指数退避 `30s..300s` + PMO/VIA/Rainy75 V2）、`BluetoothClassicProvider` + XInput、`WindowsHidBatteryProvider`、`BleGattProvider`、`HidActivityMonitor`（RawInput `RID_HEADER` 零隐私活跃鉴别）与 WinSock2 本地服务（`127.0.0.1:19215`）。
   - 配备原生 C++ 单元测试套件（**32 passed, 0 failed**），每轮扫描后主动调用 `SetProcessWorkingSetSize(-1, -1)` 收缩物理工作集。

### 回滚方式 (Rollback)
如需回退至 `v1.2.0`（`.NET 6` + Web/Python 脚本架构）：
```powershell
.\scripts\stop-daemon.ps1
git checkout v1.2.0
.\scripts\build-daemon.ps1
.\scripts\start-daemon.ps1
```

---

## [v1.2.0] - 2026-12-09

### 核心痛点与 GitHub 开源界调研结论
1. **为何未接入设备（如 `Flydigi CD2` 底座）会与已接入不报电量的键盘混淆？**
   - `37D7:6001`（Flydigi CD2）本质是纯充电底座，无任何标准 HID 输入集合（鼠标/键盘/手柄），原生 `battery-hub` 并未将其纳入 `FLYDIGI_PIDS`；此前误纳入并回退 `unsupported` 导致空底座与真实键盘混在一起。
2. **GitHub 开源社区如何处理「2.4G 不开放电量」的键盘（调研 `battery-hub`、`HaloBattery`、`ferloom/Wireless-Device-Battery-Monitor`、`evoworks-control`）？**
   - 经比对社区代码与 Issue（`HaloBattery#679`、`WDBM#936`/`#1195`）并对 `EVO80 2.4G` 实机测试 PMO Hub（`AA 10 / AA 30`）与 VIA（`08 00 07`），确认包括 EVO75 / EVO80 / 部分 Cidoo / PMO 在内的 2.4G 原厂固件仅在键盘本体灯光指示电量、不向主机转发电池遥测；开源界的一致做法是：**先覆盖所有已知通用协议，再对不响应设备启用指数退避，绝不伪造电量，转而引导蓝牙 BLE 或机身指示，并区分真实使用状态**。

### 新增与改进 (Added & Changed)
- **纯底座/无输入供应商节点过滤 (`FlydigiDriver` + `HidDriverManager`)**：
  - 将 `FlydigiDriver.KnownPids` 收敛为 `{ 0x2401, 0x2501, 0x2502 }`（移除 `0x6001` 充电底座），并加强 `IsLikelyWirelessPeripheral`：无标准输入接口（键/鼠/柄）且非明确耳机音频节点的孤立供应商节点不再被误列为外设。
- **隐私安全的只读输入活跃度鉴别 (`HidActivityMonitor`)**：
  - 仅通过 Win32 `RegisterRawInputDevices (RIDEV_INPUTSINK)` + `GetRawInputData(RID_HEADER)` 读取触发输入的设备句柄映射 `hid:vid:pid`（**绝不读取任何键码、字符或坐标**），自动输出 `connectionState`（`connected` / `active` / `dongle_idle` / `asleep` / `disconnected`）与 `lastActivityAt`。
  - 当检测到您正在使用键盘时，即使 2.4G 接收器不报电量，也会明确标示为 **「已接入(活跃) · 2.4G不报电量」**（黄色），而未使用的空接收器则标为 **「仅接收器 · 未活跃」**（灰色并支持折叠）。
- **协议族再扩展与指数退避**：
  - `UniversalChipsetDriver` 新增 **PMO Hub 会话协议（`AA 10/30/11`）**、**WOBKEY Rainy75 V2（`BE BB 04 ED`）**，并引入 `30s → 60s → 120s → 240s → 300s` 指数退避，降低无效 HID 发包干扰。
  - 新增 `WindowsHidBatteryProvider`，支持通过 Windows `GUID_DEVINTERFACE_BATTERY` + `IOCTL_BATTERY_QUERY_STATUS` 读取标准 HID Battery 外设电量。
- **UI 与版本同步**：
  - 桌面脚本围栏 `pecofence-battery-widget.py` 与 Web 插件 `1.2.0` 同步区分展示「已接入(活跃)」与「仅接收器 · 未活跃」。
  - `/api/health` 升级至 `1.2.0`，单元测试扩充至 **44 项**。

### 回滚方式 (Rollback)
如需回退至 `v1.1.0`：
```powershell
git checkout v1.1.0
.\scripts\stop-daemon.ps1
.\scripts\build-daemon.ps1
.\scripts\start-daemon.ps1
```

---

## [v1.1.0] - 2026-12-09

### 两个 Bug 的共性复盘与通用化方案总览
回顾 `v1.0.1` 的黑鲨耳机在线误报休眠与本轮无线键盘未检出问题，核心根因同源：
1. **单驱动静态路由**：此前按单一驱动匹配锁定，同品牌新设备或复合通信通道无法自动走策略链回退。
2. **状态机混同「设备关机」与「协议无应答」**：从未成功上报过电量的设备若当前协议未回包，直接显示为 `asleep`（休眠或关机）误导用户；而未命中白名单的无线外设则被静默丢弃。
3. **缺少跨品牌芯片方案通用驱动**：仅覆盖部分 VID 白名单，缺少按 HID 通道特征（`UsagePage`/`Usage`/`ReportLength`）匹配的芯片方案层驱动。

### 新增与优化 (Added & Changed)
- **新增跨品牌通用芯片方案驱动 (`UniversalChipsetDriver`)**（参考 `battery-hub/battery-hub`）：
  - 按通道特征自动适配 5 大常见无线鼠键芯片协议族，无需为同方案新外设硬编码 VID/PID：
    1. Akko / Telink / Wobkey / CHERRY (`0xFF1C/0x0092`，支持键盘 1.2s 突发窗口)
    2. Compx / Beiying 20B 无线键盘族 (`0xFF02/0x0002`, `0x13` 帧)
    3. SONiX / QMK-VIA 无线键盘族 (`0xFF60/0x0061` 或 `0xFF80/0x0001`，依次只读探测 `20 01`、`AA 10 18`、`VIA 08 00 07`)
    4. YJX 无线鼠键族 (`0xFF01/0x0010`，支持 `AA`/`F0` 双格式自动回退)
    5. Sinowealth / Glorious / LAMZU 族 (`0xFFA0 + 0xFFFF` Feature Report 0)
- **多驱动候选策略链与 Razer 通用通道兜底**：
  - `HidDriverManager` 支持设备匹配多候选驱动依次探测，并缓存实际命中驱动。
  - `RazerDriver` 为未收录 PID 的雷蛇外设提供 90B Feature → `0xFF14` MediaTek → `0xFF00` BlackShark PA/PI 策略链兜底。
- **原生四态状态机与通用无线外设兜底发现（`DeviceCoordinator` + `HidDriverManager`）**：
  - 区分 `IsConfirmedOff`（硬件明确离线码）与「协议无应答」，新增 `unsupported` 状态（**已接入 · 未开放电量**）与 2 分钟鼠标/键盘小憩宽限期（`NapGraceMs`）。
  - 从未读出过电量的已接入无线外设（如 `EVO80 2.4G` `36B0:3002`）不再被误报为休眠或静默隐藏，而是诚实展示连接状态、通道摘要与建议（切蓝牙读取 BLE GATT `0x180F` 或使用 30 秒扫描向导），同时精准过滤 AURA 灯控、条形音箱、I2C 控制器等噪音设备。
- **桌面脚本围栏与 Web 插件全链路适配**：
  - `scripts/pecofence-battery-widget.py` 新增黄色状态行「已接入 · 未开放电量」、详情页诊断建议与一键「开始 30 秒扫描探测」。
  - `plugins/peripheral-battery/` 升级至 `1.1.0`，支持 `unsupported` 卡片样式与双语提示（保持严格零内联样式与官方商店 CSP 合规）。
  - 加固 `scripts/start-daemon.ps1`，优先通过 `Win32_Process` 创建脱离父会话作业对象的独立无窗口后台进程。
- **接口与测试**：
  - `/api/health` 版本号升级至 `1.1.0`。
  - `PecoBatteryDaemon.Tests` 扩充至 **34 项单元测试**（覆盖四态状态机、无线外设识别/过滤、通用芯片协议帧解析）。

### 回滚方式 (Rollback)
如需回退至 `v1.0.1`：
```powershell
git checkout v1.0.1
.\scripts\stop-daemon.ps1
.\scripts\build-daemon.ps1
.\scripts\start-daemon.ps1
```

---

## [v1.0.1] - 2026-12-09

### 修复 (Fixed)
- **雷蛇黑鲨 V2 Pro 2023（`1532:0555`）在线却误报休眠/关机**：
  - 根因：`1532:0555` 的 2.4 GHz 无线接收器（`MI_03&COL02`, `UsagePage=0xFF00, Usage=0x0001`）既不响应 `0xFF14` MediaTek 帧，也不支持 OpenRazer 90 字节 Feature Report，而是使用 Report ID `0x02` 的 64 字节 **`"PA"` / `"PI"` 控制协议**。
  - 修复：在 `RazerDriver.cs` 中新增 `HeadsetProtocol.BlackSharkPa` 协议分支，按序执行 `SetRemoteMode(true)` (`0xE1=1`) 唤醒链路 → 查询电量 (`0x21`) → 查询充电状态 (`0x2a`) → `finally` 还原 `SetRemoteMode(false)`，并支持串联多 `"PI"` 子帧解析。
  - 实测：已在本机 `Razer BlackShark V2 Pro (2023)`（`hid:1532:0555`）实时读取到真实电量与充电状态（不再误报 `asleep`）。

### 测试与文档 (Tests & Docs)
- 在 `daemon/tests/PecoBatteryDaemon.Tests/Program.cs` 中新增 6 项 BlackShark PA/PI 帧构建与应答解析单元测试（共 20 项单元测试）。
- 将 `/api/health` 接口返回版本号更新至 `1.0.1`。
- 同步更新 `docs/03-protocol-and-http-api.md`、`PROJECT_MEMORY.md` 并建立 `CHANGELOG.md`。

### 回滚方式 (Rollback)
如需回退至上一个版本 `v1.0.0`：
```powershell
git checkout v1.0.0
.\scripts\stop-daemon.ps1
.\scripts\build-daemon.ps1
.\scripts\start-daemon.ps1
```

---

## [v1.0.0] - 2026-12-09

### 新增 (Added)
- 基于 `battery-hub/battery-hub` 构建无界面 `.NET 6` 本地电量采集守护进程（`http://127.0.0.1:19215`），支持蓝牙 Classic、BLE GATT、XInput 及 Razer / Flydigi / Logitech HID++ / 游戏手柄 / 主流 2.4G 外设协议，内置 30 秒未知设备扫描校准向导。
- 新增严格符合 `DayuanJiang/PecoFence-plugins` 规范的 `api: 2` Web 插件（`plugins/peripheral-battery/`），具备 `SafeFeatureRegistry` 故障隔离能力。
- 新增 PecoFence 官方正式桌面流式脚本围栏（`scripts/pecofence-battery-widget.py`）及自动化运维、商店校验脚本。
