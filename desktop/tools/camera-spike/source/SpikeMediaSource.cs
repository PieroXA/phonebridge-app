using System.Runtime.InteropServices;
using DirectN;

namespace PhoneBridge.CameraSpike;

/// <summary>
/// Fuente de medios de la cámara virtual de prueba (la carga Frame Server). Genera <see cref="TestPattern"/> a 30 fps.
/// Implementa lo que pide Microsoft para una fuente personalizada: IMFMediaSourceEx, IMFGetService e IKsControl.
/// </summary>
[ComVisible(true)]
[Guid(Ids.SourceClsid)]
[ClassInterface(ClassInterfaceType.None)]
public sealed class SpikeMediaSource : IMFMediaSourceEx, IMFGetService, IKsControl
{
    internal const uint MEError = 1, MESourceStarted = 201, MENewStream = 205, MEUpdatedStream = 206, MESourceStopped = 207;
    private const uint MFMEDIASOURCE_IS_LIVE = 0x1;
    private const uint MF_VERSION = 0x00020070;

    private readonly object _gate = new();
    private readonly IMFMediaEventQueue _queue;
    private readonly IMFAttributes _sourceAttributes;
    private readonly IMFAttributes _streamAttributes;
    private IMFStreamDescriptor? _streamDescriptor;
    private SpikeMediaStream? _stream;
    private bool _shutdown;

    public SpikeMediaSource()
    {
        SpikeLog.Write("SpikeMediaSource: constructor");
        Check(Functions.MFStartup(MF_VERSION, 0), "MFStartup");
        Check(Functions.MFCreateEventQueue(out _queue), "MFCreateEventQueue");
        Check(Functions.MFCreateAttributes(out _sourceAttributes, 1), "MFCreateAttributes(source)");
        Check(Functions.MFCreateAttributes(out _streamAttributes, 4), "MFCreateAttributes(stream)");
        StreamAttributes.Fill(_streamAttributes);
    }

    internal IMFMediaEventQueue Queue => _queue;

    private static void Check(HRESULT hr, string what)
    {
        if (hr.IsError) { SpikeLog.Write($"{what} falló: 0x{(uint)hr:X8}"); Marshal.ThrowExceptionForHR((int)hr); }
    }

    // --- IMFMediaEventGenerator (se delega en la cola de eventos de Media Foundation)
    public HRESULT GetEvent(uint dwFlags, out IMFMediaEvent ppEvent) => _queue.GetEvent(dwFlags, out ppEvent);
    public HRESULT BeginGetEvent(IMFAsyncCallback pCallback, object punkState) => _queue.BeginGetEvent(pCallback, punkState);
    public HRESULT EndGetEvent(IMFAsyncResult pResult, out IMFMediaEvent ppEvent) => _queue.EndGetEvent(pResult, out ppEvent);
    public HRESULT QueueEvent(uint met, Guid guidExtendedType, HRESULT hrStatus, PROPVARIANT pvValue)
    {
        return _queue.QueueEventParamVar(met, guidExtendedType, hrStatus, pvValue);
    }

    // --- IMFMediaSource
    public HRESULT GetCharacteristics(out uint pdwCharacteristics)
    {
        pdwCharacteristics = MFMEDIASOURCE_IS_LIVE;
        return HRESULTS.S_OK;
    }

    public HRESULT CreatePresentationDescriptor(out IMFPresentationDescriptor ppPresentationDescriptor)
    {
        SpikeLog.Write("CreatePresentationDescriptor");
        lock (_gate)
        {
            ppPresentationDescriptor = null!;
            if (_shutdown) return HRESULTS.MF_E_SHUTDOWN;
            _streamDescriptor ??= StreamAttributes.CreateStreamDescriptor(_streamAttributes);
            var hr = Functions.MFCreatePresentationDescriptor(1, new[] { _streamDescriptor }, out ppPresentationDescriptor);
            if (hr.IsError) return hr;
            return ppPresentationDescriptor.SelectStream(0);
        }
    }

