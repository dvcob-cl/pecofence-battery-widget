using PecoBatteryDaemon.Drivers;
using PecoBatteryDaemon.Models;
using PecoBatteryDaemon.Native;
using PecoBatteryDaemon.Providers;
using PecoBatteryDaemon.Services;

int passed = 0;
int failed = 0;

void Assert(bool cond, string name)
{
    if (cond)
    {
        passed++;
        Console.WriteLine($"PASS: {name}");
    }
    else
    {
        failed++;
        Console.Error.WriteLine($"FAIL: {name}");
    }
}

// 1. HistoryEstimator: 心跳去重与 300 点上限
var hist = new List<HistoryPoint>();
long t0 = 1_700_000_000_000L;
hist = HistoryEstimator.PushSample(hist, 90, false, t0);
hist = HistoryEstimator.PushSample(hist, 90, false, t0 + 5 * 60_000L); // < 20 min 不重复追加
Assert(hist.Count == 1, "History deduplicates flat reading within 20 min");
hist = HistoryEstimator.PushSample(hist, 90, false, t0 + 21 * 60_000L); // >= 20 min 心跳追加
Assert(hist.Count == 2, "History appends heartbeat after 20 min");
hist = HistoryEstimator.PushSample(hist, 85, false, t0 + 60 * 60_000L); // 电量变化立即追加
Assert(hist.Count == 3, "History appends immediately on capacity change");

// 2. HistoryEstimator: 线性回归速率与 ETA
var drainPts = new List<HistoryPoint>
{
    new() { TimestampMs = t0, Capacity = 100, Charging = 0 },
    new() { TimestampMs = t0 + 1 * 3_600_000L, Capacity = 90, Charging = 0 },
    new() { TimestampMs = t0 + 2 * 3_600_000L, Capacity = 80, Charging = 0 }
};
var (drain, eta, lastChg) = HistoryEstimator.Estimate(drainPts, 80, false);
Assert(drain.HasValue && Math.Abs(drain.Value - 10.0) < 0.2, $"Drain rate ~10%/h (got {drain})");
Assert(eta.HasValue && Math.Abs(eta.Value - 480) <= 10, $"ETA ~480 min (got {eta})");
Assert(lastChg == t0, "LastChargedAt points to >=98% point");

// 3. RazerDriver 90B 请求校验与响应解析
var razerReq = RazerDriver.BuildFeatureRequest(0x1f, 0x80);
Assert(razerReq.Length == 90 && razerReq[1] == 0x1f && razerReq[6] == 0x07 && razerReq[7] == 0x80, "Razer build request fields");
byte xor = 0;
for (int i = 2; i < 88; i++) xor ^= razerReq[i];
Assert(razerReq[88] == xor, "Razer XOR checksum matches");

var fakeReply = new byte[90];
fakeReply[0] = 0x02; fakeReply[6] = 0x07; fakeReply[7] = 0x80; fakeReply[9] = 128;
var parsedRazer = RazerDriver.ParseFeatureReply(fakeReply, 0x80);
Assert(parsedRazer != null && parsedRazer[1] == 128, "Razer parse reply extracts args");

// 3b. Razer BlackShark V2 Pro (2023) 0x0555 PA/PI 协议构帧与解析
var bsRemote = RazerDriver.BuildBlackSharkPaRemote(true);
Assert(bsRemote.Length == 64 && bsRemote[0] == 0x02 && bsRemote[5] == 0x50 && bsRemote[6] == 0x41 && bsRemote[9] == 0x02 && bsRemote[10] == 0xE1 && bsRemote[11] == 0x01,
    "BlackShark PA remote-on frame layout");
var bsQuery = RazerDriver.BuildBlackSharkPaQuery(0x21);
Assert(bsQuery.Length == 64 && bsQuery[0] == 0x02 && bsQuery[2] == 0x08 && bsQuery[7] == 0x08 && bsQuery[9] == 0x03 && bsQuery[10] == 0x21,
    "BlackShark PA battery query layout");
