// MIT License - Ported from battery-hub/battery-hub (akko.js, compx.js, table.js, yjx.js, sinowealth.js)
using PecoBatteryDaemon.Native;

namespace PecoBatteryDaemon.Drivers;

/// <summary>
/// 跨品牌芯片方案通用驱动：
/// 按 HID 集合通道特征（UsagePage / Usage / ReportLength）自动匹配，无需为每个同方案新外设硬编码 VID:PID。
/// </summary>
public sealed class UniversalChipsetDriver : IHidBatteryDriver
{
    public string DriverId => "universal-chipset";

    private enum ChipsetFamily
    {
        AkkoTelink,
        CompxKb20,
        SonixOrVia,
        YjxMouse,
        Sinowealth
    }

    private readonly Dictionary<string, ChipsetFamily> _workingFamilyByDevice = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (int Misses, DateTime NextTryUtc)> _probeBackoff = new(StringComparer.OrdinalIgnoreCase);

    public static int ComputeBackoffSeconds(bool hadKnownProtocol, int missCount)
    {
        if (hadKnownProtocol) return 20;
        int shift = Math.Clamp(missCount - 1, 0, 4);
        return Math.Min(300, 30 << shift);
    }

    public void ResetBackoff(string? deviceId = null)
    {
        if (string.IsNullOrEmpty(deviceId)) _probeBackoff.Clear();
        else _probeBackoff.Remove(deviceId);
    }

    public bool Matches(HidLogicalDevice device) => EnumerateCandidateFamilies(device).Any();

    private static IEnumerable<ChipsetFamily> EnumerateCandidateFamilies(HidLogicalDevice d)
    {
        if (FindAkkoTelinkChannel(d) != null) yield return ChipsetFamily.AkkoTelink;
        if (FindCompxKb20Channel(d) != null) yield return ChipsetFamily.CompxKb20;
        if (FindSonixOrViaChannel(d) != null) yield return ChipsetFamily.SonixOrVia;
        if (FindYjxChannel(d) != null) yield return ChipsetFamily.YjxMouse;
        if (FindSinowealthChannel(d) != null) yield return ChipsetFamily.Sinowealth;
    }

    private static HidChannelInfo? FindAkkoTelinkChannel(HidLogicalDevice d) =>
        d.Channels.FirstOrDefault(c => c.UsagePage == 0xff1c && c.Usage == 0x0092 && (c.OutputReportLength >= 8 || c.InputReportLength >= 10));

    private static HidChannelInfo? FindCompxKb20Channel(HidLogicalDevice d) =>
        d.Channels.FirstOrDefault(c => c.UsagePage == 0xff02 && c.Usage == 0x0002 && (c.OutputReportLength == 20 || c.InputReportLength == 20));

    private static HidChannelInfo? FindSonixOrViaChannel(HidLogicalDevice d) =>
        d.Channels.FirstOrDefault(c => c.UsagePage == 0xff60 && c.Usage == 0x0061 && c.InputReportLength >= 32)
        ?? d.Channels.FirstOrDefault(c => c.UsagePage == 0xff80 && c.Usage == 0x0001 && c.InputReportLength >= 32);

    private static HidChannelInfo? FindYjxChannel(HidLogicalDevice d) =>
        d.Channels.FirstOrDefault(c => c.UsagePage == 0xff01 && c.Usage == 0x0010 && (c.OutputReportLength >= 64 || c.InputReportLength >= 10));

    private static HidChannelInfo? FindSinowealthChannel(HidLogicalDevice d)
    {
        bool hasFfa0 = d.Channels.Any(c => c.UsagePage == 0xffa0);
        if (!hasFfa0) return null;
        return d.Channels.FirstOrDefault(c => c.UsagePage == 0xffff && c.FeatureReportLength >= 65);
    }

