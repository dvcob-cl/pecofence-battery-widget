# 03 - 本地 HTTP API 契约、外设协议与本机实测记录

## 1. 本地 HTTP REST API（仅监听 `http://127.0.0.1:19215`）

| 端点 | 方法 | 说明 | 返回示例概要 |
|---|---|---|---|
| `/api/health` | `GET` | 健康检查与运行状态 | `{"ok":true,"version":"2.0.1","runtime":"native-cpp","port":19215,"uptimeSec":42,"providers":[...]}` |
| `/api/devices` | `GET` | 获取全部设备实时快照与本机电池 | `{"updatedAt":179...,"devices":[DeviceSnapshot],"hostBattery":null\|{...}}` |
| `/api/devices/refresh` | `POST` | 立即触发全量重扫并返回快照 | 同 `/api/devices` |
| `/api/devices/{id}/history?range=24h\|7d` | `GET` | 查询单设备 24h / 7d 采样点与统计 | `{"id":"...","range":"24h","points":[{"t":...,"c":97,"ch":0}],"drainPerHour":1.2,"etaMinutes":4200,"lastChargedAt":...}` |
| `/api/scan/start` | `POST` | 启动 30 秒未知 HID 设备扫描会话 | `{"ok":true,"sessionId":"a1b2c3","durationSec":30}` |
| `/api/scan/status` | `GET` | 查询扫描倒计时与捕获到的候选字节 | `{"active":true,"remainingSec":18,"probedDevices":2,"candidates":[...]}` |
| `/api/scan/calibrate` | `POST` | 保存未知设备自定义 Profile 并立即刷新 | `{"ok":true,"profile":{...}}` |
| `/api/scan/profiles/{id}` | `DELETE` | 删除已保存的自定义 Profile | `{"ok":true,"id":"custom:..."}` |

---

## 2. 已内置外设协议清单（源自 MIT `battery-hub/battery-hub`）

| 模块 / 驱动 | 覆盖设备与协议原理 |
|---|---|
| `BluetoothClassicProvider` | Windows PnP `DEVPKEY_Bluetooth_Battery`（`{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2`）、蓝牙耳机 HFP System 节点关联、XInput 1.4 无线手柄（`XInputGetBatteryInformation`）。 |
| `BleGattProvider` | 通过 `PecoBleReader.exe` 调用 WinRT `BluetoothLEDevice` 只读查询 GATT Battery Service (`0x180F`) / Battery Level Characteristic (`0x2A19`)。 |
| `RazerDriver` | ① OpenRazer 90 字节 Feature Report（`0x00`, Class `0x07`, Cmd `0x80`/`0x84`, Byte 88 XOR 校验，`STATUS_TIMEOUT=0x04` 判休眠）；② Razer BlackShark V2 Pro 2023 (`0x0555`) `0xFF00` 通道 Report ID `0x02` 64 字节 `"PA"`/`"PI"` 控制协议（`0xE1` 远程模式握手 + `0x21` 电量 + `0x2a` 充电）；③ Razer BlackShark V2 HyperSpeed / Kraken V4 MediaTek `0xFF14` 帧与 Avnera 特征交换。 |
| `FlydigiDriver` | VID `0x37D7`（Apex 4/5/6、Vader 4/5 Pro 等），通过 `0xFFA0/0x0001` 发送 `5A A5 01 02 03` / `5A A5 01 02 00` 查询帧解析 `r[11]` 状态半字节与电量步进。 |
| `LogitechHidppDriver` | VID `0x046D` HID++ 2.0 Long Report (`0x11`)，支持 `0x1004` Unified Battery、`0x1000` Battery Status、`0x1001` Voltage 锂电放电曲线，自动遍历直连 `0xFF` 与接收器 Slot `1..6`。 |
| `ControllersDriver` | PlayStation DualSense / DualShock 4（含蓝牙校准激活 `0x05`）、Nintendo Switch Pro / Joy-Con（Subcommand `0x02`）、8BitDo D-input / Ultimate 2 2.4G、Steam Controller。 |
| `TabledHidDriver` | HECATE G5 Max (`0x35BB`) 唤醒+查询、ASUS ROG (`0x0B05`)、SteelSeries (`0x1038`)、HyperX (`0x03F0`)、Corsair Bragi (`0x1B1C`)、ATK/VXE Compx (`0x3554`)、MCHOSE (`0x36A7`)。 |
| `WindowsHidBatteryProvider` | 枚举 Windows `GUID_DEVINTERFACE_BATTERY` 下的 `hid#` 设备，通过 `IOCTL_BATTERY_QUERY_STATUS` 读取标准 HID 电池电量（过滤本机 `acpi#`）。 |
| `UniversalChipsetDriver` | 按 HID 通道特征跨品牌匹配 5 大芯片协议族（含指数退避 `30s..300s`）：Akko/Telink (`0xFF1C/0x0092`)、Compx 20B 键盘 (`0xFF02/0x0002`)、SONiX/QMK-VIA/PMO Hub/Rainy75 V2 (`0xFF60/0x0061`, `0xFF80/0x0001`)、YJX (`0xFF01/0x0010`)、Sinowealth (`0xFFA0+0xFFFF`)。 |
| `GenericCalibratedDriver` | 支持未知设备 30 秒扫描捕获与任意偏移/量程缩放 Profile（如未内置的国产三模键盘）。 |

---

## 3. 本机真实硬件实测结果

测试时间：`2026-12-09`，使用 `PecoBatteryDaemon.exe --once` 实测本机连接设备：

| VID:PID | 识别设备名称 | 匹配驱动 | 实测结果 | 备注 |
|---|---|---|---|---|
| `1532:00B3` | Razer HyperPolling Wireless Dongle | `razer` | **97% (`online`, 未充电)** | 与 Razer 鼠标真实电量一致 |
| `37D7:2502` | Flydigi APEX 6 | `flydigi` | **100% (`online`, 未充电)** | `0xFFA0/0x0001` 精准读取 |
| `1532:0555` | Razer BlackShark V2 Pro (2023) | `razer` | **`online`（已实测真实电量与充电状态，v1.0.1 修复）** | 通过 `0xFF00` `"PA"`/`"PI"` 协议读取 |
| `37D7:6001` | Flydigi CD2 | 已排除 | 不误报（v1.2.0 修正） | 为纯充电底座（无标准输入集合） |
| `36B0:3002` | EVO80 2.4G（机械键盘接收器） | `universal-chipset` | **`unsupported` + `active`/`dongle_idle`（v1.2.0 活跃鉴别）** | 原厂 2.4G 固件（包括 PMO/VIA 探测）未向主机开放电量；RawInput 可精确鉴别活跃打字接入状态 |
| `35BB:B001` | HECATE G1500 BAR | 已排除 | 不误报 | 为桌面条形音箱，无内置电池 |
