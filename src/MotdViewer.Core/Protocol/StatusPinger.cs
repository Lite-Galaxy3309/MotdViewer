using System.Diagnostics;

namespace MotdViewer.Core.Protocol;

/// <summary>
/// Entry point that dispatches a query to the Java or Bedrock implementation.
/// </summary>
public sealed class StatusPinger
{
    private readonly ServerPinger _java = new();
    private readonly BedrockPinger _bedrock = new();

    public async Task<PingResult> PingAsync(
        string host,
        int port,
        ServerEdition edition,
        PingOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        options ??= new PingOptions();

        if (edition == ServerEdition.Java)
        {
            var result = await _java.PingAsync(AddressParser.Format(host, port), options, cancellationToken).ConfigureAwait(false);
            return result with { Edition = ServerEdition.Java };
        }

        if (edition == ServerEdition.Bedrock)
        {
            return await _bedrock.PingAsync(host, port, options, cancellationToken).ConfigureAwait(false);
        }

        // Auto: Java first (the far more common case), then Bedrock.
        var stopwatch = Stopwatch.StartNew();
        var javaOptions = new PingOptions
        {
            Timeout = TimeSpan.FromMilliseconds(Math.Max(1000, options.Timeout.TotalMilliseconds / 2)),
            AllowSrv = options.AllowSrv,
            AllowLegacyFallback = options.AllowLegacyFallback,
            ProtocolVersion = options.ProtocolVersion,
        };

        var javaResult = await _java.PingAsync(AddressParser.Format(host, port), javaOptions, cancellationToken).ConfigureAwait(false);
        if (javaResult.Success)
        {
            return javaResult with { Edition = ServerEdition.Java };
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return javaResult;
        }

        var bedrockResult = await _bedrock.PingAsync(host, port, options, cancellationToken).ConfigureAwait(false);
        if (bedrockResult.Success)
        {
            return bedrockResult;
        }

        // Neither worked: report the Java error, unless the port looks like a Bedrock one.
        var preferBedrock = port == ServerEditionDefaults.BedrockPort;
        return preferBedrock ? bedrockResult : javaResult with
        {
            Error = $"{javaResult.Error} 基岩版探测：{bedrockResult.Error}",
            Elapsed = stopwatch.Elapsed,
        };
    }
}
