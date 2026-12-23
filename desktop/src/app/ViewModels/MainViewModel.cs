using System.IO;
using System.Net.Sockets;
using System.Windows.Input;
using PhoneBridge.Application;
using PhoneBridge.Desktop.Localization;
using PhoneBridge.Desktop.Services;
using PhoneBridge.Domain;

namespace PhoneBridge.Desktop.ViewModels;

public enum AppPage { Home, Features, Settings }

/// <summary>Estado de la transmisión tal como lo ve el usuario (un solo valor, sin combinaciones imposibles).</summary>
public enum StatusKind { Idle, Waiting, Active, Error }

public enum StartError { None, PortInUse, Failed }

public sealed record TechRow(string Label, string Value);

/// <summary>
/// Estado y acciones de la ventana. Solo habla con <see cref="TransmissionService"/> y con puertos;
/// no conoce controles WPF. La vista llama a <see cref="Tick"/> cada ≈200 ms.
/// </summary>
public sealed class MainViewModel : ViewModelBase, IDisposable
{
    public const int LevelBarCount = 12;

    private const int CopiedTicks = 15;          // ≈3 s con el temporizador de 200 ms
    private const double MinBar = 3, BarRange = 19;
    private const double LevelDecay = 0.85;      // el medidor sube al instante y baja poco a poco
    private const int Port = StreamProtocol.DefaultPort;

    private readonly TransmissionService _service;
    private readonly ILocalAddressProvider _addressProvider;
    private readonly ISettingsStore _store;
    private readonly ILocalizer _localizer;
    private readonly IThemeService _themeService;
    private readonly IClipboardService _clipboard;
    private readonly UsbLink _usb;
    private readonly Action<Action> _post;

    private readonly FeatureCardViewModel[] _cards;
    private readonly double[] _history = new double[LevelBarCount];
    private TransmissionStats _stats;
    private IReadOnlyList<LocalAddress> _addresses = Array.Empty<LocalAddress>();
    private StartError _error;
    private string _lastEvent = "";
    private double _level;
    private int _copiedAddressTicks, _copiedCommandTicks;
    private StatusKind _shownKind;
    private AppPage _page;
    private ThemeMode _theme;
    private AppLanguage _language;
    private string? _languageChoice;
    private bool _isUsbOpen, _isDetailsOpen;
    private double[] _levelBars = new double[LevelBarCount];
    private IReadOnlyList<TechRow> _techRows = Array.Empty<TechRow>();

    /// <param name="post">Entrega una acción al hilo de la interfaz (el servicio avisa desde otros hilos).</param>
    public MainViewModel(
        TransmissionService service, ILocalAddressProvider addresses, ISettingsStore store,
        ILocalizer localizer, IThemeService themeService, IClipboardService clipboard, UsbLink usb,
        AppSettings initial, Action<Action> post)
    {
        _service = service;
        _addressProvider = addresses;
        _store = store;
        _localizer = localizer;
        _themeService = themeService;
        _clipboard = clipboard;
        _usb = usb;
        _post = post;
        _theme = initial.Theme;
        _language = localizer.Language;
        _languageChoice = initial.Language; // null = sigue el idioma del sistema hasta que el usuario elija uno

        _cards = ToolCatalog.All.Select(e => new FeatureCardViewModel(e)).ToArray();
        Features = _cards;
        HomeFeatures = _cards.Take(ToolCatalog.HomeCount).ToArray();

        ToggleCommand = new AsyncRelayCommand(ToggleAsync);
        CopyAddressCommand = new RelayCommand(CopyAddress, () => _addresses.Count > 0);
        CopyUsbCommand = new RelayCommand(CopyUsbCommandText);
        UsbRetryCommand = new RelayCommand(_usb.Retry);

        _service.Status += OnStatus;
        _service.ClientChanged += OnClientChanged;
        _usb.Changed += OnUsbChanged;

        RefreshAddresses();
        Tick();
        RefreshTexts();
    }

    // ---- Navegación y ajustes ------------------------------------------------------------------------

    public AppPage Page { get => _page; set => Set(ref _page, value); }

