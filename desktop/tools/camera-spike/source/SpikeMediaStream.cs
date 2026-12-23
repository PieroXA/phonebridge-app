using System.Diagnostics;
using System.Runtime.InteropServices;
using DirectN;

namespace PhoneBridge.CameraSpike;

/// <summary>Flujo de vídeo de la fuente: un hilo propio genera un fotograma cada 1/30 s y lo entrega con MEMediaSample.</summary>
public sealed class SpikeMediaStream : IMFMediaStream2
{
    private const uint MEStreamStarted = 202, MEStreamStopped = 208, MEMediaSample = 213;
    private const long SampleDuration100ns = 10_000_000L / TestPattern.FramesPerSecond;

    private readonly SpikeMediaSource _source;
    private readonly IMFStreamDescriptor _descriptor;
    private readonly IMFMediaEventQueue _queue;
    private readonly object _gate = new();
    private CancellationTokenSource? _running;
    private Thread? _thread;
    private _MF_STREAM_STATE _state = _MF_STREAM_STATE.MF_STREAM_STATE_STOPPED;
    private bool _shutdown;

    internal SpikeMediaStream(SpikeMediaSource source, IMFStreamDescriptor descriptor)
    {
        _source = source;
        _descriptor = descriptor;
        var hr = Functions.MFCreateEventQueue(out _queue);
        if (hr.IsError) Marshal.ThrowExceptionForHR((int)hr);
    }

    /// <summary>Formato que Frame Server dejó como tipo actual del primer flujo del descriptor de presentación.</summary>
    internal static PixelFormat ReadCurrentFormat(IMFPresentationDescriptor pd)
    {
        if (pd.GetStreamDescriptorByIndex(0, out _, out var sd).IsError) return PixelFormat.Nv12;
        if (sd.GetMediaTypeHandler(out var handler).IsError) return PixelFormat.Nv12;
        if (handler.GetCurrentMediaType(out var type).IsError) return PixelFormat.Nv12;
        if (type.GetGUID(MFConstants.MF_MT_SUBTYPE, out var subtype).IsError) return PixelFormat.Nv12;
        return subtype == MFConstants.MFVideoFormat_RGB32 ? PixelFormat.Rgb32 : PixelFormat.Nv12;
    }

    internal void Start(PixelFormat format)
    {
        lock (_gate)
        {
            if (_shutdown) return;
            StopGenerator();
            _running = new CancellationTokenSource();
            var token = _running.Token;
            _state = _MF_STREAM_STATE.MF_STREAM_STATE_RUNNING;
            var pv = new PROPVARIANT();
            _queue.QueueEventParamVar(MEStreamStarted, Guid.Empty, HRESULTS.S_OK, pv);
            _thread = new Thread(() => Generate(format, token)) { IsBackground = true, Name = "PhoneBridge.CameraSpike" };
            _thread.Start();
        }
    }

    internal void Stop()
    {
        lock (_gate)
        {
            if (_shutdown) return;
            StopGenerator();
            _state = _MF_STREAM_STATE.MF_STREAM_STATE_STOPPED;
            var pv = new PROPVARIANT();
            _queue.QueueEventParamVar(MEStreamStopped, Guid.Empty, HRESULTS.S_OK, pv);
        }
    }

    internal void Shutdown()
    {
        lock (_gate)
        {
            if (_shutdown) return;
            StopGenerator();
            _shutdown = true;
            _queue.Shutdown();
        }
    }

    private void StopGenerator()
    {
        _running?.Cancel();
        var thread = _thread;
        _thread = null;
        if (thread is not null && thread != Thread.CurrentThread) thread.Join(1000);
        _running?.Dispose();
        _running = null;
    }

