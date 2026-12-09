# Changelog

本项目遵循 [Semantic Versioning](https://semver.org/) 语义化版本规范。所有版本均在 Git 中保留完整提交与 Tag（`vX.Y.Z`），支持一键回滚。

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
