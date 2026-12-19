namespace MotdViewer.Core.Chat;

/// <summary>
/// Resolved visual style of a run of Minecraft chat text.
/// </summary>
public readonly record struct ChatStyle
{
    public ChatColor Color { get; init; }

    public bool Bold { get; init; }

    public bool Italic { get; init; }

    public bool Underline { get; init; }

    public bool Strikethrough { get; init; }

    /// <summary>§k / "obfuscated": the client renders randomized characters.</summary>
    public bool Obfuscated { get; init; }

    public static readonly ChatStyle Default = new() { Color = ChatColor.White };

    public bool HasAnyFormat => Bold || Italic || Underline || Strikethrough || Obfuscated;

    public ChatStyle WithColor(ChatColor color) => this with { Color = color };

    public ChatStyle WithFormat(ChatFormatting format, bool enabled)
    {
        return format switch
        {
            ChatFormatting.Bold => this with { Bold = enabled },
            ChatFormatting.Italic => this with { Italic = enabled },
            ChatFormatting.Underline => this with { Underline = enabled },
            ChatFormatting.Strikethrough => this with { Strikethrough = enabled },
            ChatFormatting.Obfuscated => this with { Obfuscated = enabled },
            _ => this,
        };
    }

    public ChatStyle WithoutFormats() => this with
    {
        Bold = false,
        Italic = false,
        Underline = false,
        Strikethrough = false,
        Obfuscated = false,
    };

    /// <summary>One-character legacy representation, e.g. "§c" or "§l".</summary>
    public string FormattingCodes
    {
        get
        {
            var text = string.Empty;
            if (Obfuscated) text += "k";
            if (Bold) text += "l";
            if (Strikethrough) text += "m";
            if (Underline) text += "n";
            if (Italic) text += "o";
            return text;
        }
    }
}

public enum ChatFormatting
{
    Bold,
    Italic,
    Underline,
    Strikethrough,
    Obfuscated,
}
