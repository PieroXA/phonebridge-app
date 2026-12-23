namespace PhoneBridge.Application;

// Conexión USB automática (INI-05): el PC detecta el teléfono, abre el túnel y abre la app del teléfono.

/// <summary>Estado del teléfono visto por USB.</summary>
public enum UsbDeviceKind
{
    NoDevice,
    /// <summary>Conectado, pero falta aceptar «¿Permitir depuración USB?» en el teléfono.</summary>
    Unauthorized,
    /// <summary>El sistema lo ve pero no responde (cable, puerto o reinicio de adb).</summary>
    Offline,
    Ready,
    /// <summary>No hay adb utilizable (no se encontró o no pudo arrancar).</summary>
    Unavailable,
}

public readonly record struct UsbDevice(UsbDeviceKind Kind, string? Serial = null, string? Detail = null);

public enum UsbLaunchResult { Launched, AppNotInstalled }

/// <summary>Puerto hacia adb (lo implementa <c>AdbUsbBridge</c>). Nada de tipos de plataforma.</summary>
public interface IUsbBridge : IDisposable
{
    UsbDevice Device { get; }

    /// <summary>Se invoca desde un hilo del adaptador cada vez que cambia el estado del teléfono.</summary>
    event Action<UsbDevice>? DeviceChanged;

    /// <summary>Empieza a vigilar los dispositivos (arranca un servidor adb si no hay ninguno). Idempotente.</summary>
    void StartTracking();

    /// <summary>Abre el túnel <c>adb reverse</c> hacia <paramref name="port"/> y abre la app del teléfono con la orden de conexión.</summary>
    /// <exception cref="IOException">Si adb falla (se muestra su motivo).</exception>
    Task<UsbLaunchResult> ConnectAsync(string serial, int port, CancellationToken ct = default);
}

/// <summary>Lo que ve el usuario del enlace por USB.</summary>
public enum UsbLinkStatus
{
    NoDevice,
    Unauthorized,
    Offline,
    Unavailable,
    /// <summary>Teléfono listo; falta iniciar la transmisión para conectarlo.</summary>
    DeviceReady,
    Connecting,
    Linked,
    AppMissing,
    Failed,
}

/// <summary>
/// Caso de uso: mientras haya transmisión y un teléfono listo, abre el túnel y la app del teléfono; si se
/// desconecta y vuelve a conectar el cable, lo repite solo. No sabe nada de adb.
/// </summary>
public sealed class UsbLink : IDisposable
{
    private readonly IUsbBridge _bridge;
    private readonly int _port;
    private readonly object _gate = new();
    private UsbDevice _device;
    private bool _transmitting;
    private string? _linkedSerial;
    private int _epoch; // sube con cada cambio: descarta resultados de intentos viejos
    private bool _disposed;

    public UsbLink(IUsbBridge bridge, int port)
    {
        _bridge = bridge;
        _port = port;
        _device = bridge.Device;
        Status = Map(_device);
        _bridge.DeviceChanged += OnDeviceChanged;
    }

    public UsbLinkStatus Status { get; private set; }

    /// <summary>Motivo técnico del último fallo (solo se muestra en «Detalles técnicos»).</summary>
    public string? Detail { get; private set; }

    public event Action? Changed;

    /// <summary>Empieza a vigilar el teléfono. Se llama al abrir «Usar USB» o al iniciar la transmisión.</summary>
    public void StartTracking() => _bridge.StartTracking();

    /// <summary>Indica si el servidor de audio está en marcha: solo entonces se conecta el teléfono.</summary>
    public void SetTransmitting(bool transmitting)
    {
        lock (_gate)
        {
            _transmitting = transmitting;
            if (!transmitting) _linkedSerial = null; // al volver a iniciar se repite la orden (es inocua si ya está conectado)
        }
        Evaluate();
    }

    /// <summary>Reintenta tras «app no instalada» o un fallo (p. ej. después de instalar la app).</summary>
    public void Retry()
    {
        lock (_gate) { _linkedSerial = null; }
        Evaluate();
    }

    private void OnDeviceChanged(UsbDevice device)
    {
        lock (_gate)
        {
            _device = device;
            _linkedSerial = null; // un cambio de dispositivo (cable fuera y dentro) obliga a repetir el túnel
        }
        Evaluate();
    }

    private void Evaluate()
    {
        string? serialToConnect = null;
        int epoch;
        lock (_gate)
        {
            if (_disposed) return;
            epoch = ++_epoch;
            if (_device.Kind != UsbDeviceKind.Ready)
            {
                SetStatus(Map(_device), _device.Detail);
            }
            else if (!_transmitting)
            {
                SetStatus(UsbLinkStatus.DeviceReady, null);
            }
            else if (_linkedSerial == _device.Serial && _linkedSerial is not null)
            {
                SetStatus(UsbLinkStatus.Linked, null);
            }
            else
            {
                SetStatus(UsbLinkStatus.Connecting, null);
                serialToConnect = _device.Serial;
            }
        }
        Changed?.Invoke();
        if (serialToConnect is not null) _ = Task.Run(() => ConnectAsync(serialToConnect, epoch));
    }

    private async Task ConnectAsync(string serial, int epoch)
    {
        UsbLinkStatus result;
        string? detail = null;
        try
        {
            var launched = await _bridge.ConnectAsync(serial, _port).ConfigureAwait(false);
            result = launched == UsbLaunchResult.Launched ? UsbLinkStatus.Linked : UsbLinkStatus.AppMissing;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or TimeoutException or OperationCanceledException)
        {
            result = UsbLinkStatus.Failed;
            detail = ex.Message;
        }

        lock (_gate)
        {
            if (_disposed || epoch != _epoch) return; // el estado cambió mientras tanto: este resultado ya no vale
            if (result == UsbLinkStatus.Linked) _linkedSerial = serial;
            SetStatus(result, detail);
        }
        Changed?.Invoke();
    }

    private void SetStatus(UsbLinkStatus status, string? detail)
    {
        Status = status;
        Detail = detail;
    }

    private static UsbLinkStatus Map(UsbDevice device) => device.Kind switch
    {
        UsbDeviceKind.Unauthorized => UsbLinkStatus.Unauthorized,
        UsbDeviceKind.Offline => UsbLinkStatus.Offline,
        UsbDeviceKind.Unavailable => UsbLinkStatus.Unavailable,
        UsbDeviceKind.Ready => UsbLinkStatus.DeviceReady,
        _ => UsbLinkStatus.NoDevice,
    };

    public void Dispose()
    {
        lock (_gate) { _disposed = true; }
        _bridge.DeviceChanged -= OnDeviceChanged;
        _bridge.Dispose();
    }
}