    public async Task<HidDriverOutcome> ReadBatteryAsync(HidLogicalDevice device, CancellationToken ct)
    {
        var candidates = EnumerateCandidateFamilies(device).ToList();
        bool hasWorking = _workingFamilyByDevice.TryGetValue(device.Id, out var cached);
        if (hasWorking && candidates.Remove(cached))
        {
            candidates.Insert(0, cached);
        }

        if (_probeBackoff.TryGetValue(device.Id, out var bo) && DateTime.UtcNow < bo.NextTryUtc)
        {
            return new HidDriverOutcome
            {
                Success = false,
                IsAsleepOrOff = true,
                IsConfirmedOff = false,
                DisplayName = string.IsNullOrWhiteSpace(device.Product) ? null : device.Product,
                Vendor = string.IsNullOrWhiteSpace(device.Manufacturer) ? null : device.Manufacturer,
                Note = "chipset protocol no answer (backoff)"
            };
        }

        HidDriverOutcome? confirmedOff = null;
        HidDriverOutcome? lastFailure = null;

        foreach (var fam in candidates)
        {
            if (ct.IsCancellationRequested) break;
            HidDriverOutcome outcome = fam switch
            {
                ChipsetFamily.AkkoTelink => await ReadAkkoTelinkAsync(device, ct),
                ChipsetFamily.CompxKb20 => await ReadCompxKb20Async(device, ct),
                ChipsetFamily.SonixOrVia => await ReadSonixOrViaAsync(device, ct),
                ChipsetFamily.YjxMouse => await ReadYjxAsync(device, ct),
                ChipsetFamily.Sinowealth => await ReadSinowealthAsync(device, ct),
                _ => new HidDriverOutcome { Success = false, Note = "unsupported chipset" }
            };

            if (outcome.Success)
            {
                _workingFamilyByDevice[device.Id] = fam;
                _probeBackoff.Remove(device.Id);
                return outcome;
            }

            if (outcome.IsConfirmedOff)
            {
                _workingFamilyByDevice[device.Id] = fam;
                _probeBackoff.Remove(device.Id);
                confirmedOff = outcome;
                break;
            }

            lastFailure ??= outcome;
        }

        if (confirmedOff != null) return confirmedOff;

        int misses = (_probeBackoff.TryGetValue(device.Id, out var prevBo) ? prevBo.Misses : 0) + 1;
        int waitSec = ComputeBackoffSeconds(hasWorking, misses);
        _probeBackoff[device.Id] = (misses, DateTime.UtcNow.AddSeconds(waitSec));

        return lastFailure ?? new HidDriverOutcome
        {
            Success = false,
            IsAsleepOrOff = true,
            IsConfirmedOff = false,
            DisplayName = string.IsNullOrWhiteSpace(device.Product) ? null : device.Product,
            Vendor = string.IsNullOrWhiteSpace(device.Manufacturer) ? null : device.Manufacturer,
            Note = "chipset protocol no answer"
        };
    }

    private static string ResolveKind(HidLogicalDevice d, string fallback)
    {
        if (d.Channels.Any(c => c.UsagePage == 0x01 && c.Usage == 0x06)) return "keyboard";
        if (d.Channels.Any(c => c.UsagePage == 0x01 && c.Usage == 0x02)) return "mouse";
        if (d.Channels.Any(c => c.UsagePage == 0x01 && (c.Usage == 0x04 || c.Usage == 0x05))) return "controller";
        var n = (d.Product + " " + d.Manufacturer).ToLowerInvariant();
        if (n.Contains("keyboard") || n.Contains("kbd") || n.Contains("evo") || n.Contains("rainy") || n.Contains("aula") || n.Contains("keychron"))
            return "keyboard";
        if (n.Contains("mouse") || n.Contains("viper") || n.Contains("lamzu")) return "mouse";
        return fallback;
    }

