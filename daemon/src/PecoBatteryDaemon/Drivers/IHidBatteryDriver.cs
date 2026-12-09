using PecoBatteryDaemon.Native;
using PecoBatteryDaemon.Providers;

namespace PecoBatteryDaemon.Drivers;

public sealed class HidDriverOutcome
{
    public bool Success { get; init; }
    public bool IsAsleepOrOff { get; init; }
    public bool IsConfirmedOff { get; init; }
    public int? Capacity { get; init; }
    public bool? Charging { get; init; }
    public string? DisplayName { get; init; }
    public string? Kind { get; init; }
    public string? Vendor { get; init; }
    public string? Transport { get; init; }
    public string? Note { get; init; }
}

public interface IHidBatteryDriver
{
    string DriverId { get; }
    bool Matches(HidLogicalDevice device);
    Task<HidDriverOutcome> ReadBatteryAsync(HidLogicalDevice device, CancellationToken ct);
}