var bsBatReply = new byte[64];
bsBatReply[0] = 0x02; bsBatReply[1] = 0x0e;
bsBatReply[2] = 0x50; bsBatReply[3] = 0x49; bsBatReply[4] = 0x08; bsBatReply[10] = 0x04; bsBatReply[12] = 0x21; bsBatReply[13] = 0x01; bsBatReply[14] = 0x01; bsBatReply[15] = 0x26;
Assert(RazerDriver.ParseBlackSharkPaReply(bsBatReply, 0x21) == 38, "BlackShark PI single battery frame -> 38%");

// 串联两个 PI 子帧：前置遥测帧(len=13: 10+3) + 充电应答帧(0x2a=0x02)
var bsChained = new byte[64];
bsChained[0] = 0x02; bsChained[1] = 0x1b;
bsChained[2] = 0x50; bsChained[3] = 0x49; bsChained[4] = 0x01; bsChained[10] = 0x03; bsChained[12] = 0x11;
bsChained[15] = 0x50; bsChained[16] = 0x49; bsChained[17] = 0x08; bsChained[23] = 0x04; bsChained[25] = 0x2a; bsChained[26] = 0x01; bsChained[27] = 0x01; bsChained[28] = 0x02;
Assert(RazerDriver.ParseBlackSharkPaReply(bsChained, 0x2a) == 2, "BlackShark PI chained charging frame -> 2");

var bsAckOk = new byte[64];
bsAckOk[0] = 0x02; bsAckOk[1] = 0x0d;
bsAckOk[2] = 0x50; bsAckOk[3] = 0x49; bsAckOk[4] = 0x01; bsAckOk[10] = 0x03; bsAckOk[12] = 0x0E; bsAckOk[13] = 0x80; bsAckOk[14] = 0x00;
Assert(RazerDriver.ParseBlackSharkPaRemoteAck(bsAckOk) == true, "BlackShark PI remote ack ok -> true");
bsAckOk[14] = 0x01;
Assert(RazerDriver.ParseBlackSharkPaRemoteAck(bsAckOk) == false, "BlackShark PI remote ack err -> false");

// 4. FlydigiDriver 帧解析
var flyFrame = new byte[16];
flyFrame[0] = 0x5a; flyFrame[1] = 0xa5; flyFrame[2] = 0x01; flyFrame[11] = 0x17; // charging(1), level 7*10=70 on 0x2502
var parsedFly = FlydigiDriver.ParseFlydigiFrame(flyFrame, 0x2502);
Assert(parsedFly.HasValue && parsedFly.Value.Capacity == 70 && parsedFly.Value.Charging, "Flydigi 0x2502 parses 70% charging");

// 5. Logitech HID++ 解析
var u = LogitechHidppDriver.ParseUnified(new byte[] { 76, 0, 1 });
Assert(u.Capacity == 76 && u.Charging, "Logitech Unified Battery 76% charging");
var v = LogitechHidppDriver.ParseVoltage(new byte[] { 0x10, 0x5e, 0x00 }); // 4190 mV
Assert(v.Capacity == 100 && !v.Charging, "Logitech Voltage 4190mV -> 100%");

// 6. GenericCalibratedDriver 量程映射
Assert(GenericCalibratedDriver.MapRawToPercent(128, 0, 255) == 50, "Generic scale 128/255 -> 50%");
Assert(GenericCalibratedDriver.MapRawToPercent(40, 0, 80) == 50, "Generic custom scale 40/80 -> 50%");

// 7. DeviceCoordinator 四态状态机 (online | charging | asleep | unsupported | offline)
long nowMs = 1_700_000_200_000L;
Assert(DeviceCoordinator.ResolveEffectiveStatus("asleep", isConfirmedOff: false, hasEverReported: false, "keyboard", nowMs, nowMs) == "unsupported",
    "Never-reported unconfirmed timeout maps to unsupported");
Assert(DeviceCoordinator.ResolveEffectiveStatus("asleep", isConfirmedOff: true, hasEverReported: false, "headset", nowMs, nowMs) == "asleep",
    "Confirmed off maps to asleep even on first poll");
Assert(DeviceCoordinator.ResolveEffectiveStatus("asleep", isConfirmedOff: true, hasEverReported: true, "mouse", nowMs - 30_000L, nowMs) == "online",
    "Mouse within 120s nap grace stays online");
