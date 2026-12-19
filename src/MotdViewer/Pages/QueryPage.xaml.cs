using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Navigation;
using MotdViewer.Core.Protocol;
using MotdViewer.Services;
using MotdViewer.ViewModels;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;

namespace MotdViewer.Pages;

public sealed partial class QueryPage : Page
{
    private CancellationTokenSource? _cts;
    private bool _isInitializing = true;

    public QueryPage()
    {
        ViewModel = new QueryViewModel();
        InitializeComponent();

        // Restore the last address/edition so relaunching is friction-free.
        var history = AppServices.Settings.Current.History;
        if (history.Count > 0)
        {
            ViewModel.Address = string.IsNullOrWhiteSpace(history[0].Address) ? string.Empty : history[0].Address;
            ViewModel.Edition = ParseEdition(history[0].Edition);
            ViewModel.PortText = history[0].Port?.ToString() ?? string.Empty;
        }

        SyncInputsFromViewModel();
        _isInitializing = false;

        Loaded += (_, _) => AddressBox.Focus(FocusState.Programmatic);

        ViewModel.PropertyChanged += (_, args) =>
        {
            switch (args.PropertyName)
            {
                case nameof(QueryViewModel.MotdSignal):
                    ApplyMotd();
                    break;
                case nameof(QueryViewModel.FaviconBytes):
                    ApplyFavicon();
                    break;
                case nameof(QueryViewModel.RawJson):
                    RawJsonText.Text = ViewModel.RawJson;
                    break;
                case nameof(QueryViewModel.DefaultPort):
                    SyncPortBoxPlaceholder();
                    break;
            }
        };
    }

    public QueryViewModel ViewModel { get; }

    private static ServerEdition ParseEdition(string? text) => text switch
    {
        "Java" => ServerEdition.Java,
        "Bedrock" => ServerEdition.Bedrock,
        _ => ServerEdition.Auto,
    };

