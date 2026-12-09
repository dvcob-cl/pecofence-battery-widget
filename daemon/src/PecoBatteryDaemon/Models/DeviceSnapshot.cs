// MIT License - Adapted concepts from battery-hub/battery-hub (https://github.com/battery-hub/battery-hub)
using System.Text.Json.Serialization;

namespace PecoBatteryDaemon.Models;

public sealed class HistoryPoint
{
    [JsonPropertyName("t")]
    public long TimestampMs { get; set; }

    [JsonPropertyName("c")]
    public int Capacity { get; set; }

    [JsonPropertyName("ch")]
    public int Charging { get; set; }
}

public sealed class DeviceSnapshot
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("vendor")]
    public string Vendor { get; set; } = string.Empty;

    [JsonPropertyName("kind")]
    public string Kind { get; set; } = "other";

    [JsonPropertyName("transport")]
    public string Transport { get; set; } = "2.4g";

    [JsonPropertyName("driver")]
    public string Driver { get; set; } = "unknown";

    [JsonPropertyName("capacity")]
    public int? Capacity { get; set; }

    [JsonPropertyName("charging")]
    public bool? Charging { get; set; }

    [JsonPropertyName("status")]
    public string Status { get; set; } = "offline"; // online | charging | asleep | unsupported | offline

    [JsonPropertyName("hasEverReported")]
    public bool HasEverReported { get; set; }

    [JsonPropertyName("connectionState")]
    public string ConnectionState { get; set; } = "disconnected"; // connected | active | dongle_idle | asleep | disconnected

    [JsonPropertyName("lastActivityAt")]
    public long? LastActivityAt { get; set; }

    [JsonPropertyName("lastSeenAt")]
    public long LastSeenAt { get; set; }

    [JsonPropertyName("readingAgeSec")]
    public int ReadingAgeSec { get; set; }

    [JsonPropertyName("drainRatePerHour")]
    public double? DrainRatePerHour { get; set; }

    [JsonPropertyName("estimatedMinutesLeft")]
    public int? EstimatedMinutesLeft { get; set; }

    [JsonPropertyName("lastChargedAt")]
    public long? LastChargedAt { get; set; }

    [JsonPropertyName("sparkline")]
    public List<int> Sparkline { get; set; } = new();

    [JsonPropertyName("note")]
    public string? Note { get; set; }

    [JsonPropertyName("diagnostic")]
    public string? Diagnostic { get; set; }
}

public sealed class HostBatterySnapshot
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "host:battery";

    [JsonPropertyName("name")]
    public string Name { get; set; } = "System Battery";

    [JsonPropertyName("capacity")]
    public int Capacity { get; set; }

    [JsonPropertyName("charging")]
    public bool Charging { get; set; }

    [JsonPropertyName("status")]
    public string Status { get; set; } = "online";
}

public sealed class DevicesResponse
{
    [JsonPropertyName("updatedAt")]
    public long UpdatedAt { get; set; }

    [JsonPropertyName("devices")]
    public List<DeviceSnapshot> Devices { get; set; } = new();

    [JsonPropertyName("hostBattery")]
    public HostBatterySnapshot? HostBattery { get; set; }
}

public sealed class DeviceHistoryResponse
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("range")]
    public string Range { get; set; } = "24h";

    [JsonPropertyName("points")]
    public List<HistoryPoint> Points { get; set; } = new();

    [JsonPropertyName("drainPerHour")]
    public double? DrainPerHour { get; set; }

    [JsonPropertyName("etaMinutes")]
    public int? EtaMinutes { get; set; }

    [JsonPropertyName("lastChargedAt")]
    public long? LastChargedAt { get; set; }
}
