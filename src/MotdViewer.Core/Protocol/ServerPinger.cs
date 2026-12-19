using System.Diagnostics;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace MotdViewer.Core.Protocol;

public sealed class PingOptions
{
    /// <summary>Protocol version sent in the handshake. Any value works for a status ping.</summary>
    public int ProtocolVersion { get; init; } = 767; // 1.21

    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(6);

    public bool AllowSrv { get; init; } = true;

    /// <summary>Try the pre-1.7 legacy ping when the modern handshake fails.</summary>
    public bool AllowLegacyFallback { get; init; } = true;
}

/// <summary>
/// Queries a Minecraft server's Server List Ping (SLP) endpoint.
/// </summary>
public sealed class ServerPinger
{
    /// <summary>
    /// Optional sink for non-fatal problems (e.g. a server that never answers the
    /// closing ping). Handy when debugging why a latency shows as a fallback value.
    /// </summary>
    public static Action<string>? DiagnosticLog { get; set; }

    public async Task<PingResult> PingAsync(string address, PingOptions? options = null, CancellationToken cancellationToken = default)
    {
        options ??= new PingOptions();
        var stopwatch = Stopwatch.StartNew();
        var parsed = AddressParser.Parse(address);

        if (string.IsNullOrWhiteSpace(parsed.Host))
        {
            return PingResult.Failed(parsed.Host, "请输入服务器地址。", stopwatch.Elapsed);
        }

        var host = parsed.Host;
        var port = parsed.Port;
        var usedSrv = false;

        // SRV only applies when the user did not pin a port, matching the vanilla client.
        if (options.AllowSrv && !parsed.HasExplicitPort)
        {
            var records = await Task.Run(() => SrvResolver.Resolve(host), cancellationToken).ConfigureAwait(false);
            if (records.Count > 0)
            {
                host = records[0].Target;
                port = records[0].Port;
                usedSrv = true;
            }
        }

        try
        {
            var (status, latency) = await QueryModernAsync(host, port, options, cancellationToken).ConfigureAwait(false);
            stopwatch.Stop();
            return new PingResult
            {
                Success = true,
                Status = status,
                RequestedHost = parsed.Host,
                ConnectedHost = host,
                ConnectedPort = port,
                LatencyMs = latency,
                Elapsed = stopwatch.Elapsed,
                UsedSrv = usedSrv,
            };
        }
        catch (Exception modernException) when (options.AllowLegacyFallback && modernException is not OperationCanceledException)
        {
            try
            {
                var legacy = await QueryLegacyAsync(host, port, options, cancellationToken).ConfigureAwait(false);
                stopwatch.Stop();
                return new PingResult
                {
                    Success = true,
                    Status = legacy,
                    RequestedHost = parsed.Host,
                    ConnectedHost = host,
                    ConnectedPort = port,
                    LatencyMs = (long)stopwatch.Elapsed.TotalMilliseconds,
                    Elapsed = stopwatch.Elapsed,
                    UsedSrv = usedSrv,
                    IsLegacyPing = true,
                };
            }
            catch (Exception legacyException)
            {
                stopwatch.Stop();
                var message = DescribeFailure(legacyException, modernException, host, port);
                return PingResult.Failed(parsed.Host, message, stopwatch.Elapsed);
            }
        }
        catch (Exception exception)
        {
            stopwatch.Stop();
            return PingResult.Failed(parsed.Host, DescribeFailure(null, exception, host, port), stopwatch.Elapsed);
        }
    }

    private static async Task<(ServerStatus Status, long LatencyMs)> QueryModernAsync(
        string host,
        int port,
        PingOptions options,
        CancellationToken cancellationToken)
    {
        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(options.Timeout);

        using var client = new TcpClient
        {
            NoDelay = true,
            ReceiveTimeout = (int)options.Timeout.TotalMilliseconds,
            SendTimeout = (int)options.Timeout.TotalMilliseconds,
        };

        await client.ConnectAsync(host, port, timeoutSource.Token).ConfigureAwait(false);
        using var stream = client.GetStream();
        using var buffered = new BufferedStream(stream, 8 * 1024);

        // --- Handshake (state 1) ---
        using (var payload = new MemoryStream())
        {
            VarInt.WriteVarInt(payload, 0x00);                    // packet id
            VarInt.WriteVarInt(payload, options.ProtocolVersion); // protocol version
            VarInt.WriteString(payload, host);                    // server address
            VarInt.WriteInt16(payload, (short)port);              // server port
            VarInt.WriteVarInt(payload, 0x01);                    // next state: status
            await WriteFrameAsync(stream, payload.ToArray(), timeoutSource.Token).ConfigureAwait(false);
        }

        // --- Status request (empty packet) ---
        // Timestamp it so we always have a round-trip figure even when the server
        // closes the socket instead of answering the closing ping.
        var statusRequestSent = Stopwatch.GetTimestamp();
        await WriteFrameAsync(stream, [0x00], timeoutSource.Token).ConfigureAwait(false);

        // --- Response: frame length, packet id, then the JSON string ---
        var frameLength = await ReadVarIntAsync(buffered, timeoutSource.Token).ConfigureAwait(false);
        if (frameLength <= 0 || frameLength > 16 * 1024 * 1024)
        {
            throw new InvalidDataException($"服务器返回了无效的数据长度（{frameLength}）。");
        }

        var frame = new byte[frameLength];
        await buffered.ReadExactlyAsync(frame, timeoutSource.Token).ConfigureAwait(false);

        using var frameStream = new MemoryStream(frame);
        var packetId = VarInt.ReadVarInt(frameStream);
        if (packetId != 0x00)
        {
            throw new InvalidDataException($"服务器返回了意外的状态包 ID（0x{packetId:X2}）。");
        }

        var json = VarInt.ReadString(frameStream);
        var statusRoundTrip = (long)Stopwatch.GetElapsedTime(statusRequestSent).TotalMilliseconds;
        ServerStatus status;
        try
        {
            using var document = JsonDocument.Parse(json);
            status = ServerStatus.Parse(document.RootElement);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("服务器返回的状态数据不是有效的 JSON。", exception);
        }

        // --- Ping / pong for a real round-trip measurement ---
        long latency = 0;
        try
        {
            var payloadValue = Stopwatch.GetTimestamp();
            using (var ping = new MemoryStream())
            {
                VarInt.WriteVarInt(ping, 0x01);
                VarInt.WriteVarLong(ping, payloadValue);
                await WriteFrameAsync(stream, ping.ToArray(), timeoutSource.Token).ConfigureAwait(false);
            }

            var pongLength = await ReadVarIntAsync(buffered, timeoutSource.Token).ConfigureAwait(false);
            if (pongLength is > 0 and < 64)
            {
                var pong = new byte[pongLength];
                await buffered.ReadExactlyAsync(pong, timeoutSource.Token).ConfigureAwait(false);
                latency = (long)Stopwatch.GetElapsedTime(payloadValue).TotalMilliseconds;
            }
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // The status is already in hand; a missing pong is not fatal, but say so
            // for diagnostics since we then report the status round-trip instead.
            DiagnosticLog?.Invoke($"pong 未收到（{host}:{port}）：{exception.GetType().Name}: {exception.Message}");
        }

        if (latency <= 0)
        {
            latency = statusRoundTrip;
        }

        return (status, Math.Max(0, latency));
    }

