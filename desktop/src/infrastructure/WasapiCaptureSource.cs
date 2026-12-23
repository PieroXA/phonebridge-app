using NAudio.CoreAudioApi;
using NAudio.Wave;
using PhoneBridge.Application;
using PhoneBridge.Domain;

namespace PhoneBridge.Infrastructure;

/// <summary>
/// Adaptador del puerto <see cref="ICaptureSource"/> sobre WASAPI loopback (NAudio): captura el
/// audio que Windows envía al dispositivo de salida predeterminado. Solo captura; no convierte.
/// No se reutiliza tras Stop(): se crea otro.
/// </summary>
public sealed class WasapiCaptureSource : ICaptureSource
{
    // KSDATAFORMAT_SUBTYPE_IEEE_FLOAT de WAVEFORMATEXTENSIBLE.
    private static readonly Guid KsFormatIeeeFloat = new("00000003-0000-0010-8000-00aa00389b71");

    private WasapiLoopbackCapture? _capture;
    private volatile bool _stopRequested;

    public event Action<byte[], int, CaptureFormat>? DataAvailable;
    public event Action<Exception?>? Stopped;

    public CaptureFormat? Format => _capture is null ? null : ToCaptureFormat(_capture.WaveFormat);

    /// <summary>Traduce el formato de NAudio al tipo neutral del dominio (incluye WAVEFORMATEXTENSIBLE).</summary>
    public static CaptureFormat ToCaptureFormat(WaveFormat f)
    {
        bool isFloat = f is WaveFormatExtensible ext
            ? ext.SubFormat == KsFormatIeeeFloat
            : f.Encoding == WaveFormatEncoding.IeeeFloat;
        return new CaptureFormat(f.SampleRate, f.Channels, f.BitsPerSample, isFloat);
    }

    public void Start()
    {
        if (_capture is not null) throw new InvalidOperationException("La captura ya fue iniciada.");

        var capture = new WasapiLoopbackCapture();
        var format = ToCaptureFormat(capture.WaveFormat);
        capture.DataAvailable += (_, e) =>
        {
            if (!_stopRequested && e.BytesRecorded > 0)
                DataAvailable?.Invoke(e.Buffer, e.BytesRecorded, format);
        };
        capture.RecordingStopped += (_, e) =>
        {
            if (!_stopRequested) Stopped?.Invoke(e.Exception);
        };

        _capture = capture;
        try
        {
            capture.StartRecording();
        }
        catch
        {
            _capture = null;
            capture.Dispose();
            throw;
        }
    }

    public void Stop()
    {
        _stopRequested = true;
        var capture = _capture;
        _capture = null;
        if (capture is null) return;
        try { capture.StopRecording(); } catch { /* ya detenida o dispositivo invalidado */ }
        try { capture.Dispose(); } catch { }
    }

    public void Dispose() => Stop();
}
