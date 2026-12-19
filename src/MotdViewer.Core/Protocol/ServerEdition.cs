namespace MotdViewer.Core.Protocol;

/// <summary>
/// Which Minecraft edition a server speaks.
/// </summary>
public enum ServerEdition
{
    /// <summary>Java Edition: TCP Server List Ping (with legacy fallback).</summary>
    Java,

    /// <summary>Bedrock Edition: RakNet unconnected ping over UDP.</summary>
    Bedrock,

    /// <summary>Try Java first, then Bedrock.</summary>
    Auto,
}

public static class ServerEditionDefaults
{
    public const int JavaPort = 25565;

    public const int BedrockPort = 19132;

    public static int DefaultPort(ServerEdition edition) => edition switch
    {
        ServerEdition.Bedrock => BedrockPort,
        _ => JavaPort,
    };

    public static string DisplayName(ServerEdition edition) => edition switch
    {
        ServerEdition.Bedrock => "基岩版",
        ServerEdition.Auto => "自动检测",
        _ => "Java 版",
    };
}
