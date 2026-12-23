using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using PhoneBridge.Application;

namespace PhoneBridge.Infrastructure;

/// <summary>
/// Habla el protocolo de texto del servidor adb (<c>127.0.0.1:5037</c>) para vigilar el teléfono, abrir
/// <c>adb reverse</c> y lanzar la app. Se usa el <c>adb.exe</c> incluido <b>solo</b> para arrancar un servidor si no
/// hay ninguno, así no se reinicia el de Android Studio (que puede ser de otra versión).
/// </summary>
public sealed class AdbUsbBridge : IUsbBridge
{
    /// <summary>Actividad del teléfono que recibe la orden de conexión (ver <c>AutoConnect.kt</c>).</summary>
    public const string PhoneActivity = "com.phonebridge/.presentation.MainActivity";

    private static readonly TimeSpan OperationTimeout = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(2);

    private readonly string _adbPath;
    private readonly int _serverPort;
    private readonly CancellationTokenSource _cts = new();
    private readonly object _gate = new();
    private Task? _tracker;
    private bool _startedServer;
    private UsbDevice _device = new(UsbDeviceKind.NoDevice);

    public AdbUsbBridge(string adbPath, int serverPort = 5037)
    {
        _adbPath = adbPath;
        _serverPort = serverPort;
    }

    public static string DefaultAdbPath() => Path.Combine(AppContext.BaseDirectory, "adb", "adb.exe");

    public UsbDevice Device { get { lock (_gate) return _device; } }

    public event Action<UsbDevice>? DeviceChanged;

    public void StartTracking()
    {
        lock (_gate) _tracker ??= Task.Run(() => TrackAsync(_cts.Token));
    }

    // ---- Vigilancia de dispositivos -----------------------------------------------------------------

