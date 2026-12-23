using PhoneBridge.Application;
using PhoneBridge.Desktop.Localization;
using PhoneBridge.Desktop.Services;
using PhoneBridge.Domain;

namespace PhoneBridge.Tests.App;

internal sealed class FakeTransport : IPacketTransport
{
    public Exception? StartError;
    public bool IsRunning { get; private set; }
    public int Port { get; private set; }
    public bool HasClient { get; set; }
    public string? ClientEndpoint { get; set; }
    public long PacketsSent { get; set; }
    public long BytesSent { get; set; }
    public long PacketsDropped { get; set; }
    public event Action<string>? StatusChanged;
    public event Action<string?>? ClientChanged;

    public void Start(int port)
    {
        if (StartError is not null) throw StartError;
        IsRunning = true;
        Port = port;
        StatusChanged?.Invoke("listening");
    }

    public Task StopAsync() { IsRunning = false; return Task.CompletedTask; }
    public void Publish(byte[] packet) { }
    public void Dispose() { }
    public void RaiseClient(string? endpoint) { HasClient = endpoint is not null; ClientEndpoint = endpoint; ClientChanged?.Invoke(endpoint); }
}

internal sealed class SilentCapture : ICaptureSource
{
    public event Action<byte[], int, CaptureFormat>? DataAvailable { add { } remove { } }
    public event Action<Exception?>? Stopped { add { } remove { } }
    public CaptureFormat? Format => new(48000, 2, 16, false);
    public void Start() { }
    public void Stop() { }
    public void Dispose() { }
}

internal sealed class FailingCapture : ICaptureSource
{
    public event Action<byte[], int, CaptureFormat>? DataAvailable { add { } remove { } }
    public event Action<Exception?>? Stopped { add { } remove { } }
    public CaptureFormat? Format => null;
    public void Start() => throw new InvalidOperationException("sin dispositivo");
    public void Stop() { }
    public void Dispose() { }
}

internal sealed class NoConverterFactory : IPcmConverterFactory
{
    public IPcmConverter Create(CaptureFormat source) => throw new NotSupportedException();
}

internal sealed class FakeAddresses : ILocalAddressProvider
{
    public List<LocalAddress> Addresses = new() { new("192.168.1.20", "Wi-Fi", true, false) };
    public IReadOnlyList<LocalAddress> GetAddresses() => Addresses;
}

internal sealed class FakeSettingsStore : ISettingsStore
{
    public AppSettings? Saved;
    public Exception? SaveError;
    public AppSettings Load() => Saved ?? new AppSettings();
    public void Save(AppSettings settings)
    {
        if (SaveError is not null) throw SaveError;
        Saved = settings;
    }
}

/// <summary>Devuelve «idioma:clave» para ver qué idioma y qué clave se pidieron.</summary>
internal sealed class FakeLocalizer : ILocalizer
{
    public AppLanguage Language { get; private set; } = AppLanguage.Spanish;
    public void SetLanguage(AppLanguage language) => Language = language;
    public string Get(string key) => $"{Language.Tag()}:{key}";
    public string Format(string key, params object[] args) => $"{Language.Tag()}:{key}({string.Join(",", args)})";
}

internal sealed class FakeTheme : IThemeService
{
    public List<ThemeMode> Applied = new();
    public void Apply(ThemeMode mode) => Applied.Add(mode);
}

internal sealed class FakeClipboard : IClipboardService
{
    public List<string> Texts = new();
    public void SetText(string text) => Texts.Add(text);
}

internal sealed class FakeUsbBridge : IUsbBridge
{
    public UsbDevice Device { get; private set; } = new(UsbDeviceKind.NoDevice);
    public event Action<UsbDevice>? DeviceChanged;
    public int Tracking;
    public readonly List<(string Serial, int Port)> Connects = new();
    public Func<Task<UsbLaunchResult>> OnConnect = () => Task.FromResult(UsbLaunchResult.Launched);

    public void StartTracking() => Tracking++;

    public Task<UsbLaunchResult> ConnectAsync(string serial, int port, CancellationToken ct = default)
    {
        lock (Connects) Connects.Add((serial, port));
        return OnConnect();
    }

    public void Set(UsbDevice device) { Device = device; DeviceChanged?.Invoke(device); }
    public void Dispose() { }
}