    // 1. Akko / Telink / Wobkey / CHERRY (0xFF1C / 0x0092)
    public static (bool Matched, bool Offline, int Capacity, bool Charging) ParseAkkoTelinkReply(byte[]? f)
    {
        if (f == null || f.Length < 10 || f[0] != 0x04 || f[3] != 0x1a)
            return (false, false, 0, false);
        int level = f[8];
        if (level == 0) return (true, true, 0, false);
        if (level > 100) return (false, false, 0, false);
        bool chg = f[9] == 0x01 || f[9] == 0x03;
        return (true, false, level, chg);
    }

    private static async Task<HidDriverOutcome> ReadAkkoTelinkAsync(HidLogicalDevice d, CancellationToken ct)
    {
        var ch = FindAkkoTelinkChannel(d);
        if (ch == null) return new HidDriverOutcome { Note = "no 0xff1c channel" };
        string kind = ResolveKind(d, "mouse");
        string name = string.IsNullOrWhiteSpace(d.Product) ? "Wireless Peripheral" : d.Product;
        string vendor = string.IsNullOrWhiteSpace(d.Manufacturer) ? "Telink / Akko" : d.Manufacturer;

        using var handle = HidDeviceSession.OpenReadWrite(ch.Path);
        if (handle == null) return new HidDriverOutcome { Note = "cannot open" };

        int outLen = Math.Max(8, ch.OutputReportLength);
        int inLen = Math.Max(64, ch.InputReportLength);
        bool isKb = kind == "keyboard";

        byte[][] probes =
        {
            BuildPadded(outLen, 0x04, 0x00, 0x00, 0x1a, 0x06),
            BuildPadded(outLen, 0x04, 0x20, 0x00, 0x1a, 0x06),
        };

        HidDeviceSession.DrainInputReports(handle, inLen, 6);
        foreach (var req in probes)
        {
            int bursts = isKb ? 5 : 1;
            for (int b = 0; b < bursts && !ct.IsCancellationRequested; b++)
            {
                if (!HidDeviceSession.WriteOutputReport(handle, req, 200)) break;
                var deadline = DateTime.UtcNow.AddMilliseconds(isKb ? 150 : 500);
                while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
                {
                    var f = HidDeviceSession.ReadInputReport(handle, inLen, 80);
                    var parsed = ParseAkkoTelinkReply(f);
                    if (!parsed.Matched) continue;
                    if (parsed.Offline)
                    {
                        return new HidDriverOutcome
                        {
                            IsAsleepOrOff = true,
                            IsConfirmedOff = true,
                            DisplayName = name,
                            Kind = kind,
                            Vendor = vendor,
                            Note = $"{kind} is off"
                        };
                    }
                    return new HidDriverOutcome
                    {
                        Success = true,
                        Capacity = parsed.Capacity,
                        Charging = parsed.Charging,
                        DisplayName = name,
                        Kind = kind,
                        Vendor = vendor
                    };
                }
                if (isKb) await Task.Delay(120, ct);
            }
        }

        return new HidDriverOutcome { IsAsleepOrOff = true, IsConfirmedOff = false, DisplayName = name, Kind = kind, Vendor = vendor, Note = "akko/telink no answer" };
    }

    // 2. Compx / Beiying 20-byte 无线键盘族 (0xFF02 / 0x0002, 0x13 帧)
    public static byte[] BuildCompxKbFrame(byte command, byte argument)
    {
        var f = new byte[20];
        f[0] = 0x13;
        f[1] = command;
        f[2] = argument;
        int sum = 0;
        for (int i = 0; i < 19; i++) sum += f[i];
        f[19] = (byte)(sum & 0xff);
        return f;
    }

