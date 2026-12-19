namespace MotdViewer.Core.Protocol;

/// <summary>
/// Outcome of one query against one server address.
/// </summary>
public sealed record PingResult
{
    public required bool Success { get; init; }

    public ServerStatus? Status { get; init; }

    /// <summary>The address the user typed.</summary>
    public required string RequestedHost { get; init; }

    /// <summary>The host actually connected to, after SRV resolution.</summary>
    public required string ConnectedHost { get; init; }

    public required int ConnectedPort { get; init; }

    /// <summary>Round-trip latency of the ping packet in milliseconds.</summary>
    public long LatencyMs { get; init; }

    public TimeSpan Elapsed { get; init; }

    public string? Error { get; init; }

    public bool UsedSrv { get; init; }

    public bool IsLegacyPing { get; init; }

    /// <summary>Which edition answered (Auto queries resolve to Java or Bedrock).</summary>
    public ServerEdition Edition { get; init; } = ServerEdition.Java;

    public bool IsBedrockPing { get; init; }

    public string TargetDisplay => UsedSrv
        ? $"{ConnectedHost}:{ConnectedPort}"
        : string.Empty;

    public static PingResult Failed(string host, string error, TimeSpan elapsed) => new()
    {
        Success = false,
        RequestedHost = host,
        ConnectedHost = host,
        ConnectedPort = 25565,
        Error = error,
        Elapsed = elapsed,
    };
}
