# 02 - 系统架构、故障隔离设计与实施记录

## 1. 整体数据流与职责边界

```text
[USB HID / 2.4G Dongles] ──(Win32 SetupDi + hid.dll)──┐
[Bluetooth Classic / XInput] ─(CfgMgr32 / XInput1_4)────┼─> [C++17 DeviceCoordinator] ─> [state.json]
[BLE GATT 0x180F/0x2A19] ────(PecoBleReader.exe)────────┤            │
[RawInput RID_HEADER / ACPI] ─(零隐私输入活跃/电池)──────┘            ▼
                                                        [WinSock2 LocalHttpServer]
                                                          http://127.0.0.1:19215
                                                                     ▲
                                            pf.http (local.loopback) │
                                                                     ▼
                                            [PecoFence Light QuickJS 插件 (api: 2)]
                                             ├─ canvas  (多段电量圆环 / 卡片网格 / Sparkline)
                                             ├─ chart   (24h/7d 历史曲线)
                                             ├─ cells   (顶栏 +/↻ 与底部详情切换胶囊)
                                             └─ menu / caption / FeatureRegistry (低电通知)
```

> 注：`v1.2.0` 时代的 `.NET 6` + WebView2 架构仍完整保留在 `daemon/` 与 `archive/web-plugin-v1.2.0/`。

---

## 2. 附加模块故障隔离机制（`SafeFeatureRegistry`）

核心设计位于 `plugins/peripheral-battery/core/module-registry.js`：

1. **扩展点契约**：
   - `getExtraDevices(state)`：由 `host-battery.js` 实现，注入虚拟本机电池卡片。
   - `transformDevices(devices, state)`：由 `card-personalize.js` 实现，应用隐藏过滤、别名、自定义图标、自定义阈值与拖拽排序。
   - `decorateCard({ card, head, device, rerender })`：由 `card-personalize.js` 注入 `⋯` 菜单按钮与 HTML5 拖拽事件。
   - `getHeaderActions(state)`：由 `card-personalize.js` 在有隐藏设备时注入顶部「已隐藏 (n)」恢复入口。
   - `onDevicesUpdated(payload)`：由 `low-battery-notify.js` 与 `host-battery.js` 响应每轮轮询快照。
   - `onResize(fence)` / `onThemeChanged(theme)`：由 `responsive-layout.js` 同步密度 class（`.density-compact` / `.density-comfortable`）与 `.theme-light` / `.theme-dark`。
2. **故障熔断规则**：
   - 任何模块在 `init()` 抛错立即标记为 `degraded = true`，后续不再调用。
   - 任何模块在 Hook 调用期间抛错会累加 `errorCount`；当 `errorCount >= 3` 时自动熔断停用，绝不向上抛出未捕获异常影响 `dashboard.js` 渲染循环。
3. **物理切分验证**：
   - 将 `features/*.js` 中任意文件移除后，仅 `index.html` 中对应 `<script>` 加载失败（或移除标签），`PecoBatteryFeatures.runTransform` / `collectArray` / `runHook` 自然空转，主体仪表盘保持 100% 正常工作。

---

## 3. 实施中的关键工程问题与解决记录

1. **同一物理复合 USB 设备的多通道拆分覆盖问题（实机发现并修复）**
   - **现象**：首次 `--once` 实测时，`HidDeviceSession.GroupLogicalDevices` 使用包含 `&0005` / `&ig_00` 的路径做分组键，导致同一设备的 `mi_01`/`mi_02`/`ig_00` 被拆成多个同 `Id` 对象；前一个通道读到真实电量（如 Razer 97%、Flydigi 100%）后，后一个无供应商通道的子对象以同一 `Id` 覆写为 `asleep` / `offline`。
   - **根因与修复**：改为按 `VendorId:ProductId` 聚合同一外设的全部 HID Collection（并优先选择非 `"Controller (...)"` 修饰的产品名），使驱动一次可见全部接口，彻底消除状态覆写问题。
