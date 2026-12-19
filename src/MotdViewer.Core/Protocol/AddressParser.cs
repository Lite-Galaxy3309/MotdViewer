namespace MotdViewer.Core.Protocol;

/// <summary>
/// Splits a user-typed server address into host and port, tolerating
/// "host", "host:port", "[::1]:port", and stray "minecraft://" prefixes.
/// </summary>
public static class AddressParser
{
    public const int DefaultPort = 25565;

    public readonly record struct Address(string Host, int Port, bool HasExplicitPort);

    public static Address Parse(string? input)
    {
        var text = (input ?? string.Empty).Trim();

        if (text.StartsWith("minecraft://", StringComparison.OrdinalIgnoreCase))
        {
            text = text["minecraft://".Length..];
        }

        if (text.Length == 0)
        {
            return new Address(string.Empty, DefaultPort, false);
        }

        // IPv6 literal: "[::1]" or "[::1]:25566"
        if (text[0] == '[')
        {
            var end = text.IndexOf(']');
            if (end > 0)
            {
                var host = text[1..end];
                var rest = text[(end + 1)..];
                if (rest.StartsWith(':') && int.TryParse(rest[1..], out var ipv6Port) && IsValidPort(ipv6Port))
                {
                    return new Address(host, ipv6Port, true);
                }

                return new Address(host, DefaultPort, false);
            }
        }

        // A single colon means "host:port"; more than one is a bare IPv6 literal.
        var colonCount = text.Count(static c => c == ':');
        if (colonCount == 1)
        {
            var separator = text.LastIndexOf(':');
            var host = text[..separator];
            var portText = text[(separator + 1)..];
            if (IsValidPort(portText) && int.TryParse(portText, out var port))
            {
                return new Address(host, port, true);
            }

            return new Address(text, DefaultPort, false);
        }

        return new Address(text, DefaultPort, false);
    }

    /// <summary>
    /// Like <see cref="Parse(string?)"/> but falls back to the given default port
    /// (25565 for Java, 19132 for Bedrock) instead of always using 25565.
    /// </summary>
    public static Address Parse(string? input, int defaultPort)
    {
        var text = (input ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            return new Address(string.Empty, defaultPort, false);
        }

        var parsed = Parse(text);
        return parsed.HasExplicitPort ? parsed : new Address(parsed.Host, defaultPort, false);
    }

    public static bool IsValidPort(string text) =>
        int.TryParse(text, out var port) && IsValidPort(port);

    public static bool IsValidPort(int port) => port is > 0 and <= 65535;

    /// <summary>Renders a host/port pair the way users expect to read it.</summary>
    public static string Format(string host, int port)
    {
        if (port == DefaultPort)
        {
            return host;
        }

        return host.Contains(':') ? $"[{host}]:{port}" : $"{host}:{port}";
    }
}