    public static (bool Matched, bool Offline, int Capacity, bool Charging) ParseCompxKbReply(byte[]? f)
    {
        if (f == null || f.Length < 8 || f[0] != 0x13)
            return (false, false, 0, false);

        // 链路断连通知: 13 0A 01 00 04 02 <1 linked / 0 not>
        if (f[1] == 0x0a && f[4] == 0x04 && f[5] == 0x02 && f[6] == 0x00)
            return (true, true, 0, false);

        // 推送: 13 0A 01 00 04 05 <percent> <flags>
        if (f[1] == 0x0a && f[4] == 0x04 && f[5] == 0x05 && f[6] >= 1 && f[6] <= 100)
        {
            bool chg = (f[7] & 0xf0) != 0 && (f[7] & 0x0f) == 0;
            return (true, false, f[6], chg);
        }

        // 主动查询应答: 13 4A 01 00 02 <percent> <state>
        if (f[1] == 0x4a && f[4] == 0x02 && f[5] >= 1 && f[5] <= 100)
        {
            bool chg = (f[6] & 0xf0) != 0 && (f[6] & 0x0f) == 0;
            return (true, false, f[5], chg);
        }

        return (false, false, 0, false);
    }

    private static async Task<HidDriverOutcome> ReadCompxKb20Async(HidLogicalDevice d, CancellationToken ct)
    {
        var ch = FindCompxKb20Channel(d);
        if (ch == null) return new HidDriverOutcome { Note = "no compx 20B channel" };
        string kind = ResolveKind(d, "keyboard");
        string name = string.IsNullOrWhiteSpace(d.Product) ? "Wireless Keyboard" : d.Product;
        string vendor = string.IsNullOrWhiteSpace(d.Manufacturer) ? "Compx" : d.Manufacturer;

        using var handle = HidDeviceSession.OpenReadWrite(ch.Path);
        if (handle == null) return new HidDriverOutcome { Note = "cannot open" };

        int inLen = Math.Max(20, ch.InputReportLength);
        HidDeviceSession.DrainInputReports(handle, inLen, 6);

        byte[][] seq =
        {
            BuildCompxKbFrame(0x05, 0x01),
            BuildCompxKbFrame(0x4a, 0x01),
            BuildCompxKbFrame(0x4a, 0x00),
        };

        foreach (var req in seq)
        {
            if (ct.IsCancellationRequested) break;
            if (!HidDeviceSession.WriteOutputReport(handle, req, 200)) continue;
            await Task.Delay(50, ct);
            var deadline = DateTime.UtcNow.AddMilliseconds(450);
            while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
            {
                var f = HidDeviceSession.ReadInputReport(handle, inLen, 100);
                var parsed = ParseCompxKbReply(f);
                if (!parsed.Matched) continue;
                if (parsed.Offline)
                {
                    return new HidDriverOutcome
                    {
                        IsAsleepOrOff = true,
                        IsConfirmedOff = true,
                        DisplayName = name,
                        Kind = kind,
                        Vendor = vendor,
                        Note = "keyboard is off"
                    };
                }
                return new HidDriverOutcome
                {
                    Success = true,
                    Capacity = parsed.Capacity,
                    Charging = parsed.Charging,
                    DisplayName = name,
                    Kind = kind,
                    Vendor = vendor
                };
            }
        }

        return new HidDriverOutcome { IsAsleepOrOff = true, IsConfirmedOff = false, DisplayName = name, Kind = kind, Vendor = vendor, Note = "compx 20B no answer" };
    }

    // 3. SONiX / QMK-VIA 无线键盘族 (0xFF60/0x0061 或 0xFF80/0x0001)
    public static (bool Matched, bool Offline, int Capacity) ParseSonix2001Reply(byte[]? f)
    {
        if (f == null || f.Length < 4) return (false, false, 0);
        int o = (f.Length >= 5 && f[0] == 0x00 && f[1] == 0x20) ? 1 : 0;
        if (f[o] != 0x20 || f[o + 1] != 0x01 || f[o + 2] != 0x00)
            return (false, false, 0);
        int lvl = f[o + 3];
        if (lvl == 0) return (true, true, 0);
        return (true, false, Math.Min(lvl, 100));
    }

