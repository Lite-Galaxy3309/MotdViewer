using System.Collections.ObjectModel;
using MotdViewer.Core.Chat;
using MotdViewer.Core.Protocol;

namespace MotdViewer.ViewModels;

public sealed class QueryViewModel : ObservableObject
{
    private string _address = string.Empty;
    private bool _isBusy;
    private bool _hasResult;
    private bool _hasError;
    private string _errorMessage = string.Empty;
    private string _statusLine = string.Empty;
    private string _versionName = "—";
    private string _playerCount = "—";
    private string _latency = "—";
    private string _protocol = "—";
    private string _resolvedAddress = string.Empty;
    private string _rawJson = string.Empty;
    private string _modInfo = string.Empty;
    private bool _hasModInfo;
    private ChatText _motd = ChatText.Empty;
    private string _motdPlain = string.Empty;
    private byte[]? _faviconBytes;
    private string _elapsed = string.Empty;
    private bool _usedSrv;
    private string _queryMode = string.Empty;
    private ServerEdition _edition = ServerEdition.Auto;
    private string _editionDisplay = "自动检测";
    private string _portText = string.Empty;
    private string _gameMode = string.Empty;
    private bool _hasGameMode;

    public string Address
    {
        get => _address;
        set
        {
            if (SetProperty(ref _address, value))
            {
                OnPropertyChanged(nameof(Host));
                OnPropertyChanged(nameof(PortText));
            }
        }
    }

    /// <summary>The parsed host from <see cref="Address"/>.</summary>
    public string Host => AddressParser.Parse(Address, DefaultPort).Host;

    /// <summary>Port typed by the user, or empty to use the edition default.</summary>
    public string PortText
    {
        get => _portText;
        set
        {
            if (SetProperty(ref _portText, value))
            {
                OnPropertyChanged(nameof(EffectivePort));
            }
        }
    }

    public ServerEdition Edition
    {
        get => _edition;
        set
        {
            if (SetProperty(ref _edition, value))
            {
                OnPropertyChanged(nameof(DefaultPort));
                OnPropertyChanged(nameof(EffectivePort));
                OnPropertyChanged(nameof(IsJava));
                OnPropertyChanged(nameof(IsBedrock));
            }
        }
    }

    public bool IsJava => _edition == ServerEdition.Java;

    public bool IsBedrock => _edition == ServerEdition.Bedrock;

    public int DefaultPort => ServerEditionDefaults.DefaultPort(_edition);

    /// <summary>
    /// The port actually used: an explicit "host:port", else the port box,
    /// else the edition default.
    /// </summary>
    public int EffectivePort
    {
        get
        {
            var parsed = AddressParser.Parse(Address);
            if (parsed.HasExplicitPort)
            {
                return parsed.Port;
            }

            return int.TryParse(PortText, out var port) && AddressParser.IsValidPort(port)
                ? port
                : DefaultPort;
        }
    }

    public string EditionDisplay
    {
        get => _editionDisplay;
        set => SetProperty(ref _editionDisplay, value);
    }

    /// <summary>Bedrock only: the advertised game mode.</summary>
    public string GameMode
    {
        get => _gameMode;
        set => SetProperty(ref _gameMode, value);
    }

    public bool HasGameMode
    {
        get => _hasGameMode;
        set => SetProperty(ref _hasGameMode, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(IsIdle));
                OnPropertyChanged(nameof(CanQuery));
            }
        }
    }

    public bool IsIdle => !IsBusy;

    public bool CanQuery => !IsBusy;

    public bool HasResult
    {
        get => _hasResult;
        set => SetProperty(ref _hasResult, value);
    }

    public bool HasError
    {
        get => _hasError;
        set => SetProperty(ref _hasError, value);
    }

    public string ErrorMessage
    {
        get => _errorMessage;
        set => SetProperty(ref _errorMessage, value);
    }

    public string StatusLine
    {
        get => _statusLine;
        set => SetProperty(ref _statusLine, value);
    }

    public string VersionName
    {
        get => _versionName;
        set => SetProperty(ref _versionName, value);
    }

    public string PlayerCount
    {
        get => _playerCount;
        set => SetProperty(ref _playerCount, value);
    }

    public string Latency
    {
        get => _latency;
        set => SetProperty(ref _latency, value);
    }

    public string Protocol
    {
        get => _protocol;
        set => SetProperty(ref _protocol, value);
    }

    public string ResolvedAddress
    {
        get => _resolvedAddress;
        set => SetProperty(ref _resolvedAddress, value);
    }

    public string RawJson
    {
        get => _rawJson;
        set => SetProperty(ref _rawJson, value);
    }

    public string ModInfo
    {
        get => _modInfo;
        set => SetProperty(ref _modInfo, value);
    }

    public bool HasModInfo
    {
        get => _hasModInfo;
        set => SetProperty(ref _hasModInfo, value);
    }

    public ChatText Motd
    {
        get => _motd;
        set
        {
            if (SetProperty(ref _motd, value))
            {
                MotdSignal++;
                OnPropertyChanged(nameof(MotdSignal));
            }
        }
    }

    /// <summary>Bumped whenever the MOTD changes so the view can re-render it.</summary>
    public int MotdSignal { get; private set; }

    public string MotdPlain
    {
        get => _motdPlain;
        set => SetProperty(ref _motdPlain, value);
    }

    public byte[]? FaviconBytes
    {
        get => _faviconBytes;
        set
        {
            if (SetProperty(ref _faviconBytes, value))
            {
                OnPropertyChanged(nameof(HasFavicon));
            }
        }
    }

    public bool HasFavicon => _faviconBytes is { Length: > 0 };

    public string Elapsed
    {
        get => _elapsed;
        set => SetProperty(ref _elapsed, value);
    }

    public bool UsedSrv
    {
        get => _usedSrv;
        set => SetProperty(ref _usedSrv, value);
    }

    public string QueryMode
    {
        get => _queryMode;
        set => SetProperty(ref _queryMode, value);
    }

    public ObservableCollection<PlayerSample> Players { get; } = [];

    public ObservableCollection<ModInfo> Mods { get; } = [];

    public void Reset()
    {
        HasResult = false;
        HasError = false;
        ErrorMessage = string.Empty;
        StatusLine = string.Empty;
        Players.Clear();
        Mods.Clear();
        FaviconBytes = null;
        HasModInfo = false;
        ModInfo = string.Empty;
        RawJson = string.Empty;
        Motd = ChatText.Empty;
        MotdPlain = string.Empty;
    }
}
