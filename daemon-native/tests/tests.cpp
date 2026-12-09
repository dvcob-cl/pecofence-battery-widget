#include "../src/coordinator.hpp"
#include <cstdio>

using namespace peco;

static int g_passed = 0;
static int g_failed = 0;

static void Assert(bool cond, const char* name) {
    if (cond) {
        g_passed++;
        std::printf("PASS: %s\n", name);
    } else {
        g_failed++;
        std::fprintf(stderr, "FAIL: %s\n", name);
    }
}

int main() {
    // 1. HistoryEstimator
    std::vector<HistoryPoint> hist;
    int64_t t0 = 1700000000000LL;
    hist = HistoryEstimator::PushSample(hist, 90, false, t0);
    hist = HistoryEstimator::PushSample(hist, 90, false, t0 + 5 * 60000LL);
    Assert(hist.size() == 1, "History deduplicates flat reading within 20 min");
    hist = HistoryEstimator::PushSample(hist, 90, false, t0 + 21 * 60000LL);
    Assert(hist.size() == 2, "History appends heartbeat after 20 min");
    hist = HistoryEstimator::PushSample(hist, 85, false, t0 + 60 * 60000LL);
    Assert(hist.size() == 3, "History appends immediately on capacity change");

    std::vector<HistoryPoint> drainPts = {
        {t0, 100, 0},
        {t0 + 3600000LL, 90, 0},
        {t0 + 2 * 3600000LL, 80, 0},
    };
    auto est = HistoryEstimator::Estimate(drainPts, 80, false);
    Assert(est.drainPerHour.has_value() && std::abs(*est.drainPerHour - 10.0) < 0.2, "Drain rate ~10%/h");
    Assert(est.etaMinutes.has_value() && std::abs(*est.etaMinutes - 480) <= 10, "ETA ~480 min");
    Assert(est.lastChargedAt == t0, "LastChargedAt points to >=98% point");

    // 2. Razer 90B + BlackShark PA/PI
    auto razerReq = RazerDriver::BuildFeatureRequest(0x1f, 0x80);
    uint8_t xr = 0;
    for (int i = 2; i < 88; i++) xr ^= razerReq[i];
    Assert(razerReq.size() == 90 && razerReq[1] == 0x1f && razerReq[6] == 0x07 && razerReq[7] == 0x80 && razerReq[88] == xr, "Razer 90B request & XOR checksum");

    std::vector<uint8_t> fakeReply(90, 0);
    fakeReply[0] = 0x02; fakeReply[6] = 0x07; fakeReply[7] = 0x80; fakeReply[9] = 128;
    auto parsedRazer = RazerDriver::ParseFeatureReply(fakeReply, 0x80);
    Assert(parsedRazer.has_value() && (*parsedRazer)[1] == 128, "Razer 90B reply parsing");

    auto bsRemote = RazerDriver::BuildBlackSharkPaRemote(true);
    Assert(bsRemote.size() == 64 && bsRemote[0] == 0x02 && bsRemote[5] == 'P' && bsRemote[6] == 'A' && bsRemote[10] == 0xe1 && bsRemote[11] == 1, "BlackShark PA remote-on layout");
    std::vector<uint8_t> bsBat(64, 0);
    bsBat[0] = 0x02; bsBat[1] = 0x0e;
    bsBat[2] = 0x50; bsBat[3] = 0x49; bsBat[4] = 0x08; bsBat[10] = 0x04; bsBat[12] = 0x21; bsBat[13] = 0x01; bsBat[14] = 0x01; bsBat[15] = 0x26;
    Assert(RazerDriver::ParseBlackSharkPaReply(bsBat, 0x21) == 38, "BlackShark PI single frame -> 38%");

    std::vector<uint8_t> bsChained(64, 0);
    bsChained[0] = 0x02; bsChained[1] = 0x1b;
    bsChained[2] = 0x50; bsChained[3] = 0x49; bsChained[4] = 0x01; bsChained[10] = 0x03; bsChained[12] = 0x11;
    bsChained[15] = 0x50; bsChained[16] = 0x49; bsChained[17] = 0x08; bsChained[23] = 0x04; bsChained[25] = 0x2a; bsChained[26] = 0x01; bsChained[27] = 0x01; bsChained[28] = 0x02;
    Assert(RazerDriver::ParseBlackSharkPaReply(bsChained, 0x2a) == 2, "BlackShark PI chained charging -> 2");

    std::vector<uint8_t> bsAck(64, 0);
    bsAck[0] = 0x02; bsAck[1] = 0x0d; bsAck[2] = 0x50; bsAck[3] = 0x49; bsAck[10] = 0x03; bsAck[12] = 0x0e; bsAck[13] = 0x80; bsAck[14] = 0x00;
    Assert(RazerDriver::ParseBlackSharkPaRemoteAck(bsAck) == true, "BlackShark PA remote ack ok");
    bsAck[14] = 0x01;
    Assert(RazerDriver::ParseBlackSharkPaRemoteAck(bsAck) == false, "BlackShark PA remote ack err");

    // 3. Flydigi & CD2 exclusion
    std::vector<uint8_t> flyFrame(16, 0);
    flyFrame[0] = 0x5a; flyFrame[1] = 0xa5; flyFrame[2] = 0x01; flyFrame[11] = 0x17;
    auto flyParsed = FlydigiDriver::ParseFlydigiFrame(flyFrame, 0x2502);
    Assert(flyParsed.has_value() && flyParsed->first == 70 && flyParsed->second, "Flydigi 0x2502 parses 70% charging");

    HidLogicalDevice cd2;
    cd2.id = "hid:37d7:6001"; cd2.vendorId = 0x37d7; cd2.productId = 0x6001; cd2.product = "Flydigi CD2";
    cd2.channels.push_back(HidChannelInfo{L"", 0x37d7, 0x6001, 0xffa0, 0x0001, 0, 65, 65, 0});
    HidLogicalDevice apex6;
    apex6.id = "hid:37d7:2502"; apex6.vendorId = 0x37d7; apex6.productId = 0x2502; apex6.product = "Flydigi APEX 6";
    apex6.channels.push_back(HidChannelInfo{L"", 0x37d7, 0x2502, 0xffa0, 0x0001, 2, 33, 33, 0});
    FlydigiDriver flyDrv;
    Assert(!flyDrv.Matches(cd2) && flyDrv.Matches(apex6), "FlydigiDriver excludes CD2 dock and matches APEX 6");
    Assert(!HidDriverManager::IsLikelyWirelessPeripheral(cd2), "HidDriverManager excludes CD2 dock");

    // 4. EVO80 & Noise filtering
    HidLogicalDevice evo;
    evo.id = "hid:36b0:3002"; evo.vendorId = 0x36b0; evo.productId = 0x3002; evo.product = "EVO80 2.4G"; evo.manufacturer = "RDMCTMZT";
    evo.channels.push_back(HidChannelInfo{L"", 0x36b0, 0x3002, 0x0001, 0x0006, 0, 9, 2, 0});
    evo.channels.push_back(HidChannelInfo{L"", 0x36b0, 0x3002, 0xff60, 0x0061, 1, 33, 33, 0});
    Assert(HidDriverManager::InferDeviceKind(evo) == "keyboard" && HidDriverManager::IsLikelyWirelessPeripheral(evo), "EVO80 2.4G identified as wireless keyboard");

    HidLogicalDevice aura;
    aura.id = "hid:0b05:19af"; aura.vendorId = 0x0b05; aura.productId = 0x19af; aura.product = "AURA LED Controller";
    aura.channels.push_back(HidChannelInfo{L"", 0x0b05, 0x19af, 0xff72, 0x00a1, 2, 65, 65, 0});
    Assert(!HidDriverManager::IsLikelyWirelessPeripheral(aura), "AURA LED Controller excluded");

    // 5. UniversalChipset protocols & backoff
    auto akko = UniversalChipsetDriver::ParseAkkoTelinkReply({0x04, 0, 0, 0x1a, 0, 0, 0, 0, 82, 0x01});
    Assert(std::get<0>(akko) && !std::get<1>(akko) && std::get<2>(akko) == 82 && std::get<3>(akko), "Universal Akko/Telink parses 82% charging");

    auto compxReq = UniversalChipsetDriver::BuildCompxKbFrame(0x4a, 0x01);
    Assert(compxReq.size() == 20 && compxReq[19] == ((0x13 + 0x4a + 0x01) & 0xff), "Universal Compx 20B checksum");
    auto compxRep = UniversalChipsetDriver::ParseCompxKbReply({0x13, 0x4a, 0x01, 0x00, 0x02, 74, 0x10, 0x00});
    Assert(std::get<0>(compxRep) && std::get<2>(compxRep) == 74 && std::get<3>(compxRep), "Universal Compx parses 74% charging");

    auto viaBat = UniversalChipsetDriver::ParseViaCustomBatteryReply({0x08, 0x00, 0x07, 0x4c});
    Assert(std::get<0>(viaBat) && std::get<2>(viaBat) == 76, "Universal VIA 08 00 07 -> 76%");

    std::vector<uint8_t> pmoRep(33, 0);
    pmoRep[1] = 0xaa; pmoRep[2] = 0x30; pmoRep[8] = 0x55; pmoRep[9] = 78;
    Assert(UniversalChipsetDriver::ParsePmoBatteryReply(pmoRep) == 78, "Universal PMO Hub -> 78%");

    auto rainy = UniversalChipsetDriver::ParseRainy75V2Reply({0x00, 0xbe, 0xbb, 0x06, 85, 0x02, 0xed});
    Assert(std::get<0>(rainy) && std::get<1>(rainy) == 85 && std::get<2>(rainy), "Universal Rainy75 V2 -> 85% charging");

    Assert(UniversalChipsetDriver::ComputeBackoffSeconds(false, 1) == 30 &&
           UniversalChipsetDriver::ComputeBackoffSeconds(false, 3) == 120 &&
           UniversalChipsetDriver::ComputeBackoffSeconds(false, 8) == 300, "Exponential backoff 30..300");

    // 6. 四态状态机 & RawInput 活跃解析 & WindowsHidBattery
    int64_t nowMs = 1700000200000LL;
    Assert(DeviceCoordinator::ResolveEffectiveStatus("asleep", false, false, "keyboard", nowMs, nowMs) == "unsupported", "Never-reported unconfirmed -> unsupported");
    Assert(DeviceCoordinator::ResolveEffectiveStatus("asleep", true, false, "headset", nowMs, nowMs) == "asleep", "Confirmed off -> asleep");
    Assert(DeviceCoordinator::ResolveEffectiveStatus("asleep", true, true, "mouse", nowMs - 30000LL, nowMs) == "online", "Mouse 120s nap grace -> online");
    Assert(HidActivityMonitor::ExtractDeviceIdFromRawPath("\\\\?\\HID#VID_36B0&PID_3002&MI_00#7&1bad#") == "hid:36b0:3002", "RawInput path -> hid:36b0:3002");
    Assert(DeviceCoordinator::ResolveConnectionState("unsupported", nowMs - 10000LL, nowMs) == "active", "Unsupported + recent input -> active");
    Assert(DeviceCoordinator::ResolveConnectionState("unsupported", std::nullopt, nowMs) == "dongle_idle", "Unsupported + no input -> dongle_idle");
    Assert(WindowsHidBatteryProvider::ComputeBatteryPercent(3000, 4000) == 75 && !WindowsHidBatteryProvider::ComputeBatteryPercent(UINT32_MAX, 100).has_value(), "WindowsHidBattery pct & guard");

    std::printf("SUMMARY: %d passed, %d failed\n", g_passed, g_failed);
    return g_failed == 0 ? 0 : 1;
}