    private void Generate(PixelFormat format, CancellationToken token)
    {
        SpikeLog.Write($"generador: arranca ({format})");
        int size = format == PixelFormat.Nv12 ? TestPattern.Nv12Size : TestPattern.Rgb32Size;
        var scratch = new byte[size];
        var clock = Stopwatch.StartNew();
        uint counter = 0;
        try
        {
            while (!token.IsCancellationRequested)
            {
                if (format == PixelFormat.Nv12) TestPattern.FillNv12(scratch, counter);
                else TestPattern.FillRgb32(scratch, counter);
                var sample = CreateSample(scratch, size);
                var hr = _queue.QueueEventParamUnk(MEMediaSample, Guid.Empty, HRESULTS.S_OK, sample);
                if (hr.IsError) { SpikeLog.Write($"MEMediaSample falló: 0x{(uint)hr:X8}"); break; }
                counter++;

                // Ritmo fijo de 30 fps contra un reloj propio (sin acumular deriva).
                long dueTicks = counter * Stopwatch.Frequency / TestPattern.FramesPerSecond;
                int waitMs = (int)((dueTicks - clock.ElapsedTicks) * 1000 / Stopwatch.Frequency);
                if (waitMs > 0) token.WaitHandle.WaitOne(waitMs);
            }
        }
        catch (Exception ex)
        {
            SpikeLog.Write($"generador falló: {ex}");
        }
        SpikeLog.Write($"generador: termina tras {counter} fotogramas");
    }

    private static unsafe IMFSample CreateSample(byte[] frame, int size)
    {
        Check(Functions.MFCreateMemoryBuffer((uint)size, out var buffer));
        Check(buffer.Lock(out var ptr, IntPtr.Zero, IntPtr.Zero));
        try { frame.AsSpan(0, size).CopyTo(new Span<byte>((void*)ptr, size)); }
        finally { buffer.Unlock(); }
        Check(buffer.SetCurrentLength((uint)size));

        Check(Functions.MFCreateSample(out var sample));
        Check(sample.AddBuffer(buffer));
        Check(sample.SetSampleTime(Functions.MFGetSystemTime())); // hora del sistema en unidades de 100 ns (QPC)
        Check(sample.SetSampleDuration(SampleDuration100ns));
        return sample;
    }

    private static void Check(HRESULT hr)
    {
        if (hr.IsError) Marshal.ThrowExceptionForHR((int)hr);
    }

    // --- IMFMediaEventGenerator
    public HRESULT GetEvent(uint dwFlags, out IMFMediaEvent ppEvent) => _queue.GetEvent(dwFlags, out ppEvent);
    public HRESULT BeginGetEvent(IMFAsyncCallback pCallback, object punkState) => _queue.BeginGetEvent(pCallback, punkState);
    public HRESULT EndGetEvent(IMFAsyncResult pResult, out IMFMediaEvent ppEvent) => _queue.EndGetEvent(pResult, out ppEvent);
    public HRESULT QueueEvent(uint met, Guid guidExtendedType, HRESULT hrStatus, PROPVARIANT pvValue)
    {
        return _queue.QueueEventParamVar(met, guidExtendedType, hrStatus, pvValue);
    }

    // --- IMFMediaStream
    public HRESULT GetMediaSource(out IMFMediaSource ppMediaSource)
    {
        ppMediaSource = (IMFMediaSource)_source;
        return HRESULTS.S_OK;
    }

    public HRESULT GetStreamDescriptor(out IMFStreamDescriptor ppStreamDescriptor)
    {
        ppStreamDescriptor = _descriptor;
        return HRESULTS.S_OK;
    }

    /// <summary>Modelo «push»: los fotogramas se entregan a ritmo fijo; las peticiones no hacen falta.</summary>
    public HRESULT RequestSample(object pToken) => HRESULTS.S_OK;

    // --- IMFMediaStream2
    public HRESULT SetStreamState(_MF_STREAM_STATE value)
    {
        SpikeLog.Write($"SetStreamState({value})");
        lock (_gate) _state = value;
        return HRESULTS.S_OK;
    }

    public HRESULT GetStreamState(out _MF_STREAM_STATE value)
    {
        lock (_gate) value = _state;
        return HRESULTS.S_OK;
    }
}
