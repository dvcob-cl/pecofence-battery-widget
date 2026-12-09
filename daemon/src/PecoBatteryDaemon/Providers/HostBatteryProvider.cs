using System.Runtime.InteropServices;
using PecoBatteryDaemon.Models;

namespace PecoBatteryDaemon.Providers;

public static class HostBatteryProvider
{
    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemPowerStatus(out SystemPowerStatus status);

    public static HostBatterySnapshot? Read()
    {
        if (!GetSystemPowerStatus(out var s)) return null;
        if ((s.BatteryFlag & 128) != 0 || s.BatteryLifePercent > 100)
            return null; // 台式机或无内置电池

        bool charging = s.ACLineStatus == 1 || (s.BatteryFlag & 8) != 0;
        return new HostBatterySnapshot
        {
            Id = "host:battery",
            Name = "System Battery",
            Capacity = s.BatteryLifePercent,
            Charging = charging,
            Status = charging ? "charging" : "online"
        };
    }
}
