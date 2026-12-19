using MotdViewer.Core.Protocol;
using Xunit;

namespace MotdViewer.Core.Tests;

public class AddressParserTests
{
    [Theory]
    [InlineData("example.com", "example.com", 25565)]
    [InlineData("example.com:25566", "example.com", 25566)]
    [InlineData("  example.com  ", "example.com", 25565)]
    [InlineData("minecraft://example.com", "example.com", 25565)]
    [InlineData("[::1]:25567", "::1", 25567)]
    [InlineData("[::1]", "::1", 25565)]
    [InlineData("::1", "::1", 25565)]
    public void ParsesAddresses(string input, string host, int port)
    {
        var parsed = AddressParser.Parse(input);

        Assert.Equal(host, parsed.Host);
        Assert.Equal(port, parsed.Port);
    }

    [Fact]
    public void MarksExplicitPort()
    {
        Assert.False(AddressParser.Parse("example.com").HasExplicitPort);
        Assert.True(AddressParser.Parse("example.com:25566").HasExplicitPort);
    }

    [Fact]
    public void InvalidPortFallsBackToDefault()
    {
        var parsed = AddressParser.Parse("example.com:99999");
        Assert.Equal(25565, parsed.Port);
    }

    [Fact]
    public void FormatsForDisplay()
    {
        Assert.Equal("example.com", AddressParser.Format("example.com", 25565));
        Assert.Equal("example.com:25566", AddressParser.Format("example.com", 25566));
        Assert.Equal("[::1]:25566", AddressParser.Format("::1", 25566));
    }
}

public class VarIntTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(127)]
    [InlineData(128)]
    [InlineData(25565)]
    [InlineData(int.MaxValue)]
    [InlineData(-1)]
    public void RoundTrips(int value)
    {
        var bytes = VarInt.GetVarIntBytes(value);
        using var stream = new MemoryStream(bytes);

        Assert.Equal(value, VarInt.ReadVarInt(stream));
        Assert.Equal(bytes.Length, stream.Position);
    }

    [Fact]
    public void EncodesKnownValues()
    {
        Assert.Equal([0x00], VarInt.GetVarIntBytes(0));
        Assert.Equal([0x7F], VarInt.GetVarIntBytes(127));
        Assert.Equal([0x80, 0x01], VarInt.GetVarIntBytes(128));
        Assert.Equal([0xFF, 0xFF, 0xFF, 0xFF, 0x0F], VarInt.GetVarIntBytes(-1));
    }

    [Fact]
    public void RejectsOverlongVarInt()
    {
        using var stream = new MemoryStream([0x80, 0x80, 0x80, 0x80, 0x80, 0x80]);
        Assert.Throws<InvalidDataException>(() => VarInt.ReadVarInt(stream));
    }
}
