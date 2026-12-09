# pecofence-battery-widget

基于开源项目 [battery-hub/battery-hub](https://github.com/battery-hub/battery-hub)（MIT 协议）打造的 **PecoFence (0.5.5+)** 桌面外设实时电量监控方案。

包含三大组件：
1. **无界面本地采集守护服务 (`daemon/`)**：基于 C# / .NET 6，无系统托盘占位，仅监听 `http://127.0.0.1:19215`，支持 Windows 蓝牙 Classic、BLE GATT (`0x180F`/`0x2A19`)、XInput 与主流 2.4G 无线 HID 外设协议（Razer、Flydigi、Logitech HID++、DualSense/DS4/Switch/8BitDo 等）及未知设备 30 秒扫描校准向导。
2. **PecoFence `api: 2` Web 商店规范插件 (`plugins/peripheral-battery/`)**：1:1 复刻 Battery Hub 仪表盘（彩色电量环、迷你 Sparkline、24h/7d 历史曲线、耗电速率与预计续航、休眠判定），严格满足 `DayuanJiang/PecoFence-plugins` 官方审核与 CSP 规范，附加模块采用 `SafeFeatureRegistry` 故障隔离架构。
3. **主桌面流式脚本围栏 (`scripts/pecofence-battery-widget.py`)**：符合 PecoFence `streamable` 规范，可直接通过「用自己的脚本」功能挂载到正式桌面实时监控。

---

## 目录结构

```text
.
├── daemon/                         # C# (.NET 6) 本地采集守护进程与单元测试
│   ├── PecoBatteryDaemon.sln
│   ├── src/PecoBatteryDaemon/      # 原生 HID/CfgMgr32/XInput/BLE 采集与 HTTP 服务
│   └── tests/PecoBatteryDaemon.Tests/
├── plugins/
│   └── peripheral-battery/         # PecoFence api: 2 Web 插件（可直接用于插件商店 PR）
├── scripts/                        # 构建、启停、开机自启、校验与主桌面流式脚本
│   ├── build-daemon.ps1
│   ├── start-daemon.ps1
│   ├── stop-daemon.ps1
│   ├── install-autostart.ps1
│   ├── uninstall-autostart.ps1
│   ├── deploy-local-pecofence.ps1
│   ├── run-store-checks.ps1
│   └── pecofence-battery-widget.py
├── docs/                           # 详细架构、协议 API 与审核合规文档
└── PROJECT_MEMORY.md               # 项目上下文记忆与技术决策索引
```

---

## 快速开始

### 1. 构建并启动本地采集守护进程

在 PowerShell 中执行（如遇执行策略拦截，可先执行 `Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass`）：

```powershell
.\scripts\build-daemon.ps1
.\scripts\start-daemon.ps1
```

验证采集服务在线：

```powershell
curl.exe --noproxy "*" http://127.0.0.1:19215/api/devices
```

> 可选：运行 `.\scripts\install-autostart.ps1` 注册 Windows 计划任务，实现登录自动静默启动。

### 2. 在 PecoFence 正式桌面直接使用（脚本围栏）

使用 `pecofence-cli` 创建流式脚本围栏，或在 PecoFence「用自己的脚本」中选择 `scripts/pecofence-battery-widget.py`：

```powershell
pecofence-cli fence create --title "外设电量监控" --script "E:\AI\AI_Work\PeccoFenceMod\scripts\pecofence-battery-widget.py"
```

### 3. 运行官方插件商店合规校验

```powershell
.\scripts\run-store-checks.ps1
```

---

## 许可与致谢

- 本项目以 **MIT License** 开源，详见 [LICENSE](LICENSE)。
- 外设电池采集协议与仪表盘视觉灵感来源于开源项目 [battery-hub/battery-hub](https://github.com/battery-hub/battery-hub)。