    public ThemeMode Theme
    {
        get => _theme;
        set
        {
            if (!Set(ref _theme, value)) return;
            _themeService.Apply(value);
            SaveSettings();
        }
    }

    public AppLanguage Language
    {
        get => _language;
        set
        {
            if (!Set(ref _language, value)) return;
            _languageChoice = value.Tag();
            _localizer.SetLanguage(value);
            SaveSettings();
            RefreshTexts();
        }
    }

    // ---- Estado de la transmisión --------------------------------------------------------------------

    public StatusKind StatusKind => _error != StartError.None ? StatusKind.Error
        : !_service.IsRunning ? StatusKind.Idle
        : _stats.HasClient ? StatusKind.Active
        : StatusKind.Waiting;

    public string StatusTitle => _localizer.Get(StatusKind switch
    {
        StatusKind.Active => "status_active_title",
        StatusKind.Waiting => "status_waiting_title",
        StatusKind.Error => "status_error_title",
        _ => "status_idle_title",
    });

    public string StatusBody => StatusKind switch
    {
        StatusKind.Active => _localizer.Get("status_active_body"),
        StatusKind.Waiting => _localizer.Get("status_waiting_body"),
        StatusKind.Error => _error == StartError.PortInUse
            ? _localizer.Format("error_port_body", StreamProtocol.DefaultPort)
            : _localizer.Get("error_start_body"),
        _ => _localizer.Get("status_idle_body"),
    };

    public bool IsTransmitting => _service.IsRunning;
    public string PrimaryLabel => _localizer.Get(IsTransmitting ? "action_stop" : "action_start");
    public ICommand ToggleCommand { get; }

    // ---- Dirección para el teléfono ------------------------------------------------------------------

    public string AddressText => _addresses.Count == 0
        ? _localizer.Get("address_none")
        : $"{_addresses[0].Address} : {Port}";

    public string AddressHint => _localizer.Get(_addresses.Count == 0 ? "address_none_hint" : "address_hint");

    // Los adaptadores virtuales (Hyper-V, VirtualBox, WSL…) no sirven al teléfono: no se ofrecen como alternativa.
    private IEnumerable<LocalAddress> OtherRealAddresses => _addresses.Skip(1).Where(a => !a.IsVirtual);

    public bool HasOtherAddresses => OtherRealAddresses.Any();

    public string OtherAddresses => HasOtherAddresses
        ? _localizer.Format("address_others", string.Join(", ", OtherRealAddresses.Select(a => $"{a.Address} ({a.InterfaceName})")))
        : "";

    public string CopyAddressLabel => _localizer.Get(_copiedAddressTicks > 0 ? "action_copied" : "action_copy");
    public ICommand CopyAddressCommand { get; }

    public bool IsUsbOpen
    {
        get => _isUsbOpen;
        set
        {
            if (!Set(ref _isUsbOpen, value)) return;
            if (value) _usb.StartTracking(); // adb solo se arranca cuando el usuario lo pide
        }
    }

    public UsbLinkStatus UsbStatus => _usb.Status;

    /// <summary>Lo que pasa con el teléfono, en lenguaje llano (el motivo técnico va en «Detalles técnicos»).</summary>
    public string UsbStatusText => _localizer.Get(_usb.Status switch
    {
        UsbLinkStatus.Unauthorized => "usb_unauthorized",
        UsbLinkStatus.Offline => "usb_offline",
        UsbLinkStatus.Unavailable => "usb_unavailable",
        UsbLinkStatus.DeviceReady => "usb_ready",
        UsbLinkStatus.Connecting => "usb_connecting",
        UsbLinkStatus.Linked => "usb_linked",
        UsbLinkStatus.AppMissing => "usb_app_missing",
        UsbLinkStatus.Failed => "usb_failed",
        _ => "usb_nodevice",
    });

    /// <summary>Cómo activar la depuración USB: solo hace falta si aún no hay un teléfono listo.</summary>
    public bool UsbShowGuide => _usb.Status is UsbLinkStatus.NoDevice or UsbLinkStatus.Unauthorized or UsbLinkStatus.Offline;

    /// <summary>Si adb falla, se ofrece el comando de siempre para hacerlo a mano.</summary>
    public bool UsbShowManual => _usb.Status is UsbLinkStatus.Failed or UsbLinkStatus.Unavailable;

