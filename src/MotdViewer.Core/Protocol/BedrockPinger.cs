using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using MotdViewer.Core.Chat;

namespace MotdViewer.Core.Protocol;

/// <summary>
/// Queries Bedrock Edition servers with a RakNet unconnected ping over UDP.
///
/// Sends ID_UNCONNECTED_PING (0x01) and falls back to
/// ID_UNCONNECTED_PING_OPEN_CONNECTIONS (0x02), which some servers require.
/// The reply (ID_UNCONNECTED_PONG, 0x1C) carries a semicolon-separated record:
/// <c>MCPE;motd;protocol;version;online;max;serverId;subMotd;gamemode;gamemodeId;port4;port6;</c>
/// </summary>
public sealed class BedrockPinger
{
    private static readonly byte[] RakNetMagic =
    [
        0x00, 0xFF, 0xFF, 0x00, 0xFE, 0xFE, 0xFE, 0xFE,
        0xFD, 0xFD, 0xFD, 0xFD, 0x12, 0x34, 0x56, 0x78,
    ];

    private const byte UnconnectedPing = 0x01;
    private const byte UnconnectedPingOpenConnections = 0x02;
    private const byte UnconnectedPong = 0x1C;

    /// <summary>Optional sink for the raw advertisement string (diagnostics).</summary>
    public static Action<string>? RawAdvertisementLog { get; set; }

    public async Task<PingResult> PingAsync(string host, int port, PingOptions? options = null, CancellationToken cancellationToken = default)
    {
        options ??= new PingOptions();
        var stopwatch = Stopwatch.StartNew();

        try
        {
            var (status, latency) = await QueryAsync(host, port, options, cancellationToken).ConfigureAwait(false);
            stopwatch.Stop();
            return new PingResult
            {
                Success = true,
                Status = status,
                RequestedHost = host,
                ConnectedHost = host,
                ConnectedPort = port,
                LatencyMs = latency,
                Elapsed = stopwatch.Elapsed,
                Edition = ServerEdition.Bedrock,
                IsBedrockPing = true,
            };
        }
        catch (Exception exception)
        {
            stopwatch.Stop();
            return new PingResult
            {
                Success = false,
                RequestedHost = host,
                ConnectedHost = host,
                ConnectedPort = port,
                Error = DescribeFailure(exception, host, port),
                Elapsed = stopwatch.Elapsed,
                Edition = ServerEdition.Bedrock,
            };
        }
    }

    private static async Task<(ServerStatus Status, long LatencyMs)> QueryAsync(
        string host,
        int port,
        PingOptions options,
        CancellationToken cancellationToken)
    {
        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(options.Timeout);

        var addresses = await Dns.GetHostAddressesAsync(host, timeoutSource.Token).ConfigureAwait(false);
        if (addresses.Length == 0)
        {
            throw new SocketException((int)SocketError.HostNotFound);
        }

        // Prefer IPv4: the overwhelming majority of Bedrock servers only listen there.
        var address = addresses.FirstOrDefault(static a => a.AddressFamily == AddressFamily.InterNetwork)
                      ?? addresses[0];
        var endpoint = new IPEndPoint(address, port);

        using var client = new UdpClient(address.AddressFamily);
        client.Client.ReceiveTimeout = (int)options.Timeout.TotalMilliseconds;
        client.Connect(endpoint);

        // Retry a couple of times: a single lost UDP datagram should not look like "offline".
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var requestId = attempt == 0 ? UnconnectedPing : UnconnectedPingOpenConnections;
            var started = Stopwatch.GetTimestamp();
            await client.SendAsync(BuildPing(requestId), timeoutSource.Token).ConfigureAwait(false);

            try
            {
                var response = await client.ReceiveAsync(timeoutSource.Token).ConfigureAwait(false);
                var latency = (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                var status = ParsePong(response.Buffer);
                return (status, Math.Max(0, latency));
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // Timeout on this attempt; retry with the other ping id.
            }
        }

        throw new TimeoutException("基岩版服务器没有响应 RakNet 查询。");
    }

