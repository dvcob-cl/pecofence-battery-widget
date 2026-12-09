using System.Text.Json.Serialization;

namespace PecoBatteryDaemon.Models;

public sealed class CustomProfile
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("kind")]
    public string Kind { get; set; } = "other";

    [JsonPropertyName("vendorId")]
    public int VendorId { get; set; }

    [JsonPropertyName("productId")]
    public int ProductId { get; set; }

    [JsonPropertyName("usagePage")]
    public int UsagePage { get; set; }

    [JsonPropertyName("usage")]
    public int Usage { get; set; }

    [JsonPropertyName("reportKind")]
    public string ReportKind { get; set; } = "feature"; // feature | input

    [JsonPropertyName("reportId")]
    public int ReportId { get; set; }

    [JsonPropertyName("readLength")]
    public int ReadLength { get; set; } = 64;

    [JsonPropertyName("trigger")]
    public byte[]? Trigger { get; set; }

    [JsonPropertyName("byteOffset")]
    public int ByteOffset { get; set; }

    [JsonPropertyName("scaleMin")]
    public int ScaleMin { get; set; }

    [JsonPropertyName("scaleMax")]
    public int ScaleMax { get; set; } = 100;
}

public sealed class ScanCandidate
{
    [JsonPropertyName("candidateId")]
    public string CandidateId { get; set; } = string.Empty;

    [JsonPropertyName("deviceKey")]
    public string DeviceKey { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("vendorId")]
    public int VendorId { get; set; }

    [JsonPropertyName("productId")]
    public int ProductId { get; set; }

    [JsonPropertyName("usagePage")]
    public int UsagePage { get; set; }

    [JsonPropertyName("usage")]
    public int Usage { get; set; }

    [JsonPropertyName("reportKind")]
    public string ReportKind { get; set; } = "feature";

    [JsonPropertyName("reportId")]
    public int ReportId { get; set; }

    [JsonPropertyName("readLength")]
    public int ReadLength { get; set; }

    [JsonPropertyName("byteOffset")]
    public int ByteOffset { get; set; }

    [JsonPropertyName("rawValue")]
    public int RawValue { get; set; }

    [JsonPropertyName("observedValues")]
    public List<int> ObservedValues { get; set; } = new();
}

public sealed class ScanStatusResponse
{
    [JsonPropertyName("active")]
    public bool Active { get; set; }

    [JsonPropertyName("sessionId")]
    public string? SessionId { get; set; }

    [JsonPropertyName("remainingSec")]
    public int RemainingSec { get; set; }

    [JsonPropertyName("probedDevices")]
    public int ProbedDevices { get; set; }

    [JsonPropertyName("candidates")]
    public List<ScanCandidate> Candidates { get; set; } = new();
}

public sealed class CalibrateRequest
{
    [JsonPropertyName("candidateId")]
    public string? CandidateId { get; set; }

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("kind")]
    public string Kind { get; set; } = "other";

    [JsonPropertyName("vendorId")]
    public int VendorId { get; set; }

    [JsonPropertyName("productId")]
    public int ProductId { get; set; }

    [JsonPropertyName("usagePage")]
    public int UsagePage { get; set; }

    [JsonPropertyName("usage")]
    public int Usage { get; set; }

    [JsonPropertyName("reportKind")]
    public string ReportKind { get; set; } = "feature";

    [JsonPropertyName("reportId")]
    public int ReportId { get; set; }

    [JsonPropertyName("readLength")]
    public int ReadLength { get; set; } = 64;

    [JsonPropertyName("byteOffset")]
    public int ByteOffset { get; set; }

    [JsonPropertyName("rawValue")]
    public int RawValue { get; set; }

    [JsonPropertyName("actualPercent")]
    public int? ActualPercent { get; set; }

    [JsonPropertyName("scaleMin")]
    public int ScaleMin { get; set; }

    [JsonPropertyName("scaleMax")]
    public int ScaleMax { get; set; } = 100;
}