Assert(DeviceCoordinator.ResolveEffectiveStatus("asleep", isConfirmedOff: true, hasEverReported: true, "mouse", nowMs - 180_000L, nowMs) == "asleep",
    "Mouse past 120s nap grace transitions to asleep");
Assert(DeviceCoordinator.ResolveEffectiveStatus("asleep", isConfirmedOff: true, hasEverReported: true, "headset", nowMs - 10_000L, nowMs) == "asleep",
    "Headset confirmed off does not use nap grace");

// 8. HidDriverManager 无线外设通用识别与噪音排除
var evoKbd = new HidLogicalDevice
{
    Id = "hid:36b0:3002",
    VendorId = 0x36b0,
    ProductId = 0x3002,
    Product = "EVO80 2.4G",
    Manufacturer = "RDMCTMZT",
    Channels = new()
    {
        new HidChannelInfo { UsagePage = 0x0001, Usage = 0x0006, InputReportLength = 9 },
        new HidChannelInfo { UsagePage = 0xff60, Usage = 0x0061, InputReportLength = 33, OutputReportLength = 33 },
        new HidChannelInfo { UsagePage = 0xff00, Usage = 0x0001, InputReportLength = 64, OutputReportLength = 64 }
    }
};
Assert(HidDriverManager.InferDeviceKind(evoKbd) == "keyboard" && HidDriverManager.IsLikelyWirelessPeripheral(evoKbd),
    "EVO80 2.4G identified as wireless keyboard");

var auraLed = new HidLogicalDevice
{
    Id = "hid:0b05:19af",
    VendorId = 0x0b05,
    ProductId = 0x19af,
    Product = "AURA LED Controller",
    Manufacturer = "AsusTek Computer Inc.",
    Channels = new() { new HidChannelInfo { UsagePage = 0xff72, Usage = 0x00a1, InputReportLength = 65, OutputReportLength = 65 } }
};
Assert(!HidDriverManager.IsLikelyWirelessPeripheral(auraLed), "AURA LED Controller excluded from wireless peripherals");

var soundbar = new HidLogicalDevice
{
    Id = "hid:35bb:b001",
    VendorId = 0x35bb,
    ProductId = 0xb001,
    Product = "HECATE G1500 BAR",
    Manufacturer = "Jieli Technology",
    Channels = new() { new HidChannelInfo { UsagePage = 0x000c, Usage = 0x0001, InputReportLength = 2 } }
};
Assert(!HidDriverManager.IsLikelyWirelessPeripheral(soundbar), "HECATE G1500 BAR soundbar excluded");

// 9. UniversalChipsetDriver 通用芯片协议帧解析
var akko = UniversalChipsetDriver.ParseAkkoTelinkReply(new byte[] { 0x04, 0, 0, 0x1a, 0, 0, 0, 0, 82, 0x01 });
Assert(akko.Matched && !akko.Offline && akko.Capacity == 82 && akko.Charging, "Universal Akko/Telink parses 82% charging");

var compxReq = UniversalChipsetDriver.BuildCompxKbFrame(0x4a, 0x01);
Assert(compxReq.Length == 20 && compxReq[0] == 0x13 && compxReq[19] == ((0x13 + 0x4a + 0x01) & 0xff), "Universal Compx 20B checksum matches");
var compxRep = UniversalChipsetDriver.ParseCompxKbReply(new byte[] { 0x13, 0x4a, 0x01, 0x00, 0x02, 74, 0x10, 0x00 });
Assert(compxRep.Matched && compxRep.Capacity == 74 && compxRep.Charging, "Universal Compx 20B parses 74% charging");

var sonix = UniversalChipsetDriver.ParseSonix2001Reply(new byte[] { 0x20, 0x01, 0x00, 65 });
Assert(sonix.Matched && !sonix.Offline && sonix.Capacity == 65, "Universal SONiX 20 01 parses 65%");

var viaBat = UniversalChipsetDriver.ParseViaCustomBatteryReply(new byte[] { 0x08, 0x00, 0x07, 0x4c });
Assert(viaBat.Matched && !viaBat.Offline && viaBat.Capacity == 76, "Universal VIA 08 00 07 parses 76%");

