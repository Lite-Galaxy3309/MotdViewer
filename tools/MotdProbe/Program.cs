using MotdViewer.Core.Chat;
using MotdViewer.Core.Protocol;

ServerPinger.DiagnosticLog = message => Console.WriteLine($"  [诊断] {message}");
BedrockPinger.RawAdvertisementLog = text => Console.WriteLine($"  [基岩原始] {text.Replace("\n", "\\n")}");

// Small command-line probe over the same core library the WinUI app uses.
//   MotdProbe                                      -> runs the built-in sample set
//   MotdProbe <address> [java|bedrock|auto] [port] -> queries one server
if (args.Length > 0)
{
    var edition = args.Length > 1 ? Enum.Parse<ServerEdition>(args[1], true) : ServerEdition.Auto;
    var parsed = AddressParser.Parse(args[0], ServerEditionDefaults.DefaultPort(edition));
    var port = parsed.HasExplicitPort
        ? parsed.Port
        : args.Length > 2 && int.TryParse(args[2], out var explicitPort) ? explicitPort : parsed.Port;

    await ProbeAsync(parsed.Host, port, edition);
    return;
}

var samples = new (string Address, ServerEdition Edition, int Port)[]
{
    ("mc.hypixel.net", ServerEdition.Java, 25565),
    ("2b2t.org", ServerEdition.Java, 25565),
    ("play.cubecraft.net", ServerEdition.Bedrock, 19132),
    ("play.nethergames.org", ServerEdition.Bedrock, 19132),
    ("play.example.invalid", ServerEdition.Auto, 25565),
};

foreach (var sample in samples)
{
    await ProbeAsync(sample.Address, sample.Port, sample.Edition);
}

static async Task ProbeAsync(string host, int port, ServerEdition edition)
{
    Console.WriteLine(new string('=', 72));
    Console.WriteLine($"查询 {host}:{port}  [{ServerEditionDefaults.DisplayName(edition)}]");

    var pinger = new StatusPinger();
    var result = await pinger.PingAsync(host, port, edition, new PingOptions { Timeout = TimeSpan.FromSeconds(6) });

    Console.WriteLine($"  成功: {result.Success}  版本: {result.Edition}  耗时: {result.Elapsed.TotalMilliseconds:F0} ms  延迟: {result.LatencyMs} ms");
    if (result.UsedSrv)
    {
        Console.WriteLine($"  SRV  -> {result.ConnectedHost}:{result.ConnectedPort}");
    }

    if (!result.Success)
    {
        Console.WriteLine($"  错误: {result.Error}");
        return;
    }

    var status = result.Status!;
    Console.WriteLine($"  名称: {status.VersionName}  协议: {status.Protocol}  玩家: {status.OnlinePlayers}/{status.MaxPlayers}");
    if (status.GameMode is not null)
    {
        Console.WriteLine($"  游戏模式: {status.GameMode}");
    }

    Console.WriteLine($"  MOTD 片段数: {status.Description.Spans.Count}  纯文本: {status.Description.PlainText.Replace("\n", "\\n")}");

    var distinctColors = status.Description.Spans.Select(static s => s.Style.Color).Distinct().Take(8);
    Console.WriteLine("  片段明细:");
    foreach (var span in status.Description.Spans.Take(10))
    {
        var flags = span.Style.FormattingCodes;
        Console.WriteLine($"    [{span.Style.Color.Hex}]{(flags.Length > 0 ? " §" + flags : string.Empty)} {span.Text.Replace("\n", "\\n")}");
    }

    Console.WriteLine($"  颜色数(前8): {string.Join(", ", distinctColors.Select(static c => c.Hex))}");
    Console.WriteLine($"  favicon: {(status.Favicon is null ? "无" : $"{status.Favicon.Length} 字符")}  模组: {(status.HasModInfo ? status.Mods.Count : 0)}");

    if (status.SecondaryMotd is { } secondary)
    {
        Console.WriteLine($"  副 MOTD: {(secondary.IsEmpty ? "（无）" : secondary.PlainText.Replace("\n", "\\n"))}");
    }
}