    public HRESULT Start(IMFPresentationDescriptor pPresentationDescriptor, IntPtr pguidTimeFormat, PROPVARIANT pvarStartPosition)
    {
        try
        {
            lock (_gate)
            {
                if (_shutdown) return HRESULTS.MF_E_SHUTDOWN;
                var format = SpikeMediaStream.ReadCurrentFormat(pPresentationDescriptor);
                SpikeLog.Write($"Start: formato {format}");

                bool first = _stream is null;
                _streamDescriptor ??= StreamAttributes.CreateStreamDescriptor(_streamAttributes);
                _stream ??= new SpikeMediaStream(this, _streamDescriptor);

                pvarStartPosition ??= new PROPVARIANT();
                var hr = _queue.QueueEventParamUnk(first ? MENewStream : MEUpdatedStream, Guid.Empty, HRESULTS.S_OK, _stream);
                if (hr.IsError) return hr;
                hr = _queue.QueueEventParamVar(MESourceStarted, Guid.Empty, HRESULTS.S_OK, pvarStartPosition);
                if (hr.IsError) return hr;
                _stream.Start(format);
                return HRESULTS.S_OK;
            }
        }
        catch (Exception ex)
        {
            SpikeLog.Write($"Start falló: {ex}");
            return HRESULTS.E_FAIL;
        }
    }

    public HRESULT Stop()
    {
        SpikeLog.Write("Stop");
        lock (_gate)
        {
            if (_shutdown) return HRESULTS.MF_E_SHUTDOWN;
            _stream?.Stop();
            var pv = new PROPVARIANT();
            return _queue.QueueEventParamVar(MESourceStopped, Guid.Empty, HRESULTS.S_OK, pv);
        }
    }

    /// <summary>Microsoft exige que una cámara en vivo no admita pausa.</summary>
    public HRESULT Pause() => HRESULTS.MF_E_INVALID_STATE_TRANSITION;

    public HRESULT Shutdown()
    {
        SpikeLog.Write("Shutdown");
        lock (_gate)
        {
            if (_shutdown) return HRESULTS.S_OK;
            _shutdown = true;
            _stream?.Shutdown();
            _queue.Shutdown();
            return HRESULTS.S_OK;
        }
    }

    // --- IMFMediaSourceEx
    public HRESULT GetSourceAttributes(out IMFAttributes ppAttributes)
    {
        ppAttributes = _sourceAttributes;
        return HRESULTS.S_OK;
    }

    public HRESULT GetStreamAttributes(uint dwStreamIdentifier, out IMFAttributes ppAttributes)
    {
        ppAttributes = _streamAttributes;
        return dwStreamIdentifier == 0 ? HRESULTS.S_OK : HRESULTS.E_INVALIDARG;
    }

    public HRESULT SetD3DManager(object pManager) => HRESULTS.S_OK; // sin aceleración por GPU: muestras en memoria

    // --- IMFGetService: no se exponen servicios (permitido por la documentación)
    public HRESULT GetService(Guid guidService, Guid riid, out object ppvObject)
    {
        ppvObject = null!;
        return HRESULTS.MF_E_UNSUPPORTED_SERVICE;
    }

    // --- IKsControl: ninguna propiedad es compatible
    private static readonly HRESULT SetNotFound = HRESULT.FromWin32(1168); // ERROR_SET_NOT_FOUND

    public HRESULT KsProperty(ref KSIDENTIFIER Property, uint PropertyLength, IntPtr PropertyData, uint DataLength, out uint BytesReturned)
    {
        BytesReturned = 0;
        return SetNotFound;
    }

    public HRESULT KsMethod(ref KSIDENTIFIER Method, uint MethodLength, IntPtr MethodData, uint DataLength, out uint BytesReturned)
    {
        BytesReturned = 0;
        return SetNotFound;
    }

    public HRESULT KsEvent(ref KSIDENTIFIER Event, uint EventLength, IntPtr EventData, uint DataLength, out uint BytesReturned)
    {
        BytesReturned = 0;
        return SetNotFound;
    }
}