    public static (bool Matched, int Capacity, bool Charging) ParseSonixDeviceInfoReply(byte[]? f)
    {
        if (f == null || f.Length < 27) return (false, 0, false);
        int o = (f[0] == 0x00 && f[1] == 0x55) ? 1 : 0;
        if (f.Length < o + 27 || f[o] != 0x55 || f[o + 1] != 0x10)
            return (false, 0, false);
        int lvl = f[o + 25];
        if (lvl < 1 || lvl > 100) return (false, 0, false);
        bool chg = f[o + 26] == 0x01 || f[o + 26] == 0x02;
        return (true, lvl, chg);
    }

    public static (bool Matched, bool Offline, int Capacity) ParseViaCustomBatteryReply(byte[]? f)
    {
        if (f == null || f.Length < 4) return (false, false, 0);
        int o = (f.Length >= 5 && f[0] == 0x00 && f[1] == 0x08) ? 1 : 0;
        if (f[o] != 0x08 || f[o + 1] != 0x00 || f[o + 2] != 0x07)
            return (false, false, 0);
        int lvl = f[o + 3];
        if (lvl == 0) return (true, true, 0);
        if (lvl > 100) return (false, false, 0);
        return (true, false, lvl);
    }

    public static byte[] BuildPmoFrame(int outLen, byte cmd, byte payloadLen)
    {
        var f = new byte[Math.Max(6, outLen)];
        f[0] = 0x00;
        f[1] = 0xaa;
        f[2] = cmd;
        f[3] = 0x00;
        f[4] = 0x00;
        f[5] = payloadLen;
        return f;
    }

    public static bool IsPmoSessionOk(byte[]? f)
    {
        if (f == null) return false;
        int o = (f.Length >= 2 && f[0] == 0x00 && f[1] == 0xaa) ? 1 : 0;
        return f.Length > o + 7 && f[o] == 0xaa && f[o + 7] == 0x55;
    }

    public static int? ParsePmoBatteryReply(byte[]? f)
    {
        if (f == null) return null;
        int o = (f.Length >= 2 && f[0] == 0x00 && f[1] == 0xaa) ? 1 : 0;
        if (f.Length <= o + 8 || f[o] != 0xaa || f[o + 1] != 0x30 || f[o + 2] != 0x00 || f[o + 3] != 0x00)
            return null;
        if (f[o + 7] != 0x55) return null;
        int lvl = f[o + 8];
        return lvl is >= 1 and <= 100 ? lvl : null;
    }

    public static (bool Matched, int Capacity, bool Charging) ParseRainy75V2Reply(byte[]? f)
    {
        if (f == null || f.Length < 6) return (false, 0, false);
        int o = (f.Length >= 7 && f[0] == 0x00 && f[1] == 0xbe && f[2] == 0xbb) ? 1 : 0;
        if (f.Length < o + 6 || f[o] != 0xbe || f[o + 1] != 0xbb) return (false, 0, false);
        int len = f[o + 2];
        if (len is not (0x06 or 0x0a or 0x0e)) return (false, 0, false);
        if (f.Length < o + len || f[o + len - 1] != 0xed) return (false, 0, false);
        int pct = f[o + 3];
        int state = f[o + 4];
        if (pct < 1 || pct > 100 || state > 2) return (false, 0, false);
        return (true, pct, state == 2);
    }

