# PeccoFenceMod 项目记忆总索引（Project Memory）

> 本文档面向外部 AI Agent、大模型代码审查员及后续维护者，提供项目的完整目标、当前进度状态、版本演进、决策脉络、目录导航与一键验证入口。

---

## 1. 当前进度状态与版本演进

- **当前版本**：`v3.0.0`（插件 `plugins/battery-monitor/` `1.0.0`，`api: 1`, `layer: "light"`, `minPecoFence: "0.5.0"`）
- **当前阶段**：已完成纯内置 API 本机电池监控重构、全新 `640×400` 中英文商店截图生成、最新版官方 `tools/check.py` 校验（`RESULT: PASS`）、隔离 PecoFence `0.5.5` QuickJS 宿主实测（启动 `2 ms`，内存 `221,247 bytes`）及无头 Edge 全分支交互仿真。
- **官方商店上架状态**：
  - 旧 PR [DayuanJiang/PecoFence-plugins#53](https://github.com/DayuanJiang/PecoFence-plugins/pull/53)（`peripheral-battery v2.0.1`）已于 `2026-12-25` 被维护者关闭：反馈代码符合商店规则，但商店不收录需要用户在商店外下载外部程序的插件，并明确欢迎仅依赖内置 `pf.sys.battery()` 的笔记本/本机电池版本。
  - **待办下一步**：待用户预览确认后，向 `DayuanJiang/PecoFence-plugins` 提交新 PR（标题：`Add battery-monitor`）。

### 版本演进里程碑

| 版本 Tag | 日期 | 核心内容 |
|---|---|---|
| `v1.0.0` | 2026-12-09 | 初始基线：`.NET 6` 守护进程 + `api: 2` WebView2 插件 + 流式脚本围栏 |
| `v1.0.1` | 2026-12-09 | 修复雷蛇黑鲨 V2 Pro (`1532:0555`) 在线电量读取 |
| `v1.1.0` | 2026-12-09 | 通用协议策略链、芯片级驱动与四态外设发现引擎 |
| `v1.2.0` | 2026-12-09 | RawInput 零隐私活跃输入鉴别、排除 `Flydigi CD2` 纯底座、扩展协议族 |
| `v2.0.0` | 2026-12-09 | 重构为纯原生 Win32 C++17 守护进程 + Light 原生画布卡片网格（常驻内存降低 >90%） |
| `v2.0.1` | 2026-12-10 | 悬停显示背景与控制栏、默认隐藏休眠外设、守护进程无黑框自启；提交官方商店 PR #53 |
| **`v3.0.0`** | **2027-01-02** | **响应 PR #53 审核反馈，将插件替换为纯内置 `pf.sys.battery()` 的 `battery-monitor`（`api: 1`, 零外部程序、零联网）** |

> 历史无线外设多协议完整版（含 `PecoBatteryDaemonNative.exe`）可通过 `git checkout v2.0.1` 随时回溯或自用。

---

## 2. 项目目标

为 Windows 桌面整理工具 **PecoFence（0.5.0+）** 提供符合官方商店审核标准的超轻量**本机/笔记本电池监控小工具**（插件 ID：`battery-monitor`）：

1. **零外部程序、零联网请求**：完全基于 PecoFence 内置 `pf.sys.battery()` 与 `pf.data` API，仅声明 `notify` 与 `background` 两项权限。
2. **原生 Light 画布高颜值体验**：圆角卡片、28 段彩色圆环电量条（充电蓝/绿/橙/红）、供电状态、预计剩余续航/预计充满时间、近期 Sparkline 折线与上次充满时间。
3. **24h / 7 天本地历史曲线**：通过 `pf.data`（`battery-history.json`）本地记录最多 7 天采样点，使用原生 `chart` 展示趋势、平均充/放电速率（`%/h`）与区间最高/最低电量。
4. **极简悬停交互与双提醒**：默认开启 `hoverControls`（非悬停隐藏顶栏，配合围栏透明背景实现悬浮效果），支持低电量（30 分钟冷却，回升 +5% 重置）与充满电（每插电周期一次）桌面提醒、折叠 `caption`、5 国语言（`en` / `zh-CN` / `zh-TW` / `ja` / `ko`）及台式机无电池静默降级。

---

## 3. 关键架构决策记录（ADR）

| 决策项 | 选定方案 | 放弃方案与取舍原因 |
|---|---|---|
| **官方商店合规策略 (`v3.0.0`)** | 直接替换为纯内置 API 插件 `plugins/battery-monitor/` (`api: 1`) | 响应 `DayuanJiang` 在 PR #53 的反馈：商店不允许依赖外部下载程序；纯 `pf.sys.battery()` 无需外部程序、无需网络、无需 `links` 权限，最易通过自动化审查与上架。 |
| **渲染层选择** | PecoFence **Light 层（QuickJS `api: 1` + `canvas` + `chart`）** | 相比 WebView2（20–70 MB），QuickJS 仅占 `~221 KB`；通过 28 段矢量直线近似平滑圆弧与 `rect`/`line`/`text` 实现卡片级视觉。 |
| **历史存储与功耗估算** | `pf.data` 本地文件 `battery-history.json`（7 天上限、15 分钟心跳去重、最多 600 点） | 文件体积小、跨重启保留、完全离线；结合近 3 小时同充放电状态点计算真实 `%/h` 速率与 ETA。 |
| **悬停显示控制栏** | `hover: "event"` + `enter`/`leave` 1 秒防抖 | 移开鼠标后隐藏顶栏仅展示纯净电池卡片；配合 PecoFence 围栏「背景透明度：全透明」+「标题栏：悬停时显示」避免闪烁且美观。 |
| **旧版保留策略** | `daemon-native/`、`daemon/`、`archive/web-plugin-v1.2.0/` 与 Git Tag `v2.0.1` 保留 | 确保历史无线外设多协议方案可随时追溯与一键回滚，同时 `plugins/` 目录保持纯净仅含 `battery-monitor/`。 |

---

## 4. 工作区目录导航

```text
e:\AI\AI_Work\PeccoFenceMod\
├── PROJECT_MEMORY.md                       # 本文件：项目总索引与当前进度状态
├── CHANGELOG.md                            # 语义化版本变更记录（v1.0.0 ~ v3.0.0）
├── README.md                               # 项目概览与快速命令
├── plugins\
│   └── battery-monitor\                    # v3.0.0 官方商店纯内置插件目录（5 个文件）
│       ├── plugin.json                     # api: 1, layer: light, minPecoFence: 0.5.0, notify + background
│       ├── main.js                         # QuickJS 原生 Canvas + 7 天历史 + 24h/7d 曲线 + 双提醒 + 悬停控制
│       ├── README.md                       # 中英双语说明与隐私披露
│       ├── screenshot.png                  # 640×400 英文商店截图（49,757 bytes）
│       └── screenshot.zh.png               # 640×400 中文商店截图（52,890 bytes）
├── scripts\
│   ├── run-store-checks.ps1                # 官方 tools/check.py 合规自检（针对 plugins/battery-monitor）
│   ├── deploy-local-pecofence.ps1          # 本地部署脚本（无 BOM UTF-8 写 current.txt）
│   └── ...                                 # 历史守护进程与脚本围栏工具
├── daemon-native\                          # 历史 v2.x 纯原生 C++17 外设采集守护服务源码
├── daemon\                                 # 历史 v1.x .NET 6 采集守护服务源码
├── archive\web-plugin-v1.2.0\              # 历史 v1.2.0 WebView2 插件归档
└── docs\                                   # 历史需求、架构、协议与审查文档
```

---

## 5. 常用命令速查

```powershell
# 1. 运行官方插件商店合规自检（tools/check.py）
.\scripts\run-store-checks.ps1

# 2. 部署到本地 PecoFence 插件目录（无 BOM current.txt）
.\scripts\deploy-local-pecofence.ps1 -Mode local-install

# 3. 回退到历史无线外设多协议版（含原生 C++17 守护进程）
git checkout v2.0.1
```

---

## 6. 给外部审查 Agent / 模型的说明

1. 当前仓库最新主线为 `v3.0.0`，商店上架目标插件目录为 **`plugins/battery-monitor/`**（仅 5 个文件，零外部依赖、零网络请求）。
2. 如需查阅历史外设多协议方案（`v1.0.0` ~ `v2.0.1`），请参考 [CHANGELOG.md](CHANGELOG.md)、`docs/` 及 Git Tag `v2.0.1`。
