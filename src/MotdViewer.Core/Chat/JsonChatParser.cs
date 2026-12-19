using System.Text;
using System.Text.Json;

namespace MotdViewer.Core.Chat;

/// <summary>
/// Renders Minecraft JSON chat components ("description", "players.sample[].name",
/// kick reasons, …) into styled runs.
///
/// Handles inheritance of color and format flags through "extra"/"with", booleans
/// that explicitly disable an inherited flag, "§" legacy codes embedded in text
/// values, and "translate" components with positional substitution.
/// </summary>
public static class JsonChatParser
{
    /// <summary>
    /// Templates for the handful of vanilla translation keys that show up in server
    /// status payloads. Anything else falls back to the key's last segment.
    /// </summary>
    private static readonly Dictionary<string, string> KnownTranslations = new(StringComparer.Ordinal)
    {
        ["multiplayer.status.old"] = "%s",
        ["multiplayer.status.ping"] = "%sms",
        ["multiplayer.status.pinging"] = "Pinging...",
        ["multiplayer.status.cannot_connect"] = "无法连接服务器",
        ["multiplayer.status.cannot_resolve"] = "无法解析服务器地址",
        ["multiplayer.status.no_connection"] = "无连接",
        ["multiplayer.status.unknown"] = "未知状态",
        ["multiplayer.status.request_handled"] = "已处理状态请求",
        ["multiplayer.status.encrypting"] = "正在加密...",
        ["multiplayer.status.authenticating"] = "正在验证...",
        ["multiplayer.status.negotiating_transfer"] = "正在协商转移...",
        ["multiplayer.disconnect.outdated_client"] = "客户端版本过旧",
        ["multiplayer.disconnect.outdated_server"] = "服务器版本过旧",
        ["multiplayer.disconnect.server_full"] = "服务器已满",
    };

    /// <summary>
    /// True (default) to honour "§" codes found inside JSON text values. Servers
    /// commonly smuggle legacy codes into "text" and players expect them to render.
    /// </summary>
    public static bool ParseLegacyInsideText { get; set; } = true;

    public static ChatText Parse(JsonElement element, ChatStyle? baseStyle = null)
    {
        var spans = new List<ChatSpan>();
        var style = baseStyle ?? ChatStyle.Default;
        Append(element, style, spans, depth: 0);
        return new ChatText(spans);
    }