    public bool UsbShowRetry => _usb.Status is UsbLinkStatus.AppMissing or UsbLinkStatus.Failed;

    public string UsbGuideText => _localizer.Get("usb_guide");
    public string UsbManualHint => _localizer.Get("usb_manual");
    public string UsbCommandText => $"adb reverse tcp:{Port} tcp:{Port}";
    public string CopyUsbLabel => _localizer.Get(_copiedCommandTicks > 0 ? "action_copied" : "usb_copy");
    public ICommand CopyUsbCommand { get; }
    public ICommand UsbRetryCommand { get; }

    // ---- Funciones, nivel y detalles -----------------------------------------------------------------

    public IReadOnlyList<FeatureCardViewModel> HomeFeatures { get; }
    public IReadOnlyList<FeatureCardViewModel> Features { get; }

    /// <summary>Alto (px) de cada barra del medidor, de la más antigua a la más reciente.</summary>
    public double[] LevelBars { get => _levelBars; private set => Set(ref _levelBars, value); }

    public bool IsDetailsOpen { get => _isDetailsOpen; set => Set(ref _isDetailsOpen, value); }
    public IReadOnlyList<TechRow> TechRows { get => _techRows; private set => Set(ref _techRows, value); }

    // ---- Acciones ------------------------------------------------------------------------------------

    public void Start()
    {
        if (_service.IsRunning) return;
        RefreshAddresses();
        try
        {
            _service.Start();
            _error = StartError.None;
            _usb.StartTracking();
            _usb.SetTransmitting(true);
        }
        catch (SocketException ex) when (ex.SocketErrorCode == SocketError.AddressAlreadyInUse)
        {
            Fail(StartError.PortInUse, ex.Message);
        }
        catch (Exception ex)
        {
            Fail(StartError.Failed, ex.Message);
        }
        Tick();
        RefreshStatus();
    }

    public async Task StopAsync()
    {
        _usb.SetTransmitting(false);
        await _service.StopAsync();
        _error = StartError.None;
        _level = 0;
        Array.Clear(_history);
        Tick();
        RefreshStatus();
    }

    /// <summary>Llamado por el temporizador de la ventana: refresca contadores, medidor y avisos.</summary>
    public void Tick()
    {
        _stats = _service.Stats;
        _level = Math.Max(_stats.PeakLevel, _level * LevelDecay);

        Array.Copy(_history, 1, _history, 0, LevelBarCount - 1);
        _history[^1] = _level;
        LevelBars = _history.Select(v => MinBar + Math.Sqrt(Math.Clamp(v, 0, 1)) * BarRange).ToArray();

        if (_copiedAddressTicks > 0 && --_copiedAddressTicks == 0) Raise(nameof(CopyAddressLabel));
        if (_copiedCommandTicks > 0 && --_copiedCommandTicks == 0) Raise(nameof(CopyUsbLabel));

        TechRows = BuildTechRows();
        if (StatusKind != _shownKind) RefreshStatus();
    }

    public void Dispose()
    {
        _service.Status -= OnStatus;
        _service.ClientChanged -= OnClientChanged;
        _usb.Changed -= OnUsbChanged;
    }

    // ---- Internos ------------------------------------------------------------------------------------

    private async Task ToggleAsync()
    {
        if (_service.IsRunning) await StopAsync();
        else Start();
    }

    private void Fail(StartError error, string detail)
    {
        _error = error;
        _lastEvent = detail;
        // Task.Run saca la espera del contexto de la interfaz: aunque StopAsync capture el contexto, no hay interbloqueo.
        Task.Run(() => _service.StopAsync()).GetAwaiter().GetResult();
    }

    private void OnStatus(string message) => _post(() => { _lastEvent = message; });

    private void OnUsbChanged() => _post(() =>
    {
        Raise(nameof(UsbStatus));
        Raise(nameof(UsbStatusText));
        Raise(nameof(UsbShowGuide));
        Raise(nameof(UsbShowManual));
        Raise(nameof(UsbShowRetry));
        TechRows = BuildTechRows();
    });