2. **.NET 6 直接构建产物与未签名 AppHost `0xC0000142` 问题**
   - **现象**：在部分 Windows 安全策略下，从项目工作区直接运行未签名的 `.NET 6 apphost` (`PecoBatteryDaemon.exe`) 会返回 `0xC0000142`（DLL 初始化失败），而使用已签名的 Microsoft `dotnet.exe exec PecoBatteryDaemon.dll` 稳定返回 `0`。
   - **解决**：`scripts/build-daemon.ps1` 产出 `daemon/publish/PecoBatteryDaemon.dll`，`start-daemon.ps1`、`stop-daemon.ps1` 与 `install-autostart.ps1` 统一通过 `dotnet.exe exec PecoBatteryDaemon.dll` 无窗口启动并按命令行精确管理进程。
3. **PowerShell 5.1 系统代理导致 `127.0.0.1` 探活超时**
   - **现象**：在本机存在系统代理时，PowerShell 5.1 `Invoke-RestMethod http://127.0.0.1:19215/api/health` 可能经代理绕行而超时。
   - **解决**：`scripts/start-daemon.ps1` 改用 `[System.Net.HttpWebRequest]` 显式设置 `$req.Proxy = $null`，实现毫秒级回环直连探活。
3. **PecoFence `api: 2` 严格 CSP 约束**
   - `index.html` 禁用一切内联脚本、内联 `<style>`、`style="..."` 属性与 `on*=`；动态环形图与曲线图全部通过 `<canvas>` 2D 绘制，主题/密度/状态色全部使用 CSS Class 切换。
4. **PecoFence URL 静态扫描规则**
   - `tools/check.py` 扫描插件中全部 URL 字符串并与 `permissions.local.loopback` 比对，同时要求 `README.md` 明确写明 `app` 名称（`PecoBatteryDaemon`）与端口号（`19215`）及传输内容；代码注释中禁止出现未声明的示例 URL（如 `localhost:8080`）。
5. **通用多协议策略链、底座隔离与活跃度鉴别（v1.1.0 ~ v1.2.0）**
   - `HidDriverManager` 支持同一设备按候选驱动顺序探测并缓存命中驱动；未匹配白名单的无线键鼠通过 `IsLikelyWirelessPeripheral` 兜底发现，但严格要求具备标准输入接口或明确耳机节点（彻底排除 `Flydigi CD2` 等纯充电底座）。
   - `DeviceCoordinator.ResolveEffectiveStatus` 严格区分 `IsConfirmedOff` 与「协议无应答」，避免未曾上报过电量的设备伪装成 `asleep`，统一归口为 `unsupported`，并对已读出过的鼠键提供 120s 小憩宽限期（`NapGraceMs`）。
   - `HidActivityMonitor` 仅读取 Win32 Raw Input `RID_HEADER.hDevice`（零键码/零隐私采集），产出 `connectionState: active | dongle_idle`，精准鉴别「真正在打字使用的键盘（2.4G不报电量）」与「仅插着空闲接收器」。
6. **v2.0.0 C++17 原生重构与 PecoFence Light 层避坑要点**：
   - **`NOMINMAX` 与头文件包含顺序**：`http_server.hpp` 中 `<winsock2.h>` 若早于 `types.hpp` 引入 `<windows.h>` 会触发 Windows `min/max` 宏污染 `std::max`；通过编译选项 `/DNOMINMAX` 并在头文件顶部显式 `#define NOMINMAX` + `#undef min/max` 彻底消除。
   - **UTF-8 无 BOM `current.txt`**：PowerShell 5.1 默认 `-Encoding UTF8` 会写入 3 字节 `EF BB BF` BOM，导致 PecoFence Light 宿主拼接路径 `\u{FEFF}2.0.0\plugin.json` 静默跳过加载；`deploy-local-pecofence.ps1` 已改用 `[System.IO.File]::WriteAllText(..., UTF8Encoding($false))`。
   - **Light 层 `cells` 与 `canvas` 严格类型约束**：`cells.fill` 仅接受布尔 `true`（占满剩余宽度），传入颜色字符串会被宿主丢弃；`cell.icon` 若与 `text` 共存会替代文本仅显示图标；多段直线近似圆弧时按设备数量动态分配 `12..22` 段，确保总 `canvas.draw` 步数远低于 `1000` 步上限。
