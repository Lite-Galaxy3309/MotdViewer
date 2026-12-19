using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using MotdViewer.Core.Chat;
using MotdViewer.Core.Protocol;
using Xunit;

namespace MotdViewer.Core.Tests;

/// <summary>
/// A fake RakNet server: answers unconnected pings with a crafted pong.
/// </summary>
internal sealed class FakeBedrockServer : IDisposable
{
    private readonly UdpClient _listener;
    private readonly CancellationTokenSource _cts = new();

    public FakeBedrockServer(string advertisement)
    {
        _listener = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        Port = ((IPEndPoint)_listener.Client.LocalEndPoint!).Port;
        _ = LoopAsync(advertisement, _cts.Token);
    }

    public int Port { get; }

    private async Task LoopAsync(string advertisement, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            UdpReceiveResult received;
            try
            {
                received = await _listener.ReceiveAsync(token);
            }
            catch
            {
                return;
            }

            try
            {
                var pong = BuildPong(advertisement);
                await _listener.SendAsync(pong, pong.Length, received.RemoteEndPoint);
            }
            catch
            {
                // Fake server: failures surface as client-side assertions.
            }
        }
    }

    private static byte[] BuildPong(string advertisement)
    {
        var payload = Encoding.UTF8.GetBytes(advertisement);
        // 0x1C + 8 (ping time) + 8 (server guid) + 16 (magic) + 2 (length) + payload
        var packet = new byte[35 + payload.Length];
        packet[0] = 0x1C;
        BinaryPrimitives.WriteInt64BigEndian(packet.AsSpan(1), 12345);
        BinaryPrimitives.WriteInt64BigEndian(packet.AsSpan(9), 995533000000000000);
        new byte[]
        {
            0x00, 0xFF, 0xFF, 0x00, 0xFE, 0xFE, 0xFE, 0xFE,
            0xFD, 0xFD, 0xFD, 0xFD, 0x12, 0x34, 0x56, 0x78,
        }.CopyTo(packet, 17);
        BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(33), (ushort)payload.Length);
        payload.CopyTo(packet, 35);
        return packet;
    }

    public void Dispose()
    {
        _cts.Cancel();
        _listener.Dispose();
        _cts.Dispose();
    }
}

public class BedrockStatusParsingTests
{
    [Fact]
    public void ParsesFullAdvertisement()
    {
        const string advert = "MCPE;§aBedrock Server;712;1.21.50;12;100;1409300000000000000;§bSecond line;Survival;1;19132;19133;";

        var status = BedrockPinger.ParseStatusString(advert);

        Assert.Equal(ServerEdition.Bedrock, status.Edition);
        Assert.Equal("1.21.50", status.VersionName);
        Assert.Equal(712, status.Protocol);
        Assert.Equal(12, status.OnlinePlayers);
        Assert.Equal(100, status.MaxPlayers);
        Assert.Equal("Survival", status.GameMode);
        Assert.Equal("1409300000000000000", status.ServerGuid);

        // Both MOTD lines are rendered, with § colors resolved.
        Assert.Equal("Bedrock Server\nSecond line", status.Description.PlainText);
        Assert.Equal(ChatColor.LegacyPalette[10], status.Description.Spans[0].Style.Color);
    }

    [Fact]
    public void HandlesMissingSubMotd()
    {
        var status = BedrockPinger.ParseStatusString("MCPE;Welcome;712;1.21.50;0;10;123;");

        Assert.Equal("Welcome", status.Description.PlainText);
        Assert.True(status.SecondaryMotd!.IsEmpty);
        Assert.Equal(0, status.OnlinePlayers);
        Assert.Null(status.GameMode);
    }

    [Fact]
    public void RejectsTruncatedAdvertisement()
    {
        Assert.Throws<InvalidDataException>(() => BedrockPinger.ParseStatusString("MCPE;Only;712;"));
    }
}

public class BedrockPingerTests
{
    [Fact]
    public async Task PingsFakeBedrockServer()
    {
        const string advert = "MCPE;§eTest Bedrock;712;1.21.50;3;20;42;§7Sub line;Creative;1;19132;19133;";
        using var server = new FakeBedrockServer(advert);

        var pinger = new BedrockPinger();
        var result = await pinger.PingAsync("127.0.0.1", server.Port, new PingOptions { Timeout = TimeSpan.FromSeconds(3) });

        Assert.True(result.Success, result.Error);
        Assert.True(result.IsBedrockPing);
        Assert.Equal(ServerEdition.Bedrock, result.Edition);
        Assert.Equal(20, result.Status!.MaxPlayers);
        Assert.Equal("Creative", result.Status.GameMode);
        Assert.Equal(ChatColor.LegacyPalette[14], result.Status.Description.Spans[0].Style.Color);
    }

    [Fact]
    public async Task ReportsTimeoutWithoutResponse()
    {
        // Bind then release a UDP port so nothing answers.
        int port;
        using (var probe = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
        {
            port = ((IPEndPoint)probe.Client.LocalEndPoint!).Port;
        }

        var result = await new BedrockPinger().PingAsync(
            "127.0.0.1",
            port,
            new PingOptions { Timeout = TimeSpan.FromMilliseconds(700) });

        Assert.False(result.Success);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
    }
}

public class StatusPingerTests
{
    [Fact]
    public void DefaultPortsDifferByEdition()
    {
        Assert.Equal(25565, ServerEditionDefaults.DefaultPort(ServerEdition.Java));
        Assert.Equal(19132, ServerEditionDefaults.DefaultPort(ServerEdition.Bedrock));
    }

    [Fact]
    public void AddressParseHonoursEditionDefault()
    {
        Assert.Equal(19132, AddressParser.Parse("play.example.com", 19132).Port);
        Assert.Equal(25566, AddressParser.Parse("play.example.com:25566", 19132).Port);
        Assert.False(AddressParser.Parse("play.example.com", 19132).HasExplicitPort);
    }

    [Fact]
    public async Task AutoFallsBackToBedrock()
    {
        const string advert = "MCPE;Auto Bedrock;712;1.21.50;1;5;7;sub;Survival;1;19132;19133;";
        using var server = new FakeBedrockServer(advert);

        var pinger = new StatusPinger();
        var result = await pinger.PingAsync(
            "127.0.0.1",
            server.Port,
            ServerEdition.Auto,
            new PingOptions { Timeout = TimeSpan.FromSeconds(2) });

        Assert.True(result.Success, result.Error);
        Assert.Equal(ServerEdition.Bedrock, result.Edition);
    }

    [Fact]
    public async Task ExplicitJavaDoesNotProbeUdp()
    {
        const string advert = "MCPE;Nope;712;1.21.50;1;5;7;sub;Survival;1;19132;19133;";
        using var server = new FakeBedrockServer(advert);

        var result = await new StatusPinger().PingAsync(
            "127.0.0.1",
            server.Port,
            ServerEdition.Java,
            new PingOptions { Timeout = TimeSpan.FromMilliseconds(800), AllowLegacyFallback = false });

        Assert.False(result.Success);
        Assert.Equal(ServerEdition.Java, result.Edition);
    }
}