    // Solo refresca estadísticas y estado: avanzar el medidor y las cuentas atrás es cosa del temporizador.
    private void OnClientChanged(string? endpoint) => _post(() =>
    {
        _stats = _service.Stats;
        TechRows = BuildTechRows();
        RefreshStatus();
    });

    private void RefreshAddresses()
    {
        _addresses = _addressProvider.GetAddresses();
        Raise(nameof(AddressText));
        Raise(nameof(AddressHint));
        Raise(nameof(HasOtherAddresses));
        Raise(nameof(OtherAddresses));
        Raise(nameof(UsbCommandText));
        (CopyAddressCommand as RelayCommand)?.RaiseCanExecuteChanged();
    }

    private void CopyAddress()
    {
        if (_addresses.Count == 0) return;
        _clipboard.SetText($"{_addresses[0].Address}:{Port}");
        _copiedAddressTicks = CopiedTicks;
        Raise(nameof(CopyAddressLabel));
    }

    private void CopyUsbCommandText()
    {
        _clipboard.SetText(UsbCommandText);
        _copiedCommandTicks = CopiedTicks;
        Raise(nameof(CopyUsbLabel));
    }

    private void RefreshStatus()
    {
        _shownKind = StatusKind;
        Raise(nameof(StatusKind));
        Raise(nameof(StatusTitle));
        Raise(nameof(StatusBody));
        Raise(nameof(IsTransmitting));
        Raise(nameof(PrimaryLabel));
        RefreshCards();
    }

    /// <summary>Tras cambiar de idioma: todo texto que sale del ViewModel se vuelve a pedir.</summary>
    private void RefreshTexts()
    {
        RefreshCards();
        Raise(string.Empty);
        TechRows = BuildTechRows();
    }

    private void RefreshCards()
    {
        foreach (var card in _cards)
        {
            card.Title = _localizer.Get(card.Entry.TitleKey);
            if (card.Entry.Id == ToolCatalog.SpeakerId)
            {
                card.Description = _localizer.Get(StatusKind switch
                {
                    StatusKind.Active => "feature_speaker_active",
                    StatusKind.Waiting => "feature_speaker_waiting",
                    _ => "feature_speaker_idle",
                });
                card.ShowLevel = StatusKind is StatusKind.Active or StatusKind.Waiting;
            }
            else
            {
                card.Description = _localizer.Get(card.Entry.SoonKey);
            }
        }
    }

    private IReadOnlyList<TechRow> BuildTechRows()
    {
        var format = AudioStreamFormat.Default;
        string channels = _localizer.Get(format.Channels == 1 ? "word_mono" : "word_stereo");
        var culture = _localizer.Language.Culture();
        string none = _localizer.Get("tech_none");
        return new[]
        {
            new TechRow(_localizer.Get("tech_device"), _localizer.Get("tech_device_value")),
            new TechRow(_localizer.Get("tech_format"),
                _localizer.Format("tech_format_value", format.SampleRate / 1000, channels, format.BitsPerSample)),
            new TechRow(_localizer.Get("tech_phones"), (_stats.HasClient ? 1 : 0).ToString(culture)),
            new TechRow(_localizer.Get("tech_sent"), _stats.PacketsSent.ToString("N0", culture)),
            new TechRow(_localizer.Get("tech_dropped"), _stats.PacketsDropped.ToString("N0", culture)),
            new TechRow(_localizer.Get("tech_data"), $"{(_stats.BytesSent / 1024.0 / 1024.0).ToString("F1", culture)} MB"),
            new TechRow(_localizer.Get("tech_port"), Port.ToString(culture)),
            new TechRow(_localizer.Get("tech_usb"), _usb.Detail is { Length: > 0 } d ? $"{UsbStatusText} ({d})" : UsbStatusText),
            new TechRow(_localizer.Get("tech_last_event"), _lastEvent.Length == 0 ? none : _lastEvent),
        };
    }

    private void SaveSettings()
    {
        try
        {
            _store.Save(new AppSettings(_theme, _languageChoice));
        }
        catch (IOException ex)
        {
            // La preferencia sigue aplicada en esta sesión; el motivo queda en «Detalles técnicos».
            _lastEvent = $"settings: {ex.Message}";
        }
    }
}