    private static Task<HidDriverOutcome> ReadSonixOrViaAsync(HidLogicalDevice d, CancellationToken ct)
    {
        var ch = FindSonixOrViaChannel(d);
        if (ch == null) return Task.FromResult(new HidDriverOutcome { Note = "no 0xff60/0xff80 channel" });
        string kind = ResolveKind(d, "keyboard");
        string name = string.IsNullOrWhiteSpace(d.Product) ? "Wireless Keyboard" : d.Product;
        string vendor = string.IsNullOrWhiteSpace(d.Manufacturer) ? "SONiX / VIA" : d.Manufacturer;

        using var handle = HidDeviceSession.OpenReadWrite(ch.Path);
        if (handle == null) return Task.FromResult(new HidDriverOutcome { Note = "cannot open" });

        int outLen = Math.Max(33, ch.OutputReportLength);
        int inLen = Math.Max(33, ch.InputReportLength);

        var sonix2001 = BuildPadded(outLen, 0x00, 0x20, 0x01);
        if (outLen >= 33) sonix2001[32] = 0x21;

        var sonixInfo = BuildPadded(outLen, 0x00, 0xaa, 0x10, 0x18);
        var viaCustom = BuildPadded(outLen, 0x00, 0x08, 0x00, 0x07);

        HidDeviceSession.DrainInputReports(handle, inLen, 4);

        foreach (var (probeName, req) in new[] { ("sonix2001", sonix2001), ("sonixInfo", sonixInfo), ("viaCustom", viaCustom) })
        {
            if (ct.IsCancellationRequested) break;
            if (!HidDeviceSession.WriteOutputReport(handle, req, 200)) continue;
            var deadline = DateTime.UtcNow.AddMilliseconds(260);
            while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
            {
                var f = HidDeviceSession.ReadInputReport(handle, inLen, 90);
                if (f == null) continue;

                if (probeName == "sonix2001")
                {
                    var p = ParseSonix2001Reply(f);
                    if (p.Matched)
                    {
                        return Task.FromResult(p.Offline
                            ? new HidDriverOutcome { IsAsleepOrOff = true, IsConfirmedOff = true, DisplayName = name, Kind = kind, Vendor = vendor, Note = "keyboard is off or no level" }
                            : new HidDriverOutcome { Success = true, Capacity = p.Capacity, Charging = false, DisplayName = name, Kind = kind, Vendor = vendor });
                    }
                }
                else if (probeName == "sonixInfo")
                {
                    var p = ParseSonixDeviceInfoReply(f);
                    if (p.Matched)
                    {
                        return Task.FromResult(new HidDriverOutcome { Success = true, Capacity = p.Capacity, Charging = p.Charging, DisplayName = name, Kind = kind, Vendor = vendor });
                    }
                }
                else
                {
                    var p = ParseViaCustomBatteryReply(f);
                    if (p.Matched)
                    {
                        return Task.FromResult(p.Offline
                            ? new HidDriverOutcome { IsAsleepOrOff = true, IsConfirmedOff = true, DisplayName = name, Kind = kind, Vendor = vendor, Note = "keyboard is off" }
                            : new HidDriverOutcome { Success = true, Capacity = p.Capacity, Charging = false, DisplayName = name, Kind = kind, Vendor = vendor });
                    }
                }
            }
        }

        // 4) PMO Hub 会话协议 (AA 10 -> AA 30 -> AA 11)
        if (ch.UsagePage == 0xff60 && ch.Usage == 0x0061 && (outLen == 33 || outLen == 65) && !ct.IsCancellationRequested)
        {
            byte pmoPayloadLen = (byte)(outLen - 1 - 8);
            bool pmoStarted = false;
            try
            {
                if (HidDeviceSession.WriteOutputReport(handle, BuildPmoFrame(outLen, 0x10, pmoPayloadLen), 200))
                {
                    var startDeadline = DateTime.UtcNow.AddMilliseconds(260);
                    while (DateTime.UtcNow < startDeadline && !ct.IsCancellationRequested)
                    {
                        var f = HidDeviceSession.ReadInputReport(handle, inLen, 90);
                        if (IsPmoSessionOk(f))
                        {
                            pmoStarted = true;
                            break;
                        }
                    }
                }
                if (pmoStarted && HidDeviceSession.WriteOutputReport(handle, BuildPmoFrame(outLen, 0x30, 0x18), 200))
                {
                    var batDeadline = DateTime.UtcNow.AddMilliseconds(300);
                    while (DateTime.UtcNow < batDeadline && !ct.IsCancellationRequested)
                    {
                        var f = HidDeviceSession.ReadInputReport(handle, inLen, 90);
                        var lvl = ParsePmoBatteryReply(f);
                        if (lvl.HasValue)
                        {
                            return Task.FromResult(new HidDriverOutcome
                            {
                                Success = true,
                                Capacity = lvl.Value,
                                Charging = false,
                                DisplayName = name,
                                Kind = kind,
                                Vendor = vendor
                            });
                        }
                    }
                }
            }
            finally
            {
                if (pmoStarted)
                    HidDeviceSession.WriteOutputReport(handle, BuildPmoFrame(outLen, 0x11, pmoPayloadLen), 150);
            }
        }

        // 5) WOBKEY Rainy75 V2 大包协议 (BE BB 04 ED)
        if (ch.UsagePage == 0xff60 && ch.Usage == 0x0061 && outLen >= 65 && !ct.IsCancellationRequested)
        {
            var rainyReq = BuildPadded(outLen, 0x00, 0xbe, 0xbb, 0x04, 0xed);
            if (HidDeviceSession.WriteOutputReport(handle, rainyReq, 200))
            {
                var rDeadline = DateTime.UtcNow.AddMilliseconds(260);
                while (DateTime.UtcNow < rDeadline && !ct.IsCancellationRequested)
                {
                    var f = HidDeviceSession.ReadInputReport(handle, inLen, 90);
                    var r = ParseRainy75V2Reply(f);
                    if (r.Matched)
                    {
                        return Task.FromResult(new HidDriverOutcome
                        {
                            Success = true,
                            Capacity = r.Capacity,
                            Charging = r.Charging,
                            DisplayName = name,
                            Kind = kind,
                            Vendor = vendor
                        });
                    }
                }
            }
        }

        return Task.FromResult(new HidDriverOutcome
        {
            IsAsleepOrOff = true,
            IsConfirmedOff = false,
            DisplayName = name,
            Kind = kind,
            Vendor = vendor,
            Note = "ff60/ff80 protocol no answer"
        });
    }

