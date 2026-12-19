using System.Globalization;

namespace MotdViewer.Core.Chat;

/// <summary>
/// A fully resolved 24-bit RGB color as used by Minecraft chat components.
/// </summary>
public readonly record struct ChatColor(byte R, byte G, byte B)
{
    public string Hex => string.Create(CultureInfo.InvariantCulture, $"#{R:X2}{G:X2}{B:X2}");

    public override string ToString() => Hex;

    public static readonly ChatColor White = new(0xFF, 0xFF, 0xFF);
    public static readonly ChatColor Black = new(0x00, 0x00, 0x00);

    /// <summary>
    /// The sixteen legacy Minecraft colors, indexed exactly like the hex digits in a
    /// legacy formatting code (0-9 then a-f).
    /// </summary>
    public static readonly ChatColor[] LegacyPalette =
    [
        new(0x00, 0x00, 0x00), // 0 black
        new(0x00, 0x00, 0xAA), // 1 dark_blue
        new(0x00, 0xAA, 0x00), // 2 dark_green
        new(0x00, 0xAA, 0xAA), // 3 dark_aqua
        new(0xAA, 0x00, 0x00), // 4 dark_red
        new(0xAA, 0x00, 0xAA), // 5 dark_purple
        new(0xFF, 0xAA, 0x00), // 6 gold
        new(0xAA, 0xAA, 0xAA), // 7 gray
        new(0x55, 0x55, 0x55), // 8 dark_gray
        new(0x55, 0x55, 0xFF), // 9 blue
        new(0x55, 0xFF, 0x55), // a green
        new(0x55, 0xFF, 0xFF), // b aqua
        new(0xFF, 0x55, 0x55), // c red
        new(0xFF, 0x55, 0xFF), // d light_purple
        new(0xFF, 0xFF, 0x55), // e yellow
        new(0xFF, 0xFF, 0xFF), // f white
    ];

    public static readonly string[] LegacyNames =
    [
        "black", "dark_blue", "dark_green", "dark_aqua", "dark_red",
        "dark_purple", "gold", "gray", "dark_gray", "blue",
        "green", "aqua", "red", "light_purple", "yellow", "white",
    ];

    /// <summary>Maps a legacy formatting digit ('0'-'9', 'a'-'f') to a color index.</summary>
    public static bool TryGetLegacyIndex(char code, out int index)
    {
        if (code is >= '0' and <= '9')
        {
            index = code - '0';
            return true;
        }

        if (code is >= 'a' and <= 'f')
        {
            index = code - 'a' + 10;
            return true;
        }

        if (code is >= 'A' and <= 'F')
        {
            index = code - 'A' + 10;
            return true;
        }

        index = -1;
        return false;
    }

    /// <summary>
    /// Parses a JSON chat color name, accepting the 1.16+ spellings and a few legacy aliases.
    /// </summary>
    public static bool TryParseName(string? name, out ChatColor color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        var key = name.Trim().Replace(' ', '_').ToLowerInvariant();
        for (var i = 0; i < LegacyNames.Length; i++)
        {
            if (LegacyNames[i] == key)
            {
                color = LegacyPalette[i];
                return true;
            }
        }

        switch (key)
        {
            // Aliases that plugins and older servers emit.
            case "grey":
                color = LegacyPalette[7];
                return true;
            case "dark_grey":
                color = LegacyPalette[8];
                return true;
            case "purple":
                color = LegacyPalette[5];
                return true;
            case "light_blue":
                color = LegacyPalette[9];
                return true;
            case "cyan":
                color = LegacyPalette[3];
                return true;
            case "magenta":
                color = LegacyPalette[13];
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// Parses "#RRGGBB" or "RRGGBB".
    /// </summary>
    public static bool TryParseHex(string? text, out ChatColor color)
        => TryParseHex(text.AsSpan(), out color);

    public static bool TryParseHex(ReadOnlySpan<char> text, out ChatColor color)
    {
        color = default;
        if (text.IsEmpty)
        {
            return false;
        }

        var value = text;
        if (value.Length > 0 && value[0] == '#')
        {
            value = value[1..];
        }

        if (value.Length != 6)
        {
            return false;
        }

        if (!uint.TryParse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb))
        {
            return false;
        }

        color = new ChatColor((byte)((rgb >> 16) & 0xFF), (byte)((rgb >> 8) & 0xFF), (byte)(rgb & 0xFF));
        return true;
    }

    /// <summary>
    /// Parses either a named color or a hex color.
    /// </summary>
    public static bool TryParse(string? text, out ChatColor color)
    {
        if (text is not null && text.TrimStart().StartsWith('#'))
        {
            return TryParseHex(text, out color);
        }

        if (TryParseName(text, out color))
        {
            return true;
        }

        return TryParseHex(text, out color);
    }
}