var yjx = UniversalChipsetDriver.ParseYjxReply(new byte[] { 0xaa, 0x30, 0, 0, 0, 0, 0, 0, 88, 0x01 });
Assert(yjx.Matched && !yjx.Offline && yjx.Capacity == 88 && yjx.Charging, "Universal YJX parses 88% charging");

// 10. 底座隔离与 Flydigi 精确匹配
var cd2Dock = new HidLogicalDevice
{
    Id = "hid:37d7:6001",
    VendorId = 0x37d7,
    ProductId = 0x6001,
    Product = "Flydigi CD2",
    Manufacturer = "flydigi",
    Channels = new() { new HidChannelInfo { UsagePage = 0xffa0, Usage = 0x0001, InputReportLength = 65, OutputReportLength = 65 } }
};
var apex6 = new HidLogicalDevice
{
    Id = "hid:37d7:2502",
    VendorId = 0x37d7,
    ProductId = 0x2502,
    Product = "Flydigi APEX 6",
    Channels = new() { new HidChannelInfo { UsagePage = 0xffa0, Usage = 0x0001, InputReportLength = 33, OutputReportLength = 33 } }
};
var flyDriver = new FlydigiDriver();
Assert(!flyDriver.Matches(cd2Dock) && flyDriver.Matches(apex6), "FlydigiDriver excludes CD2 dock (0x6001) and matches APEX 6 (0x2502)");
Assert(!HidDriverManager.IsLikelyWirelessPeripheral(cd2Dock), "HidDriverManager excludes CD2 pure vendor dock");

// 11. PMO Hub / Rainy75 V2 / 退避策略
var pmoReply = new byte[33];
pmoReply[0] = 0x00; pmoReply[1] = 0xaa; pmoReply[2] = 0x30; pmoReply[8] = 0x55; pmoReply[9] = 78;
Assert(UniversalChipsetDriver.ParsePmoBatteryReply(pmoReply) == 78, "Universal PMO Hub parses 78%");
pmoReply[8] = 0x0f;
Assert(UniversalChipsetDriver.ParsePmoBatteryReply(pmoReply) == null, "Universal PMO Hub rejects error 0x0F");

var rainyV2 = UniversalChipsetDriver.ParseRainy75V2Reply(new byte[] { 0x00, 0xbe, 0xbb, 0x06, 85, 0x02, 0xed });
Assert(rainyV2.Matched && rainyV2.Capacity == 85 && rainyV2.Charging, "Universal Rainy75 V2 parses 85% charging");

Assert(UniversalChipsetDriver.ComputeBackoffSeconds(false, 1) == 30
    && UniversalChipsetDriver.ComputeBackoffSeconds(false, 2) == 60
    && UniversalChipsetDriver.ComputeBackoffSeconds(false, 3) == 120
    && UniversalChipsetDriver.ComputeBackoffSeconds(false, 8) == 300,
    "Exponential backoff grows 30 -> 60 -> 120 -> 300 cap");

// 12. 只读 Raw Input 活跃追踪与四态连接态解析
Assert(HidActivityMonitor.ExtractDeviceIdFromRawPath(@"\\?\HID#VID_36B0&PID_3002&MI_00#7&1bad87f9&0&0000#{884b96c3}") == "hid:36b0:3002",
    "RawInput path extracts hid:36b0:3002");
Assert(DeviceCoordinator.ResolveConnectionState("unsupported", nowMs - 10_000L, nowMs) == "active",
    "Unsupported with recent input -> active");
Assert(DeviceCoordinator.ResolveConnectionState("unsupported", null, nowMs) == "dongle_idle",
    "Unsupported without input -> dongle_idle");

// 13. Windows HID Battery Class 百分比计算
Assert(WindowsHidBatteryProvider.ComputeBatteryPercent(3000, 4000) == 75
    && WindowsHidBatteryProvider.ComputeBatteryPercent(uint.MaxValue, 100) == null,
    "WindowsHidBatteryProvider computes 75% and guards u32.MaxValue");

Console.WriteLine($"SUMMARY: {passed} passed, {failed} failed");
return failed == 0 ? 0 : 1;
