using System.Text;

namespace MotdViewer.Core.Chat;

/// <summary>
/// A parsed chat component tree flattened into styled runs.
/// </summary>
public sealed class ChatText
{
    public static readonly ChatText Empty = new([]);

    public ChatText(IEnumerable<ChatSpan> spans)
    {
        var builder = new List<ChatSpan>();
        foreach (var span in spans)
        {
            if (span.Text.Length == 0)
            {
                continue;
            }

            if (builder.Count > 0 && builder[^1].Style == span.Style)
            {
                builder[^1] = builder[^1] with { Text = builder[^1].Text + span.Text };
            }
            else
            {
                builder.Add(span);
            }
        }

        Spans = builder;
        PlainText = string.Concat(builder.Select(static s => s.Text));
    }

    public IReadOnlyList<ChatSpan> Spans { get; }

    /// <summary>The rendered characters, with formatting codes removed.</summary>
    public string PlainText { get; }

    public bool IsEmpty => Spans.Count == 0;

    /// <summary>Splits the text on '\n', keeping styles intact per line.</summary>
    public IReadOnlyList<IReadOnlyList<ChatSpan>> SplitLines()
    {
        var lines = new List<IReadOnlyList<ChatSpan>>();
        var current = new List<ChatSpan>();

        foreach (var span in Spans)
        {
            var start = 0;
            for (var i = 0; i < span.Text.Length; i++)
            {
                if (span.Text[i] != '\n')
                {
                    continue;
                }

                if (i > start)
                {
                    current.Add(span with { Text = span.Text[start..i] });
                }

                lines.Add(current);
                current = [];
                start = i + 1;
            }

            if (start < span.Text.Length)
            {
                current.Add(span with { Text = span.Text[start..] });
            }
        }

        lines.Add(current);
        return lines;
    }

    /// <summary>Re-serializes to a §-coded string; convenient for logs and debugging.</summary>
    public string ToLegacyString()
    {
        var builder = new StringBuilder();
        foreach (var span in Spans)
        {
            if (span.Style.Obfuscated) builder.Append("§k");
            if (span.Style.Bold) builder.Append("§l");
            if (span.Style.Strikethrough) builder.Append("§m");
            if (span.Style.Underline) builder.Append("§n");
            if (span.Style.Italic) builder.Append("§o");

            var legacyIndex = Array.IndexOf(ChatColor.LegacyPalette, span.Style.Color);
            if (legacyIndex >= 0)
            {
                builder.Append('§').Append("0123456789abcdef"[legacyIndex]);
            }
            else
            {
                var hex = span.Style.Color.Hex;
                builder.Append("§#").Append(hex.AsSpan(1));
            }

            builder.Append(span.Text);
        }

        return builder.ToString();
    }

    public override string ToString() => PlainText;
}