    private async Task TrackAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var client = await ConnectToServerAsync(ct).ConfigureAwait(false);
                var stream = client.GetStream();
                await SendAsync(stream, "host:track-devices", ct).ConfigureAwait(false);
                await ExpectOkayAsync(stream, ct).ConfigureAwait(false);
                while (true) Publish(ParseDevices(await ReadBlockAsync(stream, ct).ConfigureAwait(false)));
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex) when (ex is IOException or SocketException or InvalidDataException or FileNotFoundException
                                           or TimeoutException or System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                Publish(new UsbDevice(UsbDeviceKind.Unavailable, Detail: ex.Message));
            }

            try { await Task.Delay(RetryDelay, ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { return; }
        }
    }

    /// <summary>Elige el estado que importa: un teléfono listo gana a uno sin autorizar, y este a uno sin respuesta.</summary>
    public static UsbDevice ParseDevices(string block)
    {
        string? ready = null;
        bool unauthorized = false, offline = false;
        foreach (var line in block.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = line.Split('\t', StringSplitOptions.TrimEntries);
            if (parts.Length < 2) continue;
            switch (parts[1])
            {
                case "device": ready ??= parts[0]; break;
                case "unauthorized": unauthorized = true; break;
                case "offline": offline = true; break;
            }
        }
        if (ready is not null) return new UsbDevice(UsbDeviceKind.Ready, ready);
        if (unauthorized) return new UsbDevice(UsbDeviceKind.Unauthorized);
        if (offline) return new UsbDevice(UsbDeviceKind.Offline);
        return new UsbDevice(UsbDeviceKind.NoDevice);
    }

    private void Publish(UsbDevice device)
    {
        lock (_gate)
        {
            if (_device == device) return;
            _device = device;
        }
        DeviceChanged?.Invoke(device);
    }

    // ---- Túnel y lanzamiento ------------------------------------------------------------------------

    public async Task<UsbLaunchResult> ConnectAsync(string serial, int port, CancellationToken ct = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct, _cts.Token);
        timeout.CancelAfter(OperationTimeout);
        try
        {
            await OpenReverseAsync(serial, port, timeout.Token).ConfigureAwait(false);
            return await LaunchAppAsync(serial, port, timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested && !_cts.IsCancellationRequested)
        {
            throw new TimeoutException("adb no respondió a tiempo.");
        }
        catch (SocketException ex)
        {
            throw new IOException(ex.Message, ex);
        }
    }

    private async Task OpenReverseAsync(string serial, int port, CancellationToken ct)
    {
        using var client = await ConnectToServerAsync(ct).ConfigureAwait(false);
        var stream = client.GetStream();
        await SendAsync(stream, $"host:transport:{serial}", ct).ConfigureAwait(false);
        await ExpectOkayAsync(stream, ct).ConfigureAwait(false);
        await SendAsync(stream, $"reverse:forward:tcp:{port};tcp:{port}", ct).ConfigureAwait(false);
        await ExpectOkayAsync(stream, ct).ConfigureAwait(false); // el teléfono acepta la regla
        // Algunas versiones de adbd confirman por segunda vez; si la conexión ya se cerró, es normal.
        await TryReadOptionalOkayAsync(stream, ct).ConfigureAwait(false);
    }

    private async Task<UsbLaunchResult> LaunchAppAsync(string serial, int port, CancellationToken ct)
    {
        using var client = await ConnectToServerAsync(ct).ConfigureAwait(false);
        var stream = client.GetStream();
        await SendAsync(stream, $"host:transport:{serial}", ct).ConfigureAwait(false);
        await ExpectOkayAsync(stream, ct).ConfigureAwait(false);
        await SendAsync(stream,
            $"shell:am start -n {PhoneActivity} --ez pb.autoconnect true --es pb.host 127.0.0.1 --ei pb.port {port}", ct)
            .ConfigureAwait(false);
        await ExpectOkayAsync(stream, ct).ConfigureAwait(false);

        var output = await ReadToEndAsync(stream, ct).ConfigureAwait(false);
        if (output.Contains("does not exist", StringComparison.OrdinalIgnoreCase)
            || output.Contains("Error type 3", StringComparison.OrdinalIgnoreCase)
            || output.Contains("Unable to resolve Intent", StringComparison.OrdinalIgnoreCase))
            return UsbLaunchResult.AppNotInstalled;
        if (output.Contains("Error", StringComparison.OrdinalIgnoreCase))
            throw new IOException(output.Trim());
        return UsbLaunchResult.Launched;
    }

    // ---- Servidor adb --------------------------------------------------------------------------------

    private async Task<TcpClient> ConnectToServerAsync(CancellationToken ct)
    {
        try
        {
            return await ConnectOnceAsync(ct).ConfigureAwait(false);
        }
        catch (SocketException)
        {
            // No hay servidor adb: se arranca el incluido (y se detendrá al cerrar, porque lo arrancamos nosotros).
        }

        await StartServerAsync(ct).ConfigureAwait(false);
        return await ConnectOnceAsync(ct).ConfigureAwait(false);
    }

    private async Task<TcpClient> ConnectOnceAsync(CancellationToken ct)
    {
        var client = new TcpClient { NoDelay = true };
        try
        {
            await client.ConnectAsync(IPAddress.Loopback, _serverPort, ct).ConfigureAwait(false);
            return client;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    private async Task StartServerAsync(CancellationToken ct)
    {
        if (!File.Exists(_adbPath)) throw new FileNotFoundException("No se encontró adb en " + _adbPath);
        var info = new ProcessStartInfo(_adbPath, $"-P {_serverPort} start-server")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        using var process = Process.Start(info) ?? throw new InvalidOperationException("No se pudo iniciar adb.");
        // adb deja su servidor como proceso hijo con las salidas heredadas: no se espera a que se cierren, solo al propio comando.
        await process.WaitForExitAsync(ct).ConfigureAwait(false);
        lock (_gate) _startedServer = true;
    }

    // ---- Protocolo de texto ---------------------------------------------------------------------------

    private static async Task SendAsync(NetworkStream stream, string payload, CancellationToken ct)
    {
        var bytes = Encoding.ASCII.GetBytes($"{payload.Length:x4}{payload}");
        await stream.WriteAsync(bytes, ct).ConfigureAwait(false);
    }

    private static async Task ExpectOkayAsync(NetworkStream stream, CancellationToken ct)
    {
        var status = Encoding.ASCII.GetString(await ReadExactAsync(stream, 4, ct).ConfigureAwait(false));
        if (status == "OKAY") return;
        if (status == "FAIL") throw new IOException(await ReadBlockAsync(stream, ct).ConfigureAwait(false));
        throw new InvalidDataException("Respuesta inesperada de adb: " + status);
    }

    private static async Task TryReadOptionalOkayAsync(NetworkStream stream, CancellationToken ct)
    {
        using var shortWait = CancellationTokenSource.CreateLinkedTokenSource(ct);
        shortWait.CancelAfter(TimeSpan.FromMilliseconds(500));
        try { await ExpectOkayAsync(stream, shortWait.Token).ConfigureAwait(false); }
        catch (Exception ex) when (ex is OperationCanceledException or EndOfStreamException or IOException)
        {
            if (ct.IsCancellationRequested) throw;
            // Sin segunda confirmación: la regla ya se aceptó con la primera.
        }
    }

    private static async Task<string> ReadBlockAsync(NetworkStream stream, CancellationToken ct)
    {
        var header = Encoding.ASCII.GetString(await ReadExactAsync(stream, 4, ct).ConfigureAwait(false));
        if (!int.TryParse(header, System.Globalization.NumberStyles.HexNumber, null, out var length) || length < 0)
            throw new InvalidDataException("Longitud inválida de adb: " + header);
        return Encoding.UTF8.GetString(await ReadExactAsync(stream, length, ct).ConfigureAwait(false));
    }

    private static async Task<string> ReadToEndAsync(NetworkStream stream, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, ct).ConfigureAwait(false);
        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    private static async Task<byte[]> ReadExactAsync(NetworkStream stream, int count, CancellationToken ct)
    {
        var buffer = new byte[count];
        int read = 0;
        while (read < count)
        {
            int n = await stream.ReadAsync(buffer.AsMemory(read), ct).ConfigureAwait(false);
            if (n == 0) throw new EndOfStreamException("adb cerró la conexión.");
            read += n;
        }
        return buffer;
    }

    // ---- Cierre -----------------------------------------------------------------------------------------

    public void Dispose()
    {
        _cts.Cancel();
        bool kill;
        lock (_gate) kill = _startedServer;
        if (kill) KillServer();
        _cts.Dispose();
    }

    /// <summary>Solo si lo arrancamos nosotros: así no se corta el servidor de Android Studio.</summary>
    private void KillServer()
    {
        try
        {
            var info = new ProcessStartInfo(_adbPath, $"-P {_serverPort} kill-server")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            using var process = Process.Start(info);
            process?.WaitForExit(5000);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // Mejor esfuerzo: si no se puede parar, el servidor queda y adb lo gestionará.
        }
    }
}
