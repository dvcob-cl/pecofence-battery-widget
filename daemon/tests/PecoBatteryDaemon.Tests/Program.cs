using PecoBatteryDaemon.Drivers;
using PecoBatteryDaemon.Models;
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

Console.WriteLine($"SUMMARY: {passed} passed, {failed} failed");
return failed == 0 ? 0 : 1;
