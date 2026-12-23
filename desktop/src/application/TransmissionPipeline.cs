using System.Diagnostics;
using PhoneBridge.Domain;

namespace PhoneBridge.Application;

/// <summary>
/// Une captura → conversión → empaquetado y entrega paquetes listos para el transporte.
///
/// Dos responsabilidades añadidas respecto a una simple tubería:
///  1. WASAPI loopback no entrega NADA mientras Windows no reproduce sonido. Si el receptor no
///     recibe datos no puede distinguir "silencio" de "conexión muerta". Cuando no llega audio
///     durante <see cref="IdleThreshold"/>, el pipeline genera silencio al ritmo del reloj de
///     pared, así el flujo es continuo y la desconexión se detecta rápido.
///  2. Si el dispositivo de salida cambia (auriculares, HDMI…) WASAPI detiene la captura; el
///     pipeline la reinicia sobre el nuevo dispositivo con un conversor nuevo.
/// </summary>
public sealed class TransmissionPipeline : IDisposable
{
    public static readonly TimeSpan IdleThreshold = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan RestartDelay = TimeSpan.FromMilliseconds(750);

    private readonly object _gate = new();
    private readonly AudioStreamFormat _outFormat = AudioStreamFormat.Default;

    private readonly Func<ICaptureSource> _captureFactory;
    private readonly IPcmConverterFactory _converterFactory;
    private ICaptureSource? _capture;
    private IPcmConverter? _converter;
    private CaptureFormat? _converterSource;
    private AudioPacketizer? _packetizer;
    private CancellationTokenSource? _cts;
    private Task? _idleTask;

    private long _lastDataTicks;
    private bool _idle;
    private long _idleStartTicks;
    private long _idleFramesSent;
    private string? _lastError;
    private volatile float _peak;

    public TransmissionPipeline(Func<ICaptureSource> captureFactory, IPcmConverterFactory converterFactory)
    {
        _captureFactory = captureFactory;
        _converterFactory = converterFactory;
    }

    /// <summary>Un paquete (cabecera + PCM) está listo. Se invoca bajo un lock: debe ser rápido.</summary>
    public event Action<byte[]>? PacketReady;

    /// <summary>Estado legible para la UI (puede invocarse desde cualquier hilo).</summary>
    public event Action<string>? Status;

    public bool IsRunning => _cts is not null;

    /// <summary>Nivel pico (0..1) del último bloque capturado; 0 si hay silencio.</summary>
    public float PeakLevel => _peak;

    public void Start()
    {
        if (_cts is not null) return;

        _cts = new CancellationTokenSource();
        _packetizer = new AudioPacketizer(_outFormat, p => PacketReady?.Invoke(p));
        _lastDataTicks = Stopwatch.GetTimestamp();
        _idle = false;
        _lastError = null;

        try
        {
            StartCapture();
        }
        catch
        {
            Stop(); // no dejar el pipeline a medias; la excepción llega al llamador
            throw;
        }
        var token = _cts.Token;
        _idleTask = Task.Run(() => IdleLoopAsync(token));
    }

    public void Stop()
    {
        var cts = _cts;
        if (cts is null) return;
        _cts = null;
        cts.Cancel();

        ICaptureSource? capture;
        lock (_gate)
        {
            capture = _capture;
            _capture = null;
            _converter = null;
            _converterSource = null;
        }
        capture?.Dispose();

        try { _idleTask?.Wait(1000); } catch { /* cancelación */ }
        _idleTask = null;
        cts.Dispose();
        _peak = 0;
    }

    public void Dispose() => Stop();

    private void StartCapture()
    {
        var capture = _captureFactory();
        capture.DataAvailable += OnData;
        capture.Stopped += ex => OnCaptureStopped(capture, ex);
        lock (_gate)
        {
            _capture = capture;            // antes de Start(): Stopped podría dispararse enseguida
            _converter = null;             // dispositivo nuevo = resampleador nuevo, sin arrastrar estado
            _converterSource = null;
        }
        try
        {
            capture.Start();
        }
        catch
        {
            lock (_gate) { if (ReferenceEquals(_capture, capture)) _capture = null; }
            capture.Dispose();
            throw;
        }
        Status?.Invoke($"Capturando audio del sistema ({capture.Format?.SampleRate} Hz, {capture.Format?.Channels} canales)");
    }

    private void OnData(byte[] buffer, int count, CaptureFormat format)
    {
        try
        {
            lock (_gate)
            {
                if (_cts is null || _packetizer is null) return;

                // El formato puede cambiar si el dispositivo se reinicia: conversor nuevo.
                if (_converter is null || _converterSource != format)
                {
                    _converter = _converterFactory.Create(format);
                    _converterSource = format;
                }

                var pcm = _converter.Convert(buffer.AsSpan(0, count));
                _peak = _converter.LastPeak;
                _packetizer.Append(pcm);
                _lastDataTicks = Stopwatch.GetTimestamp();
                _idle = false;
                _lastError = null;
            }
        }
        catch (Exception ex)
        {
            ReportError($"Error de audio: {ex.Message}");
        }
    }

    private void OnCaptureStopped(ICaptureSource source, Exception? ex)
    {
        var cts = _cts;
        if (cts is null) return;
        lock (_gate)
        {
            if (!ReferenceEquals(_capture, source)) return; // captura ya reemplazada
            _capture = null;
        }
        Status?.Invoke(ex is null
            ? "La captura se detuvo; reiniciando…"
            : $"Dispositivo de audio cambió ({ex.Message}); reiniciando…");
        _ = Task.Run(() => RestartCaptureAsync(source, cts.Token));
    }

    private async Task RestartCaptureAsync(ICaptureSource old, CancellationToken ct)
    {
        try { old.Dispose(); } catch { }
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(RestartDelay, ct).ConfigureAwait(false);
                StartCapture();
                return;
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex)
            {
                ReportError($"No se pudo reiniciar la captura: {ex.Message}");
            }
        }
    }

    private async Task IdleLoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(10));
        try
        {
            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
            {
                lock (_gate) PumpIdle();
            }
        }
        catch (OperationCanceledException) { }
    }

    // Debe llamarse bajo _gate.
    private void PumpIdle()
    {
        if (_packetizer is null) return;
        long now = Stopwatch.GetTimestamp();

        if (!_idle)
        {
            if (Stopwatch.GetElapsedTime(_lastDataTicks, now) < IdleThreshold) return;
            // El receptor ya consumió (o hizo underrun por) el hueco; el silencio se genera a
            // partir de ahora a ritmo real, de modo que su búfer no acumule latencia extra.
            _idle = true;
            _idleStartTicks = now;
            _idleFramesSent = 0;
            _peak = 0;
        }

        long target = (long)(Stopwatch.GetElapsedTime(_idleStartTicks, now).TotalSeconds * _outFormat.SampleRate);
        long toSend = target - _idleFramesSent;
        if (toSend <= 0) return;
        _idleFramesSent += toSend;
        _packetizer.AppendSilence((int)toSend);
    }

    private void ReportError(string message)
    {
        // Un fallo persistente se repetiría cada 10 ms: se informa solo una vez.
        if (_lastError == message) return;
        _lastError = message;
        Status?.Invoke(message);
    }
}
