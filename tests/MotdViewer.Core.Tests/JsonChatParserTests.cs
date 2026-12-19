using MotdViewer.Core.Chat;
using Xunit;

namespace MotdViewer.Core.Tests;

public class JsonChatParserTests
{
    [Fact]
    public void ParsesSimpleTextComponent()
    {
        var text = JsonChatParser.Parse("""{"text":"Hello","color":"gold"}""");

        Assert.Equal("Hello", text.PlainText);
        Assert.Equal(ChatColor.LegacyPalette[6], text.Spans[0].Style.Color);
    }

    [Fact]
    public void InheritsParentStyleIntoExtra()
    {
        var text = JsonChatParser.Parse(
            """{"text":"Parent","color":"red","bold":true,"extra":[{"text":"Child"}]}""");

        Assert.Equal("ParentChild", text.PlainText);
        // Identical styles are merged into one run, which is what the renderer wants.
        var span = Assert.Single(text.Spans);
        Assert.Equal(ChatColor.LegacyPalette[12], span.Style.Color);
        Assert.True(span.Style.Bold);
    }

    [Fact]
    public void ChildOverridesInheritedColor()
    {
        var text = JsonChatParser.Parse(
            """{"text":"Parent","color":"red","bold":true,"extra":[{"text":"Child","color":"blue"}]}""");

        Assert.Equal(2, text.Spans.Count);
        Assert.Equal(ChatColor.LegacyPalette[9], text.Spans[1].Style.Color);
        Assert.True(text.Spans[1].Style.Bold);
    }

    [Fact]
    public void ExplicitFalseDisablesInheritedFormat()
    {
        var text = JsonChatParser.Parse(
            """{"text":"A","bold":true,"extra":[{"text":"B","bold":false}]}""");

        Assert.True(text.Spans[0].Style.Bold);
        Assert.False(text.Spans[1].Style.Bold);
    }

    [Fact]
    public void LaterFormatDoesNotClearColor()
    {
        var text = JsonChatParser.Parse(
            """{"text":"A","color":"aqua","extra":[{"text":"B","italic":true}]}""");

        Assert.Equal(ChatColor.LegacyPalette[11], text.Spans[1].Style.Color);
        Assert.True(text.Spans[1].Style.Italic);
    }

    [Fact]
    public void RendersLegacyCodesInsideJsonText()
    {
        var text = JsonChatParser.Parse("""{"text":"§aGreen §lBold"}""");

        Assert.Equal("Green Bold", text.PlainText);
        Assert.Equal(ChatColor.LegacyPalette[10], text.Spans[0].Style.Color);
        Assert.True(text.Spans[1].Style.Bold);
    }

    [Fact]
    public void LegacyCodesInheritJsonColorAsBase()
    {
        // § alone must keep the JSON color; only an explicit color code replaces it.
        var text = JsonChatParser.Parse("""{"text":"§lBold","color":"blue"}""");

        Assert.Equal(ChatColor.LegacyPalette[9], text.Spans[0].Style.Color);
        Assert.True(text.Spans[0].Style.Bold);
    }

    [Fact]
    public void ParsesHexColor()
    {
        var text = JsonChatParser.Parse("""{"text":"H","color":"#123456"}""");

        Assert.Equal(new ChatColor(0x12, 0x34, 0x56), text.Spans[0].Style.Color);
    }

    [Fact]
    public void ParsesArrayOfComponents()
    {
        var text = JsonChatParser.Parse("""[{"text":"A","color":"red"},{"text":"B","color":"blue"}]""");

        Assert.Equal("AB", text.PlainText);
        Assert.Equal(2, text.Spans.Count);
    }

    [Fact]
    public void ParsesPlainStringPayloadAsLegacyText()
    {
        var text = JsonChatParser.Parse("§aJust text");

        Assert.Equal("Just text", text.PlainText);
        Assert.Equal(ChatColor.LegacyPalette[10], text.Spans[0].Style.Color);
    }

    [Fact]
    public void ParsesTranslationWithArguments()
    {
        var text = JsonChatParser.Parse(
            """{"translate":"multiplayer.status.old","with":[{"text":"1.20.1","color":"green"}]}""");

        Assert.Equal("1.20.1", text.PlainText);
        Assert.Equal(ChatColor.LegacyPalette[10], text.Spans[0].Style.Color);
    }

    [Fact]
    public void ParsesIndexedTranslationArguments()
    {
        var text = JsonChatParser.Parse(
            """{"translate":"%2$s of %1$s","with":[{"text":"ten"},{"text":"three"}]}""");

        Assert.Equal("three of ten", text.PlainText);
    }

    [Fact]
    public void DescriptionStringUsesLegacyParsing()
    {
        using var document = System.Text.Json.JsonDocument.Parse("\"§c§lRed Line\"");
        var text = JsonChatParser.ParseDescription(document.RootElement);

        Assert.Equal("Red Line", text.PlainText);
        Assert.True(text.Spans[0].Style.Bold);
    }

    [Fact]
    public void DeepNestingIsBounded()
    {
        var json = """{"text":"x","extra":[""" + string.Join(",", Enumerable.Repeat("""{"text":"y"}""", 100)) + "]}";
        var text = JsonChatParser.Parse(json);

        Assert.False(text.IsEmpty);
    }
}