    // 4. YJX 无线鼠键族 (0xFF01 / 0x0010)
    public static (bool Matched, bool Offline, int Capacity, bool Charging) ParseYjxReply(byte[]? f)
    {
        if (f == null || f.Length < 10) return (false, false, 0, false);
        if ((f[0] != 0xaa && f[0] != 0xf0) || f[1] != 0x30)
        {
            if (f.Length >= 9 && f[0] == 0xaa && f[1] == 0xed && f[8] == 0x02)
                return (true, true, 0, false);
            return (false, false, 0, false);
        }
        int lvl = f[8];
        if (lvl == 0 || lvl > 100) return (true, true, 0, false);
        return (true, false, lvl, f[9] == 1);
    }

    private static Task<HidDriverOutcome> ReadYjxAsync(HidLogicalDevice d, CancellationToken ct)
    {
        var ch = FindYjxChannel(d);
        if (ch == null) return Task.FromResult(new HidDriverOutcome { Note = "no 0xff01 channel" });
        string kind = ResolveKind(d, "mouse");
        string name = string.IsNullOrWhiteSpace(d.Product) ? "Wireless Mouse" : d.Product;
        string vendor = string.IsNullOrWhiteSpace(d.Manufacturer) ? "YJX" : d.Manufacturer;

        using var handle = HidDeviceSession.OpenReadWrite(ch.Path);
        if (handle == null) return Task.FromResult(new HidDriverOutcome { Note = "cannot open" });

        int inLen = Math.Max(64, ch.InputReportLength);
        var reqStd = BuildPadded(Math.Max(65, ch.OutputReportLength), 0x00, 0x55, 0x30, 0xa5, 0x0b, 0x2e, 0x01, 0x01, 0x01);
        var reqF0 = BuildPadded(Math.Max(64, ch.OutputReportLength), 0xf0, 0x30, 0x01);

        HidDeviceSession.DrainInputReports(handle, inLen, 4);
        foreach (var req in new[] { reqStd, reqF0 })
        {
            if (ct.IsCancellationRequested) break;
            if (!HidDeviceSession.WriteOutputReport(handle, req, 200)) continue;
            var deadline = DateTime.UtcNow.AddMilliseconds(450);
            while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
            {
                var f = HidDeviceSession.ReadInputReport(handle, inLen, 100);
                var parsed = ParseYjxReply(f);
                if (!parsed.Matched) continue;
                if (parsed.Offline)
                {
                    return Task.FromResult(new HidDriverOutcome
                    {
                        IsAsleepOrOff = true,
                        IsConfirmedOff = true,
                        DisplayName = name,
                        Kind = kind,
                        Vendor = vendor,
                        Note = $"{kind} is off"
                    });
                }
                return Task.FromResult(new HidDriverOutcome
                {
                    Success = true,
                    Capacity = parsed.Capacity,
                    Charging = parsed.Charging,
                    DisplayName = name,
                    Kind = kind,
                    Vendor = vendor
                });
            }
        }

        return Task.FromResult(new HidDriverOutcome { IsAsleepOrOff = true, IsConfirmedOff = false, DisplayName = name, Kind = kind, Vendor = vendor, Note = "yjx no answer" });
    }