    public static ChatText Parse(string? json, ChatStyle? baseStyle = null)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return ChatText.Empty;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            return Parse(document.RootElement, baseStyle);
        }
        catch (JsonException)
        {
            // Not JSON at all: treat the whole payload as legacy text.
            return LegacyChatParser.Parse(json, baseStyle);
        }
    }

    /// <summary>
    /// Parses a "description" that may be a JSON string, object, or array.
    /// Falls back to legacy parsing when the payload is not valid JSON.
    /// </summary>
    public static ChatText ParseDescription(JsonElement element)
    {
        return element.ValueKind switch
        {
            JsonValueKind.String => ParsePlainString(element.GetString()),
            JsonValueKind.Undefined or JsonValueKind.Null => ChatText.Empty,
            _ => Parse(element),
        };
    }

    private static ChatText ParsePlainString(string? text)
    {
        var spans = new List<ChatSpan>();
        AppendText(text, ChatStyle.Default, spans);
        return new ChatText(spans);
    }

    private static void Append(JsonElement element, ChatStyle style, List<ChatSpan> spans, int depth)
    {
        // Guard against maliciously deep component trees.
        if (depth > 64)
        {
            return;
        }

        switch (element.ValueKind)
        {
            case JsonValueKind.String:
                AppendText(element.GetString(), style, spans);
                return;

            case JsonValueKind.Array:
                foreach (var child in element.EnumerateArray())
                {
                    Append(child, style, spans, depth + 1);
                }

                return;

            case JsonValueKind.Object:
                break;

            default:
                return;
        }

        var childStyle = ResolveStyle(element, style);

        // "text" and "translate" are mutually exclusive in practice; render whichever exists.
        var hasText = false;
        if (element.TryGetProperty("text", out var textProperty))
        {
            hasText = true;
            if (textProperty.ValueKind == JsonValueKind.String)
            {
                AppendText(textProperty.GetString(), childStyle, spans);
            }
            else if (textProperty.ValueKind is JsonValueKind.Array or JsonValueKind.Object)
            {
                Append(textProperty, childStyle, spans, depth + 1);
            }
        }

        if (element.TryGetProperty("translate", out var translateProperty) &&
            translateProperty.ValueKind == JsonValueKind.String)
        {
            hasText = true;
            AppendTranslated(translateProperty.GetString(), element, childStyle, spans, depth);
        }

        if (!hasText && element.TryGetProperty("keybind", out var keybindProperty) &&
            keybindProperty.ValueKind == JsonValueKind.String)
        {
            AppendText(keybindProperty.GetString(), childStyle, spans);
        }

        if (element.TryGetProperty("extra", out var extraProperty) &&
            extraProperty.ValueKind == JsonValueKind.Array)
        {
            foreach (var child in extraProperty.EnumerateArray())
            {
                Append(child, childStyle, spans, depth + 1);
            }
        }
    }

    private static void AppendTranslated(
        string? key,
        JsonElement component,
        ChatStyle style,
        List<ChatSpan> spans,
        int depth)
    {
        if (string.IsNullOrEmpty(key))
        {
            return;
        }

        var arguments = new List<ChatText>();
        if (component.TryGetProperty("with", out var withProperty) && withProperty.ValueKind == JsonValueKind.Array)
        {
            foreach (var argument in withProperty.EnumerateArray())
            {
                var argumentSpans = new List<ChatSpan>();
                Append(argument, style, argumentSpans, depth + 1);
                arguments.Add(new ChatText(argumentSpans));
            }
        }

        var template = KnownTranslations.TryGetValue(key, out var known) ? known : key;

        if (arguments.Count == 0)
        {
            // Nothing to substitute: surface a readable form instead of a raw key.
            AppendText(HumanizeTranslationKey(template), style, spans);
            return;
        }

        // Substitute %s / %1$s placeholders in order, keeping argument styling.
        var cursor = 0;
        var argumentIndex = 0;
        var plain = new StringBuilder();

        while (cursor < template.Length)
        {
            if (template[cursor] == '%' && argumentIndex < arguments.Count)
            {
                if (cursor + 1 < template.Length && template[cursor + 1] == 's')
                {
                    AppendText(plain.ToString(), style, spans);
                    plain.Clear();
                    spans.AddRange(arguments[argumentIndex].Spans);
                    argumentIndex++;
                    cursor += 2;
                    continue;
                }

                if (cursor + 1 < template.Length && char.IsDigit(template[cursor + 1]))
                {
                    var digitEnd = cursor + 1;
                    while (digitEnd < template.Length && char.IsDigit(template[digitEnd]))
                    {
                        digitEnd++;
                    }

                    if (digitEnd + 1 < template.Length && template[digitEnd] == '$' && template[digitEnd + 1] == 's' &&
                        int.TryParse(template.AsSpan(cursor + 1, digitEnd - cursor - 1), out var position) &&
                        position >= 1 && position <= arguments.Count)
                    {
                        AppendText(plain.ToString(), style, spans);
                        plain.Clear();
                        spans.AddRange(arguments[position - 1].Spans);
                        cursor = digitEnd + 2;
                        continue;
                    }
                }
            }

            plain.Append(template[cursor]);
            cursor++;
        }

        AppendText(plain.ToString(), style, spans);
    }

    /// <summary>
    /// Turns a translation key such as "multiplayer.status.old" into "status.old".
    /// </summary>
    private static string HumanizeTranslationKey(string key)
    {
        var lastDot = key.LastIndexOf('.');
        return lastDot >= 0 && lastDot + 1 < key.Length ? key[(lastDot + 1)..] : key;
    }

    private static ChatStyle ResolveStyle(JsonElement component, ChatStyle inherited)
    {
        var style = inherited;

        if (component.TryGetProperty("color", out var colorProperty) &&
            colorProperty.ValueKind == JsonValueKind.String &&
            ChatColor.TryParse(colorProperty.GetString(), out var color))
        {
            style = style.WithColor(color);
        }

        style = ApplyFlag(component, "bold", ChatFormatting.Bold, style);
        style = ApplyFlag(component, "italic", ChatFormatting.Italic, style);
        style = ApplyFlag(component, "underlined", ChatFormatting.Underline, style);
        style = ApplyFlag(component, "strikethrough", ChatFormatting.Strikethrough, style);
        style = ApplyFlag(component, "obfuscated", ChatFormatting.Obfuscated, style);

        return style;
    }

    private static ChatStyle ApplyFlag(JsonElement component, string name, ChatFormatting format, ChatStyle style)
    {
        if (!component.TryGetProperty(name, out var flag) && name == "underlined")
        {
            // Some serializers emit "underline".
            component.TryGetProperty("underline", out flag);
        }

        return flag.ValueKind switch
        {
            JsonValueKind.True => style.WithFormat(format, true),
            JsonValueKind.False => style.WithFormat(format, false),
            _ => style,
        };
    }

    private static void AppendText(string? text, ChatStyle style, List<ChatSpan> spans)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        if (ParseLegacyInsideText && text.Contains('§'))
        {
            // Legacy codes inherit the component's own color/formats as their base.
            spans.AddRange(LegacyChatParser.Parse(text, style).Spans);
            return;
        }

        spans.Add(new ChatSpan(text, style));
    }

}
