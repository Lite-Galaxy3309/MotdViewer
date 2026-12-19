using MotdViewer.Core.Chat;
using Xunit;

namespace MotdViewer.Core.Tests;

public class LegacyChatParserTests
{
    [Fact]
    public void ParsesBasicColorCodes()
    {
        var text = LegacyChatParser.Parse("§aHello §cWorld");

        Assert.Equal("Hello World", text.PlainText);
        Assert.Equal(2, text.Spans.Count);
        Assert.Equal(ChatColor.LegacyPalette[10], text.Spans[0].Style.Color); // green
        Assert.Equal(ChatColor.LegacyPalette[12], text.Spans[1].Style.Color); // red
    }

    [Fact]
    public void ColorCodeClearsFormats()
    {
        var text = LegacyChatParser.Parse("§lBold§aGreen");

        Assert.True(text.Spans[0].Style.Bold);
        Assert.False(text.Spans[1].Style.Bold);
        Assert.Equal(ChatColor.LegacyPalette[10], text.Spans[1].Style.Color);
    }

    [Fact]
    public void ParsesAllFormatFlags()
    {
        var text = LegacyChatParser.Parse("§k§l§m§n§oAll");

        var style = text.Spans[0].Style;
        Assert.True(style.Obfuscated);
        Assert.True(style.Bold);
        Assert.True(style.Strikethrough);
        Assert.True(style.Underline);
        Assert.True(style.Italic);
        Assert.Equal("All", text.Spans[0].Text);
    }

    [Fact]
    public void ResetRestoresDefaults()
    {
        var text = LegacyChatParser.Parse("§c§lRed§rPlain");

        Assert.Equal(ChatColor.White, text.Spans[1].Style.Color);
        Assert.False(text.Spans[1].Style.Bold);
    }

    [Fact]
    public void ParsesBungeeHexSequence()
    {
        var text = LegacyChatParser.Parse("§x§f§f§5§5§f§fNeon");

        Assert.Equal("Neon", text.PlainText);
        Assert.Equal(new ChatColor(0xFF, 0x55, 0xFF), text.Spans[0].Style.Color);
    }

    [Fact]
    public void ParsesHashHexAndAmpersandHex()
    {
        var section = LegacyChatParser.Parse("§#12AB34Hex");
        Assert.Equal(new ChatColor(0x12, 0xAB, 0x34), section.Spans[0].Style.Color);

        var ampersand = LegacyChatParser.Parse("&#AABBCCHex");
        Assert.Equal(new ChatColor(0xAA, 0xBB, 0xCC), ampersand.Spans[0].Style.Color);
    }

    [Fact]
    public void KeepsUnknownCodesVisible()
    {
        var text = LegacyChatParser.Parse("a§zb");

        Assert.Equal("a§zb", text.PlainText);
    }

    [Fact]
    public void HandlesTrailingSectionSign()
    {
        var text = LegacyChatParser.Parse("text§");

        Assert.Equal("text§", text.PlainText);
    }

    [Fact]
    public void SplitsLinesPreservingStyles()
    {
        var text = LegacyChatParser.Parse("§aLine1\n§cLine2");

        var lines = text.SplitLines();
        Assert.Equal(2, lines.Count);
        Assert.Equal("Line1", string.Concat(lines[0].Select(s => s.Text)));
        Assert.Equal("Line2", string.Concat(lines[1].Select(s => s.Text)));
    }

    [Fact]
    public void ToLegacyStringRoundTrips()
    {
        var text = LegacyChatParser.Parse("§l§cBold Red§r normal");

        // "§c" is a color code, so it also clears the earlier §l - exactly like the client.
        Assert.Equal("§cBold Red§f normal", text.ToLegacyString());
    }
}
