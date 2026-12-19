using System.Text;

namespace MotdViewer.Core.Chat;

/// <summary>
/// Parses "§"-prefixed legacy formatting text, as used by every Minecraft version.
///
/// Supported: §0-§f colors, §k-§o formats, §r reset, BungeeCord hex
/// (§x§R§R§G§G§B§B), and the "&#RRGGBB" / "§#RRGGBB" spellings that plugins emit.
/// </summary>
public static class LegacyChatParser
{
    private const char SectionSign = '§';

    public static ChatText Parse(string? text, ChatStyle? baseStyle = null)
    {
        if (string.IsNullOrEmpty(text))
        {
            return ChatText.Empty;
        }

        var style = baseStyle ?? ChatStyle.Default;
        var spans = new List<ChatSpan>();
        var buffer = new StringBuilder();
        var index = 0;

        void Flush()
        {
            if (buffer.Length > 0)
            {
                spans.Add(new ChatSpan(buffer.ToString(), style));
                buffer.Clear();
            }
        }

        while (index < text.Length)
        {
            var current = text[index];

            // "&#RRGGBB" - common plugin shorthand outside of § codes.
            if (current == '&' && index + 7 < text.Length && text[index + 1] == '#' &&
                ChatColor.TryParseHex(text.AsSpan(index + 1, 7), out var ampColor))
            {
                Flush();
                style = style.WithoutFormats().WithColor(ampColor);
                index += 8;
                continue;
            }

            if (current != SectionSign || index + 1 >= text.Length)
            {
                buffer.Append(current);
                index++;
                continue;
            }

            var code = char.ToLowerInvariant(text[index + 1]);

            // §x§R§R§G§G§B§B (BungeeCord hex)
            if (code == 'x' && TryReadBungeeHex(text, index, out var bungeeColor, out var consumed))
            {
                Flush();
                style = style.WithoutFormats().WithColor(bungeeColor);
                index += consumed;
                continue;
            }

            // §#RRGGBB
            if (code == '#' && index + 7 < text.Length &&
                ChatColor.TryParseHex(text.AsSpan(index + 1, 7), out var hashColor))
            {
                Flush();
                style = style.WithoutFormats().WithColor(hashColor);
                index += 8;
                continue;
            }

            if (ChatColor.TryGetLegacyIndex(code, out var colorIndex))
            {
                // A color code clears every format flag, matching the vanilla client.
                Flush();
                style = style.WithoutFormats().WithColor(ChatColor.LegacyPalette[colorIndex]);
                index += 2;
                continue;
            }

            switch (code)
            {
                case 'k':
                    Flush();
                    style = style with { Obfuscated = true };
                    index += 2;
                    continue;
                case 'l':
                    Flush();
                    style = style with { Bold = true };
                    index += 2;
                    continue;
                case 'm':
                    Flush();
                    style = style with { Strikethrough = true };
                    index += 2;
                    continue;
                case 'n':
                    Flush();
                    style = style with { Underline = true };
                    index += 2;
                    continue;
                case 'o':
                    Flush();
                    style = style with { Italic = true };
                    index += 2;
                    continue;
                case 'r':
                    Flush();
                    style = ChatStyle.Default;
                    index += 2;
                    continue;
                default:
                    // Unknown code (e.g. §z): drop the marker, keep the character.
                    buffer.Append(text[index]);
                    index++;
                    continue;
            }
        }

        Flush();
        return new ChatText(spans);
    }

    private static bool TryReadBungeeHex(string text, int start, out ChatColor color, out int consumed)
    {
        color = default;
        consumed = 0;

        // §x plus 6 × "§H" needs 14 characters.
        if (start + 14 > text.Length)
        {
            return false;
        }

        Span<char> digits = stackalloc char[6];
        // Skip the leading "§x".
        var position = start + 2;
        if (position > text.Length)
        {
            return false;
        }

        for (var i = 0; i < 6; i++)
        {
            if (position + 1 >= text.Length || text[position] != SectionSign)
            {
                return false;
            }

            var digit = char.ToLowerInvariant(text[position + 1]);
            if (!Uri.IsHexDigit(digit))
            {
                return false;
            }

            digits[i] = digit;
            position += 2;
        }

        if (!ChatColor.TryParseHex(digits, out color))
        {
            return false;
        }

        // start is at '§', +1 is 'x', so 2 for the '§x' plus 12 for the six '§H'.
        consumed = 14;
        return true;
    }

    /// <summary>
    /// Removes every formatting code, leaving only the visible characters.
    /// </summary>
    public static string StripFormatting(string? text)
    {
        return string.IsNullOrEmpty(text) ? string.Empty : Parse(text).PlainText;
    }
}
