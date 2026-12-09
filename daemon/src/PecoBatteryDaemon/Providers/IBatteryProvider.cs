namespace PecoBatteryDaemon.Providers;

public sealed class BatteryReading
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Vendor { get; init; } = string.Empty;
    public string Kind { get; init; } = "other"; // mouse | keyboard | headset | controller | other
    public string Transport { get; init; } = "2.4g"; // bluetooth | ble | 2.4g | usb | xinput
    public string Driver { get; init; } = string.Empty;
    public int? Capacity { get; init; }
    public bool? Charging { get; init; }
    public bool IsConfirmedOff { get; init; }
    public string Status { get; init; } = "online"; // online | charging | asleep | unsupported | offline
    public string? Note { get; init; }
}

public interface IBatteryProvider
{
    string Name { get; }
    Task<IReadOnlyList<BatteryReading>> PollAsync(CancellationToken ct);
}
