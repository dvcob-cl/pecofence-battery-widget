# Changelog

本项目遵循 [Semantic Versioning](https://semver.org/) 语义化版本规范。所有版本均在 Git 中保留完整提交与 Tag（`vX.Y.Z`），支持一键回滚。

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