    private static string EditionTag(ServerEdition edition) => edition switch
    {
        ServerEdition.Java => "Java",
        ServerEdition.Bedrock => "Bedrock",
        _ => "Auto",
    };

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        if (e.Parameter is string address && !string.IsNullOrWhiteSpace(address))
        {
            QueryAddress(address);
        }
    }

    /// <summary>Runs a query for the given address, updating the input boxes first.</summary>
    public void QueryAddress(string address)
    {
        var parsed = AddressParser.Parse(address);
        ViewModel.Address = parsed.Host;
        ViewModel.PortText = parsed.HasExplicitPort ? parsed.Port.ToString() : string.Empty;

        // "host:19132" is a strong hint that the user means Bedrock.
        if (parsed.HasExplicitPort && parsed.Port == ServerEditionDefaults.BedrockPort)
        {
            ViewModel.Edition = ServerEdition.Bedrock;
        }

        SyncInputsFromViewModel();
        _ = RunQueryAsync();
    }

    private void SyncInputsFromViewModel()
    {
        foreach (var item in EditionBox.Items.OfType<ComboBoxItem>())
        {
            if (string.Equals(item.Tag as string, EditionTag(ViewModel.Edition), StringComparison.Ordinal))
            {
                EditionBox.SelectedItem = item;
                break;
            }
        }

        PortBox.Value = double.TryParse(ViewModel.PortText, out var port) ? port : double.NaN;
        SyncPortBoxPlaceholder();
    }

    private void SyncPortBoxPlaceholder()
    {
        PortBox.PlaceholderText = ViewModel.DefaultPort.ToString();
    }

    private void ApplyMotd()
    {
        MotdView.AnimateObfuscation = AppServices.Settings.Current.AnimateObfuscated;
        MotdView.FontSize = Math.Clamp(AppServices.Settings.Current.MotdFontSize, 10, 48);
        MotdView.SetText(ViewModel.Motd);
    }

    private void ApplyFavicon()
    {
        if (ViewModel.FaviconBytes is not { Length: > 0 } bytes)
        {
            FaviconImage.Source = null;
            FaviconImage.Visibility = Visibility.Collapsed;
            FaviconPlaceholder.Visibility = Visibility.Visible;
            return;
        }

        try
        {
            var bitmap = new BitmapImage();
            var stream = new MemoryStream(bytes);
            _ = bitmap.SetSourceAsync(stream.AsRandomAccessStream());
            FaviconImage.Source = bitmap;
            FaviconImage.Visibility = Visibility.Visible;
            FaviconPlaceholder.Visibility = Visibility.Collapsed;
            return;
        }
        catch
        {
            // Fall through to the placeholder icon.
        }

        FaviconImage.Source = null;
        FaviconImage.Visibility = Visibility.Collapsed;
        FaviconPlaceholder.Visibility = Visibility.Visible;
    }

    private void EditionBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing || EditionBox.SelectedItem is not ComboBoxItem item)
        {
            return;
        }

        ViewModel.Edition = ParseEdition(item.Tag as string);
    }

    private void PortBox_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (_isInitializing)
        {
            return;
        }

        ViewModel.PortText = double.IsNaN(args.NewValue) ? string.Empty : ((int)args.NewValue).ToString();
    }

    private async void Query_Click(object sender, RoutedEventArgs e) => await RunQueryAsync();

    private async void AddressBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            e.Handled = true;
            await RunQueryAsync();
        }
    }

    private void Example_Click(object sender, RoutedEventArgs e)
    {
        if (sender is HyperlinkButton { Tag: string address })
        {
            QueryAddress(address);
        }
    }

    private async Task RunQueryAsync()
    {
        var host = ViewModel.Host.Trim();
        if (string.IsNullOrWhiteSpace(host))
        {
            return;
        }

        if (ViewModel.IsBusy)
        {
            return;
        }

        var port = ViewModel.EffectivePort;
        var edition = ViewModel.Edition;

        _cts?.Cancel();
        _cts?.Dispose();
        _cts = new CancellationTokenSource();

        ViewModel.Reset();
        ViewModel.IsBusy = true;
        ViewModel.StatusLine = $"正在查询 {AddressParser.Format(host, port)}（{ServerEditionDefaults.DisplayName(edition)}）…";

        try
        {
            var result = await AppServices.Pinger.PingAsync(host, port, edition, _cts.Token);
            PresentResult(host, port, result);
        }
        catch (OperationCanceledException)
        {
            ViewModel.StatusLine = "查询已取消。";
        }
        catch (Exception exception)
        {
            ViewModel.HasError = true;
            ViewModel.ErrorMessage = exception.Message;
        }
        finally
        {
            ViewModel.IsBusy = false;
        }
    }

    private void PresentResult(string host, int port, PingResult result)
    {
        var portOverride = port == ServerEditionDefaults.DefaultPort(result.Edition) ? (int?)null : port;

        if (!result.Success || result.Status is null)
        {
            ViewModel.HasError = true;
            ViewModel.ErrorMessage = result.Error ?? "查询失败。";
            ViewModel.HasResult = false;
            ViewModel.StatusLine = string.Empty;
            RecordHistory(host, portOverride, result);
            return;
        }

        var status = result.Status;

        ViewModel.HasResult = true;
        ViewModel.Motd = status.Description;
        ViewModel.MotdPlain = status.Description.PlainText;
        ViewModel.VersionName = string.IsNullOrWhiteSpace(status.VersionName) ? "未知版本" : status.VersionName!;
        ViewModel.PlayerCount = $"{status.OnlinePlayers} / {status.MaxPlayers}";
        ViewModel.Latency = result.LatencyMs > 0 ? $"{result.LatencyMs} ms" : "—";
        ViewModel.Protocol = status.Protocol > 0 ? status.Protocol.ToString() : "未知";
        ViewModel.Elapsed = $"{result.Elapsed.TotalMilliseconds:F0} ms";
        ViewModel.UsedSrv = result.UsedSrv;
        ViewModel.EditionDisplay = ServerEditionDefaults.DisplayName(result.Edition);
        ViewModel.QueryMode = result.Edition == ServerEdition.Bedrock
            ? "RakNet（UDP）"
            : result.IsLegacyPing ? "旧版 Ping" : "Server List Ping";
        ViewModel.ResolvedAddress = $"{result.ConnectedHost}:{result.ConnectedPort}";
        ViewModel.GameMode = status.GameMode ?? string.Empty;
        ViewModel.HasGameMode = !string.IsNullOrWhiteSpace(status.GameMode);

        ViewModel.StatusLine = string.IsNullOrWhiteSpace(status.Description.PlainText)
            ? "服务器没有提供 MOTD。"
            : $"MOTD 共 {status.Description.Spans.Count} 个样式片段，{status.Description.PlainText.Length} 个字符。";

        ViewModel.HasModInfo = status.HasModInfo;
        ViewModel.ModInfo = status.HasModInfo
            ? $"{status.ModLoaderName}：{status.Mods.Count} 个模组"
            : string.Empty;

        ViewModel.Players.Clear();
        foreach (var player in status.Sample)
        {
            ViewModel.Players.Add(player);
        }

        NoPlayersText.Visibility = status.Sample.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        ViewModel.Mods.Clear();
        foreach (var mod in status.Mods)
        {
            ViewModel.Mods.Add(mod);
        }

        ViewModel.FaviconBytes = DecodeFavicon(status.Favicon);
        ViewModel.RawJson = BuildRawText(status);

        RecordHistory(host, portOverride, result);
    }

    private void RecordHistory(string host, int? port, PingResult result)
    {
        var entry = new HistoryEntry
        {
            Address = host,
            Port = port,
            Edition = EditionTag(result.Edition == ServerEdition.Auto ? ViewModel.Edition : result.Edition),
        };

        AppServices.Settings.RecordQuery(entry, result, AppServices.Settings.Save);
    }

    private static string BuildRawText(ServerStatus status)
    {
        if (status.Edition == ServerEdition.Bedrock)
        {
            var lines = new List<string>
            {
                "// 基岩版 RakNet 状态字段",
                $"版本:        {status.VersionName}",
                $"协议号:      {status.Protocol}",
                $"MOTD 第一行: {status.Description.PlainText}",
                $"MOTD 第二行: {status.SecondaryMotd?.PlainText ?? "（无）"}",
                $"玩家:        {status.OnlinePlayers} / {status.MaxPlayers}",
                $"游戏模式:    {status.GameMode ?? "未知"}",
                $"服务器 ID:   {status.ServerGuid ?? "未知"}",
            };

            return string.Join(Environment.NewLine, lines);
        }

        try
        {
            var raw = status.Raw.GetRawText();
            using var document = System.Text.Json.JsonDocument.Parse(raw);
            return System.Text.Json.JsonSerializer.Serialize(
                document.RootElement,
                new System.Text.Json.JsonSerializerOptions
                {
                    WriteIndented = true,
                    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
                });
        }
        catch
        {
            return status.DescriptionJson;
        }
    }

    /// <summary>
    /// Decodes "data:image/png;base64,..." into raw bytes for the Image control.
    /// </summary>
    internal static byte[]? DecodeFavicon(string? favicon)
    {
        if (string.IsNullOrWhiteSpace(favicon))
        {
            return null;
        }

        var comma = favicon.IndexOf(',');
        var payload = comma >= 0 ? favicon[(comma + 1)..] : favicon;

        try
        {
            return Convert.FromBase64String(payload.Trim());
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private void CopyMotd_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(ViewModel.MotdPlain))
        {
            return;
        }

        var package = new DataPackage();
        package.SetText(ViewModel.MotdPlain);
        Clipboard.SetContent(package);
    }
}
