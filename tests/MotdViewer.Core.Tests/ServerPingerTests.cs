using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using MotdViewer.Core.Chat;
using MotdViewer.Core.Protocol;
using Xunit;

namespace MotdViewer.Core.Tests;

/// <summary>
/// A tiny in-process fake Minecraft server used to exercise the real socket path.
/// </summary>
internal sealed class FakeMcpServer : IDisposable
{
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _cts = new();

    public FakeMcpServer(string statusJson)
    {
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = AcceptLoopAsync(statusJson, _cts.Token);
    }

    public int Port { get; }

    private async Task AcceptLoopAsync(string statusJson, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(token);
            }
            catch
            {
                return;
            }

            _ = HandleAsync(client, statusJson, token);
        }
    }

    private static async Task HandleAsync(TcpClient client, string statusJson, CancellationToken token)
    {
        using (client)
        {
            try
            {
                var stream = client.GetStream();

                // Handshake
                await ReadFrameAsync(stream, token);
                // Status request
                await ReadFrameAsync(stream, token);

                var body = new MemoryStream();
                VarInt.WriteVarInt(body, 0x00);
                VarInt.WriteString(body, statusJson);
                await WriteFrameAsync(stream, body.ToArray(), token);

                // Pong
                var ping = await ReadFrameAsync(stream, token);
                using var pong = new MemoryStream();
                VarInt.WriteVarInt(pong, 0x01);
                VarInt.WriteVarLong(pong, 42);
                await WriteFrameAsync(stream, pong.ToArray(), token);

                // Drain a little so the client can read the pong before we close.
                await Task.Delay(50, token);
                stream.Close();
            }
            catch
            {
                // Test server: failures surface as client-side assertions.
            }
        }
    }

    private static async Task<byte[]> ReadFrameAsync(NetworkStream stream, CancellationToken token)
    {
        var length = await ReadVarIntAsync(stream, token);
        var buffer = new byte[length];
        await stream.ReadExactlyAsync(buffer, token);
        return buffer;
    }

    private static async Task<int> ReadVarIntAsync(NetworkStream stream, CancellationToken token)
    {
        var result = 0;
        var position = 0;
        var one = new byte[1];
        while (true)
        {
            await stream.ReadExactlyAsync(one, token);
            result |= (one[0] & 0x7F) << position;
            if ((one[0] & 0x80) == 0)
            {
                return result;
            }

            position += 7;
        }
    }

    private static async Task WriteFrameAsync(NetworkStream stream, byte[] payload, CancellationToken token)
    {
        var header = VarInt.GetVarIntBytes(payload.Length);
        await stream.WriteAsync(header, token);
        await stream.WriteAsync(payload, token);
        await stream.FlushAsync(token);
        await Task.Delay(5, token);
    }

    public void Dispose()
    {
        _cts.Cancel();
        _listener.Stop();
        _cts.Dispose();
    }
}

public class ServerStatusTests
{
    [Fact]
    public void ParsesFullStatusPayload()
    {
        const string json = """
        {
          "version": { "name": "Paper 1.21.1", "protocol": 767 },
          "players": { "max": 100, "online": 12, "sample": [ { "name": "Steve", "id": "8667ba71-b85a-4004-af54-457a9734eed7" } ] },
          "description": { "text": "§6Hello ", "extra": [ { "text": "World", "color": "#ff00ff", "bold": true } ] },
          "favicon": "data:image/png;base64,AAAA",
          "enforcesSecureChat": true
        }
        """;

        using var document = JsonDocument.Parse(json);
        var status = ServerStatus.Parse(document.RootElement);

        Assert.Equal("Paper 1.21.1", status.VersionName);
        Assert.Equal(767, status.Protocol);
        Assert.Equal(100, status.MaxPlayers);
        Assert.Equal(12, status.OnlinePlayers);
        Assert.Single(status.Sample);
        Assert.Equal("Steve", status.Sample[0].Name);
        Assert.Equal("data:image/png;base64,AAAA", status.Favicon);
        Assert.Equal("是", status.EnforcesSecureChat);
        Assert.Equal("Hello World", status.Description.PlainText);
        Assert.Equal(ChatColor.LegacyPalette[6], status.Description.Spans[0].Style.Color);
        Assert.Equal(new ChatColor(0xFF, 0x00, 0xFF), status.Description.Spans[1].Style.Color);
    }

    [Fact]
    public void ParsesForgeData()
    {
        const string json = """
        {
          "version": { "name": "1.20.1", "protocol": 763 },
          "players": { "max": 20, "online": 1 },
          "description": { "text": "Forge" },
          "forgeData": { "mods": [ { "modId": "minecraft", "modmarker": "1.20.1" }, { "modId": "jei", "modmarker": "15.2" } ] }
        }
        """;

        using var document = JsonDocument.Parse(json);
        var status = ServerStatus.Parse(document.RootElement);

        Assert.True(status.HasModInfo);
        Assert.Equal("Forge", status.ModLoaderName);
        Assert.Equal(2, status.Mods.Count);
        Assert.Equal("jei 15.2", status.Mods[1].Display);
    }

    [Fact]
    public void HandlesMissingFields()
    {
        using var document = JsonDocument.Parse("""{ "description": "plain" }""");
        var status = ServerStatus.Parse(document.RootElement);

        Assert.Equal("plain", status.Description.PlainText);
        Assert.Equal(0, status.MaxPlayers);
        Assert.Null(status.VersionName);
        Assert.Empty(status.Sample);
    }
}

public class SrvResolverTests
{
    [Fact]
    public void SkipsIpLiterals()
    {
        Assert.Empty(SrvResolver.Resolve("127.0.0.1"));
        Assert.Empty(SrvResolver.Resolve("::1"));
    }
}

public class ServerPingerTests
{
    [Fact]
    public async Task PingsFakeServerAndParsesStatus()
    {
        const string json = """
        {
          "version": { "name": "Tiny 1.21", "protocol": 767 },
          "players": { "max": 8, "online": 3 },
          "description": { "text": "A ", "extra": [ { "text": "Fake", "color": "green", "bold": true } ] }
        }
        """;

        using var server = new FakeMcpServer(json);
        var pinger = new ServerPinger();
        var result = await pinger.PingAsync($"127.0.0.1:{server.Port}");

        Assert.True(result.Success, result.Error);
        Assert.Equal("Tiny 1.21", result.Status!.VersionName);
        Assert.Equal(3, result.Status.OnlinePlayers);
        Assert.Equal("A Fake", result.Status.Description.PlainText);
        Assert.Equal(ChatColor.LegacyPalette[10], result.Status.Description.Spans[1].Style.Color);
        Assert.True(result.LatencyMs >= 0);
    }

    [Fact]
    public async Task ReportsConnectionFailureGracefully()
    {
        // Reserve a port then close it so nothing is listening.
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        var pinger = new ServerPinger();
        var result = await pinger.PingAsync($"127.0.0.1:{port}", new PingOptions { Timeout = TimeSpan.FromSeconds(3) });

        Assert.False(result.Success);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
    }

    [Fact]
    public async Task EmptyAddressIsRejected()
    {
        var result = await new ServerPinger().PingAsync("   ");

        Assert.False(result.Success);
        Assert.NotNull(result.Error);
    }
}
