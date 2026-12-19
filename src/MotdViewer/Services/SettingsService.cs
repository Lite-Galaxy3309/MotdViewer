using System.Text.Json;
using System.Text.Json.Serialization;
using MotdViewer.Core.Protocol;

namespace MotdViewer.Services;

/// <summary>
/// A single remembered server query.
/// </summary>
public sealed class HistoryEntry
{
    public string Address { get; set; } = string.Empty;

    /// <summary>Port override; null means "use the edition default".</summary>
    public int? Port { get; set; }

    /// <summary>"Java", "Bedrock" or "Auto".</summary>
    public string Edition { get; set; } = "Auto";

    /// <summary>Favourite entries are pinned to the top of the list.</summary>
    public bool IsFavorite { get; set; }

    public DateTimeOffset LastQueried { get; set; } = DateTimeOffset.Now;

    public DateTimeOffset? LastSuccess { get; set; }

    public string? LastMotdPlain { get; set; }

    public int LastOnline { get; set; }

    public int LastMax { get; set; }

    public string? LastVersion { get; set; }

    public bool LastSucceeded { get; set; }

    [JsonIgnore]
    public string LastQueriedDisplay => LastQueried.LocalDateTime.ToString("yyyy-MM-dd HH:mm");

    [JsonIgnore]
    public string PlayerCountDisplay => $"{LastOnline} / {LastMax}";

    [JsonIgnore]
    public string EditionDisplay => Edition switch
    {
        "Bedrock" => "基岩版",
        "Java" => "Java 版",
        _ => "自动",
    };

    [JsonIgnore]
    public string TargetDisplay => Port is int port
        ? $"{Address}:{port}"
        : Address;

    [JsonIgnore]
    public string StatusGlyph => LastSucceeded ? "\uE73E" : "\uEA39";

    [JsonIgnore]
    public string FavoriteGlyph => IsFavorite ? "\uE735" : "\uE734";

    [JsonIgnore]
    public string FavoriteTooltip => IsFavorite ? "取消收藏" : "收藏";

    [JsonIgnore]
    public string MotdPreview
    {
        get
        {
            var text = (LastMotdPlain ?? string.Empty).Replace("\n", " ").Trim();
            if (text.Length == 0)
            {
                return LastSucceeded ? "（无 MOTD）" : "查询失败";
            }

            return text.Length > 90 ? text[..90] + "…" : text;
        }
    }
}

public sealed class AppSettingsData
{
    public int TimeoutSeconds { get; set; } = 6;

    public bool UseSrv { get; set; } = true;

    public bool UseLegacyFallback { get; set; } = true;

    public bool ShowRawJson { get; set; }

    public bool AnimateObfuscated { get; set; } = true;

    public double MotdFontSize { get; set; } = 22;

    public List<HistoryEntry> History { get; set; } = [];
}

/// <summary>
/// Loads and saves the app's JSON settings in %LocalAppData%.
/// </summary>
public sealed class SettingsService
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly string _path;

    public SettingsService()
    {
        var folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MotdViewer");
        Directory.CreateDirectory(folder);
        _path = Path.Combine(folder, "settings.json");
        Current = Load();
    }

    public AppSettingsData Current { get; }

    public string SettingsPath => _path;

    private AppSettingsData Load()
    {
        try
        {
            if (File.Exists(_path))
            {
                var json = File.ReadAllText(_path);
                var data = JsonSerializer.Deserialize<AppSettingsData>(json, SerializerOptions);
                if (data is not null)
                {
                    return data;
                }
            }
        }
        catch
        {
            // A corrupt settings file must never block startup.
        }

        return new AppSettingsData();
    }

    public void Save()
    {
        try
        {
            File.WriteAllText(_path, JsonSerializer.Serialize(Current, SerializerOptions));
        }
        catch
        {
            // Best effort: losing settings is not worth crashing over.
        }
    }

    /// <summary>
    /// Records a query, moves it to the front, and caps the history length.
    /// </summary>
    public void RecordQuery(HistoryEntry query, PingResult result, Action save)
    {
        if (string.IsNullOrWhiteSpace(query.Address))
        {
            return;
        }

        var history = Current.History;
        var existing = history.FirstOrDefault(entry =>
            string.Equals(entry.Address, query.Address, StringComparison.OrdinalIgnoreCase) &&
            entry.Port == query.Port &&
            string.Equals(entry.Edition, query.Edition, StringComparison.OrdinalIgnoreCase));

        if (existing is null)
        {
            existing = query;
            history.Add(existing);
        }

        existing.LastQueried = DateTimeOffset.Now;
        existing.LastSucceeded = result.Success;

        if (result.Success && result.Status is { } status)
        {
            existing.LastSuccess = DateTimeOffset.Now;
            existing.LastMotdPlain = status.Description.PlainText;
            existing.LastOnline = status.OnlinePlayers;
            existing.LastMax = status.MaxPlayers;
            existing.LastVersion = status.VersionName;
        }

        // Favourites first, then most recent.
        var ordered = history
            .OrderByDescending(static entry => entry.IsFavorite)
            .ThenByDescending(static entry => entry.LastQueried)
            .Take(60)
            .ToList();

        history.Clear();
        history.AddRange(ordered);
        save();
    }
}