    // 5. Sinowealth / Glorious / LAMZU 族 (0xFFA0 + 0xFFFF Feature Report 0)
    private static async Task<HidDriverOutcome> ReadSinowealthAsync(HidLogicalDevice d, CancellationToken ct)
    {
        var ch = FindSinowealthChannel(d);
        if (ch == null) return new HidDriverOutcome { Note = "no 0xffff feature channel" };
        string kind = ResolveKind(d, "mouse");
        string name = string.IsNullOrWhiteSpace(d.Product) ? "Wireless Mouse" : d.Product;
        string vendor = string.IsNullOrWhiteSpace(d.Manufacturer) ? "Sinowealth" : d.Manufacturer;

        using var handle = HidDeviceSession.OpenReadWrite(ch.Path);
        if (handle == null) return new HidDriverOutcome { Note = "cannot open" };

        var req = BuildPadded(65, 0x00, 0x00, 0x00, 0x02, 0x02, 0x00, 0x83);
        if (!HidDeviceSession.SendFeatureReport(handle, req))
            return new HidDriverOutcome { IsAsleepOrOff = true, IsConfirmedOff = false, DisplayName = name, Kind = kind, Vendor = vendor, Note = "set-feature failed" };

        for (int i = 0; i < 6 && !ct.IsCancellationRequested; i++)
        {
            await Task.Delay(50, ct);
            var f = HidDeviceSession.GetFeatureReport(handle, 0x00, 65);
            if (f == null || f.Length < 9) continue;
            byte status = f[1];
            if (status == 0xa4)
            {
                return new HidDriverOutcome
                {
                    IsAsleepOrOff = true,
                    IsConfirmedOff = true,
                    DisplayName = name,
                    Kind = kind,
                    Vendor = vendor,
                    Note = $"{kind} is asleep or off"
                };
            }
            if (status == 0xa1 && f[4] == 0x02 && f[6] == 0x83 && f[8] >= 1 && f[8] <= 100)
            {
                return new HidDriverOutcome
                {
                    Success = true,
                    Capacity = f[8],
                    Charging = f[7] == 1,
                    DisplayName = name,
                    Kind = kind,
                    Vendor = vendor
                };
            }
        }

        return new HidDriverOutcome { IsAsleepOrOff = true, IsConfirmedOff = false, DisplayName = name, Kind = kind, Vendor = vendor, Note = "sinowealth no answer" };
    }

    private static byte[] BuildPadded(int length, params byte[] prefix)
    {
        var arr = new byte[Math.Max(length, prefix.Length)];
        Buffer.BlockCopy(prefix, 0, arr, 0, prefix.Length);
        return arr;
    }
}