    /// <summary>
    /// Pre-1.7 fallback: 0xFE 0x01, response is a §-delimited UTF-16BE string.
    /// </summary>
    private static async Task<ServerStatus> QueryLegacyAsync(
        string host,
        int port,
        PingOptions options,
        CancellationToken cancellationToken)
    {
        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(options.Timeout);

        using var client = new TcpClient { NoDelay = true };
        await client.ConnectAsync(host, port, timeoutSource.Token).ConfigureAwait(false);
        using var stream = client.GetStream();

        await stream.WriteAsync(new byte[] { 0xFE, 0x01 }, timeoutSource.Token).ConfigureAwait(false);
        await stream.FlushAsync(timeoutSource.Token).ConfigureAwait(false);

        var buffer = new byte[4096];
        var read = await stream.ReadAsync(buffer, timeoutSource.Token).ConfigureAwait(false);
        if (read < 3)
        {
            throw new InvalidDataException("服务器没有返回旧版状态响应。");
        }

        // Skip the 0xFF packet id and the big-endian short string length.
        var text = Encoding.BigEndianUnicode.GetString(buffer, 3, read - 3);
        var fields = text.Split('\0');
        var motd = fields.Length > 0 ? fields[0] : string.Empty;
        var online = fields.Length > 1 && int.TryParse(fields[1], out var onlineValue) ? onlineValue : 0;
        var max = fields.Length > 2 && int.TryParse(fields[2], out var maxValue) ? maxValue : 0;
        var version = fields.Length > 3 ? fields[3].Trim() : null;

        return new ServerStatus
        {
            Description = Chat.LegacyChatParser.Parse(motd),
            DescriptionJson = string.Empty,
            VersionName = string.IsNullOrWhiteSpace(version) ? "旧版服务器" : version,
            Protocol = 0,
            OnlinePlayers = online,
            MaxPlayers = max,
        };
    }

    private static async Task WriteFrameAsync(Stream stream, byte[] payload, CancellationToken cancellationToken)
    {
        var header = VarInt.GetVarIntBytes(payload.Length);
        var packet = new byte[header.Length + payload.Length];
        header.CopyTo(packet, 0);
        payload.CopyTo(packet, header.Length);
        await stream.WriteAsync(packet, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<int> ReadVarIntAsync(Stream stream, CancellationToken cancellationToken)
    {
        var result = 0;
        var position = 0;
        var buffer = new byte[1];

        while (true)
        {
            var read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                throw new EndOfStreamException("服务器在返回完整数据前关闭了连接。");
            }

            var value = buffer[0];
            result |= (value & 0x7F) << position;
            if ((value & 0x80) == 0)
            {
                return result;
            }

            position += 7;
            if (position >= 35)
            {
                throw new InvalidDataException("服务器返回的 VarInt 过长。");
            }
        }
    }

    private static string DescribeFailure(Exception? legacyException, Exception modernException, string host, int port)
    {
        var target = $"{host}:{port}";

        if (modernException is OperationCanceledException)
        {
            return $"连接 {target} 超时，服务器可能离线或端口被防火墙拦截。";
        }

        if (modernException is SocketException socket)
        {
            return socket.SocketErrorCode switch
            {
                SocketError.ConnectionRefused => $"连接 {target} 被拒绝，服务器可能未启动或端口不正确。",
                SocketError.HostNotFound or SocketError.NoData => $"无法解析主机名 {host}。",
                SocketError.TimedOut => $"连接 {target} 超时。",
                SocketError.NetworkUnreachable or SocketError.HostUnreachable => $"无法访问 {target}，请检查网络连接。",
                _ => $"连接 {target} 失败：{socket.Message}",
            };
        }

        if (modernException is EndOfStreamException)
        {
            return $"{target} 在返回状态数据前关闭了连接，可能不是 Minecraft 服务器。";
        }

        if (modernException is InvalidDataException invalid)
        {
            return $"{target} 返回了无法识别的数据：{invalid.Message}";
        }

        return $"查询 {target} 失败：{modernException.Message}";
    }
}