    private static byte[] BuildPing(byte id)
    {
        var packet = new byte[1 + 8 + 16 + 8];
        packet[0] = id;
        BinaryPrimitives.WriteInt64BigEndian(packet.AsSpan(1), Stopwatch.GetTimestamp());
        RakNetMagic.CopyTo(packet, 9);
        BinaryPrimitives.WriteInt64BigEndian(packet.AsSpan(25), Random.Shared.NextInt64());
        return packet;
    }

    /// <summary>
    /// Parses an ID_UNCONNECTED_PONG payload into a status.
    /// </summary>
    internal static ServerStatus ParsePong(byte[] buffer)
    {
        if (buffer.Length < 35 || buffer[0] != UnconnectedPong)
        {
            throw new InvalidDataException("不是有效的 RakNet 未连接 Ping 响应。");
        }

        var length = BinaryPrimitives.ReadUInt16BigEndian(buffer.AsSpan(33));
        var payloadStart = 35;
        if (length == 0 || payloadStart + length > buffer.Length)
        {
            // Some servers use a shorter header; accept whatever follows the magic.
            length = (ushort)Math.Max(0, buffer.Length - payloadStart);
        }

        var text = Encoding.UTF8.GetString(buffer, payloadStart, length).TrimEnd('\0');
        return ParseStatusString(text);
    }

    /// <summary>
    /// Parses the semicolon-separated advertisement string.
    /// </summary>
    internal static ServerStatus ParseStatusString(string text)
    {
        RawAdvertisementLog?.Invoke(text);
        var fields = text.Split(';');
        if (fields.Length < 6)
        {
            throw new InvalidDataException("基岩版服务器返回的状态字段不完整。");
        }

        // fields[0] is "MCPE" (or "MCEE" for Education Edition).
        var motdLine1 = fields[1];
        var protocol = ParseInt(fields[2]);
        var version = fields[3];
        var online = ParseInt(fields[4]);
        var max = ParseInt(fields[5]);
        var serverId = fields.Length > 6 ? fields[6] : null;
        var motdLine2 = fields.Length > 7 ? fields[7] : string.Empty;
        var gameMode = fields.Length > 8 ? fields[8] : null;

        // Bedrock MOTDs are plain text, but many servers still embed § codes.
        var primary = LegacyChatParser.Parse(motdLine1);
        var secondary = LegacyChatParser.Parse(motdLine2);

        var motd = primary;
        if (!secondary.IsEmpty)
        {
            var combined = new List<ChatSpan>(primary.Spans);
            combined.Add(new ChatSpan("\n", primary.Spans.Count > 0 ? primary.Spans[^1].Style : ChatStyle.Default));
            combined.AddRange(secondary.Spans);
            motd = new ChatText(combined);
        }

        return new ServerStatus
        {
            Edition = ServerEdition.Bedrock,
            Description = motd,
            SecondaryMotd = secondary,
            DescriptionJson = string.Empty,
            VersionName = string.IsNullOrWhiteSpace(version) ? "基岩版" : version,
            Protocol = protocol,
            OnlinePlayers = online,
            MaxPlayers = max,
            GameMode = string.IsNullOrWhiteSpace(gameMode) ? null : gameMode,
            ServerGuid = string.IsNullOrWhiteSpace(serverId) ? null : serverId,
        };
    }

    private static int ParseInt(string text)
        => int.TryParse(text, out var value) ? value : 0;

    private static string DescribeFailure(Exception exception, string host, int port)
    {
        var target = $"{host}:{port}（UDP）";

        return exception switch
        {
            OperationCanceledException => $"查询 {target} 超时，服务器可能离线或未开放 UDP 端口。",
            SocketException { SocketErrorCode: SocketError.HostNotFound } => $"无法解析主机名 {host}。",
            SocketException socket => $"连接 {target} 失败：{socket.Message}",
            TimeoutException => $"基岩版服务器 {target} 没有响应查询，请确认端口是 UDP 端口（默认 19132）。",
            InvalidDataException invalid => $"{target} 返回了无法识别的数据：{invalid.Message}",
            _ => $"查询 {target} 失败：{exception.Message}",
        };
    }
}
