# PeccoFenceMod 项目记忆总索引（Project Memory）

> 本文档面向外部 AI Agent、大模型代码审查员及后续维护者，提供项目的完整目标、决策脉络、架构边界、协议细节与一键验证入口。

---

## 1. 项目目标

基于 GitHub MIT 开源项目 [battery-hub/battery-hub](https://github.com/battery-hub/battery-hub)，在 Windows 桌面整理工具 **PecoFence（0.5.5+）** 中实现一款「实时监控全部已连入无线外设电量」的桌面小工具（插件 ID：`peripheral-battery`）。

核心能力要求：
1. **Battery Hub 完整仪表盘风格**：每台设备卡片展示彩色电量环（绿/黄/红/充电蓝/休眠灰）、充电状态、休眠/离线区分、迷你耗电曲线（Sparkline）与读数时间；点击卡片展开 **24 小时 / 7 天历史耗电曲线**、耗电速率（`%/h`）、预计剩余续航与上次充满时间。
2. **全协议采集 + 自助扩展**：覆盖 Windows 蓝牙 Classic、BLE GATT（`0x180F`/`0x2A19`）、XInput、以及 Razer / Flydigi / Logitech HID++ 2.0 / PlayStation / Nintendo / 8BitDo / SteelSeries / HyperX / Corsair / ASUS ROG / ATK-VXE / MCHOSE / HECATE 等 2.4G 私有协议，并内置 **未知设备 30 秒扫描校准向导**。
3. **无托盘极简后台**：底层采集守护进程为纯无界面 `.NET 6` 本地进程（不占系统托盘），通过 `http://127.0.0.1:19215` 提供本地 HTTP JSON API。
4. **PecoFence 官方商店合规**：插件严格符合 `DayuanJiang/PecoFence-plugins` 的 **`api: 2` Web 层规范**（零内联 `<script>`/`<style>`/`style=`/`on*=`、零公网访问、仅 `local.loopback` + `notify` + `background` 权限）。
5. **附加模块独立可切分**：低电量通知、折叠态后台告警、卡片个性化（重命名/换图标/隐藏恢复/拖拽排序）、响应式布局、本机电池卡片均独立封装并受熔断隔离保护；任意附加模块删除或异常时，**核心主体仍保持完整正常运转**。

---

## 2. 关键架构决策记录（ADR）

| 决策项 | 选定方案 | 放弃方案与取舍原因 |
|---|---|---|
| **插件渲染层** | PecoFence **Web 层（WebView2, `api: 2`）** | Light 层（QuickJS）无法实现卡片网格、环形/折线 Canvas 交互与拖拽排序；优先用 Web 层还原 Battery Hub 体验，后续可按需求迭代。 |
| **底层采集架构** | 独立 **C# (.NET 6) 纯无界面本地服务** + `127.0.0.1:19215` HTTP API | PecoFence 插件沙箱禁止直接调用 Win32 HID/BLE；相较 `pf.run` 方案，常驻服务可后台连续记录 7 天历史曲线、无须用户开启「允许插件使用 Windows 底层功能」高危开关、且零托盘图标占用。 |
| **BLE GATT 实现** | Windows 内置 `csc.exe` + `WinMetadata/*.winmd` 动态编译轻量只读读取器 `PecoBleReader.exe` | 与 `battery-hub` 同款零 NuGet 依赖策略，避免离线或无 Windows SDK 包环境编译失败。 |
| **插件侧故障隔离** | `SafeFeatureRegistry`（`core/module-registry.js`） | 核心 `core/*.js` 不硬编码引用 `features/*.js`，所有扩展点通过 Hook 调度并包裹 `try/catch`（单模块连续报错 3 次自动熔断），满足附加能力独立切分需求。 |
| **严格 CSP 合规** | 纯 `<canvas>` 2D 绘制 + 语义化 CSS Class | PecoFence `api: 2` 禁止一切内联 `style="..."` 和 `<style>`；使用 `<canvas>` 绘制电量环与曲线彻底消除内联样式依赖。 |
| **未知/未收录无线外设与四态状态机** | `online \| charging \| asleep \| unsupported \| offline` 四态模型 + `connectionState`（`connected \| active \| dongle_idle \| asleep \| disconnected`）+ `UniversalChipsetDriver` + `HidActivityMonitor` | 避免把「从未上报过电量/协议未开放」的无线外设误判为 `asleep` 或静默丢弃；通过零隐私风险 RawInput `RID_HEADER` 鉴别真正在用的设备与空闲接收器/纯底座；对已读出过的键鼠增加 120 秒小憩宽限期。 |

---

## 3. 工作区目录导航

```text
e:\AI\AI_Work\PeccoFenceMod\
├── PROJECT_MEMORY.md                       # 本文件：项目总索引
├── docs\
│   ├── 01-goals-and-requirements.md        # 需求规格、用户访谈决策树与模块切分契约
│   ├── 02-architecture-and-execution.md    # 系统架构、故障隔离机制与工程避坑记录
│   ├── 03-protocol-and-http-api.md         # 本地 HTTP API 契约、HID/BT/BLE 协议与本机实测表
│   └── 04-review-and-compliance-guide.md   # 外部 Agent 审查清单与 PecoFence 合规核验表
├── daemon\                                 # .NET 6 本地采集守护服务源码与测试
│   ├── PecoBatteryDaemon.sln
│   ├── src\PecoBatteryDaemon\              # Native / Providers / Drivers / Services / Models
│   └── tests\PecoBatteryDaemon.Tests\      # 44 项核心逻辑单元测试
├── plugins\peripheral-battery\             # PecoFence 官方标准 Web 插件目录
│   ├── plugin.json                         # api: 2, layer: web, local.loopback:19215
│   ├── index.html                          # 零内联脚本/样式主页
│   ├── main.js                             # 可选 QuickJS 折叠态低电后台观察器
│   ├── core\                               # 零依赖核心主体 (api-client/store/charts/scan-wizard/dashboard)
│   ├── features\                           # 4 个可独立切分附加模块
│   ├── styles\                             # base.css + features.css
│   ├── README.md                           # 中英双语商店说明
│   ├── screenshot.png / screenshot.zh.png  # 640x400 官方规范截图
└── scripts\                                # 编译、后台启停、开机自启、本地部署与合规校验脚本
```

---

## 4. 常用命令速查（供构建、运行与审查）

```powershell
# 1. 编译发布守护服务
.\scripts\build-daemon.ps1

# 2. 运行守护服务单元测试
dotnet test .\daemon\PecoBatteryDaemon.sln -c Release --no-build
dotnet exec .\daemon\tests\PecoBatteryDaemon.Tests\bin\Release\net6.0-windows\PecoBatteryDaemon.Tests.dll

# 3. 单次采集本机全部连接的外设（输出 JSON，不驻留）
dotnet exec .\daemon\publish\PecoBatteryDaemon.dll --once

# 4. 启动 / 停止无窗口本地后台采集服务 (127.0.0.1:19215)
.\scripts\start-daemon.ps1
.\scripts\stop-daemon.ps1

# 5. 运行 PecoFence 官方商店静态/CSP 合规自检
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
