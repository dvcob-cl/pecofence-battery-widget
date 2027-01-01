# pecofence-battery-widget (`battery-monitor`)

面向 **PecoFence (0.5.0+)** 官方插件商店的纯内置 API 超轻量**本机/笔记本电池监控小工具**（`v3.0.0` / 插件版本 `1.0.0`）。

> 响应官方插件商店审核反馈（商店不收录需在外部下载二进制程序的插件）：本仓库当前 `plugins/battery-monitor/` 已重构为 **零外部程序、零联网请求、零 WebView2** 的纯 `api: 1` `light` 层插件，直接调用 PecoFence 内置 `pf.sys.battery()` API 运行。
> 历史无线外设多协议版（`peripheral-battery v2.0.1` + 原生 C++17 守护进程）仍完整保留在 Git Tag `v2.0.1` 及 `daemon-native/` 中供自用与回溯。

---

## 核心特性

- **纯原生 Light 画布**：圆角卡片 + 28 段彩色圆环电量条（充电蓝/绿/橙/红）、供电状态、预计剩余续航/充满时间、迷你 Sparkline 与上次充满时间（QuickJS 仅占 `~0.21 MB`）。
- **24h / 7 天本地历史曲线**：通过 `pf.data` 持久化最多 7 天电量采样（`battery-history.json`），原生 `chart` 展示趋势、平均耗电/充电速率与最高/最低值。
- **悬停显示控制栏 & 透明悬浮**：默认 `hoverControls` 开启，移开鼠标后隐藏顶栏仅保留卡片；搭配 PecoFence 栅栏「背景透明度：全透明」+「标题栏：悬停时显示」即可透明悬浮。
- **低电量 / 充满电双提醒**：支持自定义低电量阈值（30 分钟冷却，回升 +5% 重置）与充满电阈值提醒，可选提示音。
- **多语言与台式机降级**：支持 `en` / `zh-CN` / `zh-TW` / `ja` / `ko`；台式机无电池环境自动展示友好提示卡片，零报错。

---

## 目录结构

```text
.
├── plugins/
│   └── battery-monitor/            # 官方商店插件目录（api: 1, layer: light, 零外部程序）
│       ├── plugin.json
│       ├── main.js
│       ├── README.md
│       ├── screenshot.png          # 640×400 英文商店截图
│       └── screenshot.zh.png       # 640×400 中文商店截图
├── scripts/
│   ├── run-store-checks.ps1        # 官方 tools/check.py 合规自检
│   └── deploy-local-pecofence.ps1  # 本地测试部署脚本
├── daemon-native/                  # 历史无线外设 C++17 守护进程源码（归档备查）
├── archive/web-plugin-v1.2.0/      # 历史 Web 插件归档
├── CHANGELOG.md
└── PROJECT_MEMORY.md
```

---

## 常用命令

```powershell
# 运行官方商店合规自检（tools/check.py）
.\scripts\run-store-checks.ps1

# 部署到本地 PecoFence 插件目录（无 BOM current.txt）
.\scripts\deploy-local-pecofence.ps1 -Mode local-install
```

## 许可

本项目以 **MIT License** 开源，详见 [LICENSE](LICENSE)。
