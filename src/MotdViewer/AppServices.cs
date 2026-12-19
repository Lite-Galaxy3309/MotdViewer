using MotdViewer.Services;

namespace MotdViewer;

/// <summary>
/// Tiny service locator. The app is small enough that a DI container would be noise.
/// </summary>
public static class AppServices
{
    public static SettingsService Settings { get; } = new();

    public static ProtocolFacade Pinger { get; } = new();
}

/// <summary>
/// Wraps the core pingers with the timeout and edition configured in the UI.
/// </summary>
public sealed class ProtocolFacade
{
    private readonly Core.Protocol.StatusPinger _pinger = new();

    public Task<Core.Protocol.PingResult> PingAsync(
        string host,
        int port,
        Core.Protocol.ServerEdition edition,
        CancellationToken cancellationToken = default)
    {
        var settings = AppServices.Settings.Current;
        var options = new Core.Protocol.PingOptions
        {
            Timeout = TimeSpan.FromSeconds(Math.Clamp(settings.TimeoutSeconds, 1, 60)),
            AllowSrv = settings.UseSrv,
            AllowLegacyFallback = settings.UseLegacyFallback,
        };

        return _pinger.PingAsync(host, port, edition, options, cancellationToken);
    }
}
