using System.Text.Json;
using MotdViewer.Core.Chat;

namespace MotdViewer.Core.Protocol;

/// <summary>
/// The status JSON a server returns during a Server List Ping.
/// </summary>
public sealed class ServerStatus
{
    public ServerEdition Edition { get; init; } = ServerEdition.Java;

    public ChatText Description { get; init; } = ChatText.Empty;

    /// <summary>Bedrock's second MOTD line ("sub-motd").</summary>
    public ChatText? SecondaryMotd { get; init; }

    /// <summary>The uncompiled description JSON exactly as the server sent it.</summary>
    public string DescriptionJson { get; init; } = string.Empty;

    public string? VersionName { get; init; }

    public int Protocol { get; init; }

    public int MaxPlayers { get; init; }

    public int OnlinePlayers { get; init; }

    /// <summary>Base64 PNG data URI from "favicon", if present.</summary>
    public string? Favicon { get; init; }

    public IReadOnlyList<PlayerSample> Sample { get; init; } = [];

    public bool HasModInfo { get; init; }

    public string? ModLoaderName { get; init; }

    public IReadOnlyList<ModInfo> Mods { get; init; } = [];

    public string? EnforcesSecureChat { get; init; }

    /// <summary>Bedrock only: the advertised game mode.</summary>
    public string? GameMode { get; init; }

    /// <summary>Bedrock only: the server GUID from the pong.</summary>
    public string? ServerGuid { get; init; }

    public JsonElement Raw { get; init; }

    /// <summary>
    /// Builds a status from the raw JSON payload.
    /// </summary>
    public static ServerStatus Parse(JsonElement root)
    {
        var description = root.TryGetProperty("description", out var descriptionElement)
            ? JsonChatParser.ParseDescription(descriptionElement)
            : ChatText.Empty;

        var descriptionJson = root.TryGetProperty("description", out var rawDescription)
            ? rawDescription.GetRawText()
            : string.Empty;

        string? versionName = null;
        var protocol = 0;
        if (root.TryGetProperty("version", out var version) && version.ValueKind == JsonValueKind.Object)
        {
            if (version.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String)
            {
                versionName = name.GetString();
            }

            if (version.TryGetProperty("protocol", out var protocolElement) &&
                protocolElement.ValueKind == JsonValueKind.Number)
            {
                protocol = protocolElement.GetInt32();
            }
        }

        var maxPlayers = 0;
        var onlinePlayers = 0;
        var sample = new List<PlayerSample>();
        var hasModInfo = false;
        string? modLoaderName = null;
        var mods = new List<ModInfo>();

        if (root.TryGetProperty("players", out var players) && players.ValueKind == JsonValueKind.Object)
        {
            if (players.TryGetProperty("max", out var max) && max.ValueKind == JsonValueKind.Number)
            {
                maxPlayers = max.GetInt32();
            }

            if (players.TryGetProperty("online", out var online) && online.ValueKind == JsonValueKind.Number)
            {
                onlinePlayers = online.GetInt32();
            }

            if (players.TryGetProperty("sample", out var sampleElement) &&
                sampleElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var entry in sampleElement.EnumerateArray())
                {
                    var entryName = entry.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String
                        ? n.GetString() ?? string.Empty
                        : string.Empty;
                    var entryId = entry.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String
                        ? id.GetString()
                        : null;
                    sample.Add(new PlayerSample(entryName, entryId));
                }
            }
        }

        // Forge / NeoForge put their mod list here; some servers also report "fmlNetworkVersion".
        if (root.TryGetProperty("forgeData", out var forgeData) && forgeData.ValueKind == JsonValueKind.Object)
        {
            hasModInfo = true;
            modLoaderName = "Forge";

            if (forgeData.TryGetProperty("mods", out var modEntries) &&
                modEntries.ValueKind == JsonValueKind.Array)
            {
                foreach (var mod in modEntries.EnumerateArray())
                {
                    var modId = mod.TryGetProperty("modId", out var modIdElement) && modIdElement.ValueKind == JsonValueKind.String
                        ? modIdElement.GetString() ?? string.Empty
                        : string.Empty;
                    var modVersion = mod.TryGetProperty("modmarker", out var marker) && marker.ValueKind == JsonValueKind.String
                        ? marker.GetString() ?? string.Empty
                        : string.Empty;
                    mods.Add(new ModInfo(modId, modVersion));
                }
            }
        }

        if (root.TryGetProperty("modinfo", out var modInfo) && modInfo.ValueKind == JsonValueKind.Object)
        {
            hasModInfo = true;
            modLoaderName ??= "Forge";

            if (modInfo.TryGetProperty("type", out var modType) && modType.ValueKind == JsonValueKind.String)
            {
                modLoaderName = modType.GetString() ?? modLoaderName;
            }

            if (modInfo.TryGetProperty("modList", out var modList) &&
                modList.ValueKind == JsonValueKind.Array)
            {
                foreach (var mod in modList.EnumerateArray())
                {
                    var modId = mod.TryGetProperty("modid", out var modIdElement) && modIdElement.ValueKind == JsonValueKind.String
                        ? modIdElement.GetString() ?? string.Empty
                        : string.Empty;
                    var modVersion = mod.TryGetProperty("version", out var versionElement) && versionElement.ValueKind == JsonValueKind.String
                        ? versionElement.GetString() ?? string.Empty
                        : string.Empty;
                    mods.Add(new ModInfo(modId, modVersion));
                }
            }
        }

        string? favicon = null;
        if (root.TryGetProperty("favicon", out var faviconElement) && faviconElement.ValueKind == JsonValueKind.String)
        {
            favicon = faviconElement.GetString();
        }

        string? secureChat = null;
        if (root.TryGetProperty("enforcesSecureChat", out var secureElement) &&
            secureElement.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            secureChat = secureElement.GetBoolean() ? "是" : "否";
        }

        return new ServerStatus
        {
            Description = description,
            DescriptionJson = descriptionJson,
            VersionName = versionName,
            Protocol = protocol,
            MaxPlayers = maxPlayers,
            OnlinePlayers = onlinePlayers,
            Sample = sample,
            Favicon = favicon,
            HasModInfo = hasModInfo,
            ModLoaderName = modLoaderName,
            Mods = mods,
            EnforcesSecureChat = secureChat,
            Raw = root.Clone(),
        };
    }
}

public readonly record struct PlayerSample(string Name, string? Id)
{
    public string Initial => string.IsNullOrEmpty(Name) ? "?" : Name[..1].ToUpperInvariant();
}

public readonly record struct ModInfo(string Id, string Version)
{
    public string Display => string.IsNullOrEmpty(Version) ? Id : $"{Id} {Version}";
}
