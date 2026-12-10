# pecofence-battery-widget

基于开源项目 [battery-hub/battery-hub](https://github.com/battery-hub/battery-hub)（MIT 协议）打造的 **PecoFence (0.5.5+)** 桌面外设实时电量监控方案（`v2.0.1` 原生超轻量架构）。

核心特点：
1. **纯原生 Win32 C++17 本地采集守护服务 (`daemon-native/`)**：无黑框运行、首次启动自动部署至 `%LOCALAPPDATA%\PecoBatteryDaemon\` 并注册 `HKCU\...\Run` 登录自启，仅监听 `http://127.0.0.1:19215`，支持蓝牙 Classic、BLE GATT (`0x180F`/`0x2A19`)、XInput、Windows HID Battery、RawInput 零隐私键鼠活跃鉴别与 Razer / Flydigi / Logitech HID++ / DualSense / Switch / 通用芯片协议族。常驻物理内存仅 **0.41~2.40 MB**（Private **2.63~2.91 MB**），相比旧架构降低 **90%+**。
2. **PecoFence `api: 2` Light 层原生画布插件 (`plugins/peripheral-battery/`)**：直接运行在 PecoFence 内置 QuickJS 沙箱（仅 `~0.24 MB`），默认仅在鼠标悬停时展示控制栏/玻璃背景、移开仅显示已连接外设卡片（休眠外设自动隐藏直至唤醒连入）；支持彩色圆环电量条、迷你 Sparkline、**24h/7d 历史曲线**、**30 秒扫描向导**、低电量提醒与笔记本本机电池降级显示。已提交至官方插件商店（`DayuanJiang/PecoFence-plugins` PR #53）。
3. **历史 Web 插件与 Python 脚本归档兼容**：`v1.2.0` 的 Web 插件完整保存在 `archive/web-plugin-v1.2.0/`，`daemon/`（.NET 6）与 `scripts/pecofence-battery-widget.py` 也保留用于兼容性对照或随时通过 `git checkout v1.2.0` 回滚。

---

## 目录结构

```text
.
├── daemon-native/                  # C++17 原生 Win32 本地采集守护进程与 32 项单元测试
│   ├── src/                        # types / hid_native / drivers / providers / coordinator / http_server / main
│   └── tests/                      # 原生 C++ 单元测试套件
├── plugins/
│   └── peripheral-battery/         # PecoFence api: 2 Light 层原生画布插件（可直接用于插件商店 PR）
├── archive/
│   └── web-plugin-v1.2.0/          # v1.2.0 WebView2 插件归档备份
├── daemon/                         # 历史 .NET 6 本地守护进程（已由 daemon-native/ 替代）
├── scripts/                        # 原生构建、启停、开机自启、本地部署与商店合规校验脚本
├── docs/                           # 详细架构、协议 API 与审核合规文档
├── CHANGELOG.md                    # 语义化版本变更与实测内存记录
└── PROJECT_MEMORY.md               # 项目上下文记忆与技术决策索引
```

---

## 快速开始

### 1. 编译并启动原生 C++ 守护进程

需要已安装 Visual Studio 2022 BuildTools (C++ x64) 与 Windows SDK。在 PowerShell 中执行：

```powershell
.\scripts\build-daemon.ps1
.\scripts\start-daemon.ps1
```

运行原生单元测试并验证本地接口：

```powershell
& "$env:LOCALAPPDATA\PecoBatteryDaemon\PecoBatteryDaemonNativeTests.exe"
curl.exe --noproxy "*" http://127.0.0.1:19215/api/devices
```

> 可选：运行 `.\scripts\install-autostart.ps1` 注册静默登录启动项。

### 2. 部署到 PecoFence 本地插件目录并启用

```powershell
.\scripts\deploy-local-pecofence.ps1 -Mode local-install
```

部署后重启一次 PecoFence，并在插件列表或通过 `pecofence-cli` 将目标围栏绑定为 `plugin:peripheral-battery`：

```powershell
pecofence-cli fence set <FENCE_ID> scriptPath "plugin:peripheral-battery" --string
```

### 3. 运行官方插件商店合规校验

```powershell
.\scripts\run-store-checks.ps1
```

---

## 许可与致谢

- 本项目以 **MIT License** 开源，详见 [LICENSE](LICENSE)。
- 外设电池采集协议与仪表盘视觉灵感来源于开源项目 [battery-hub/battery-hub](https://github.com/battery-hub/battery-hub)。
