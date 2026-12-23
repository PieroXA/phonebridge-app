using System.Runtime.InteropServices;
using DirectN;

namespace PhoneBridge.CameraSpike;

internal enum PixelFormat { Nv12, Rgb32 }

/// <summary>Atributos y tipos de medio del flujo de vídeo (los que Frame Server exige leer de la fuente).</summary>
internal static class StreamAttributes
{
    private const uint FrameSourceColor = 0x0001;
    private const uint InterlaceProgressive = 2;

    /// <summary>Categoría, id (empieza en 0), tipo de fuente de fotogramas y si Frame Server comparte el flujo.</summary>
    public static void Fill(IMFAttributes a)
    {
        Check(a.SetGUID(MFConstants.MF_DEVICESTREAM_STREAM_CATEGORY, KSMedia.PINNAME_VIDEO_CAPTURE));
        Check(a.SetUINT32(MFConstants.MF_DEVICESTREAM_STREAM_ID, 0));
        Check(a.SetUINT32(MFConstants.MF_DEVICESTREAM_ATTRIBUTE_FRAMESOURCE_TYPES, FrameSourceColor));
        Check(a.SetUINT32(MFConstants.MF_DEVICESTREAM_FRAMESERVER_SHARED, 1));
    }

    /// <summary>Descriptor del flujo 0 con dos formatos (NV12 preferido y RGB32), NV12 como tipo actual.</summary>
    public static IMFStreamDescriptor CreateStreamDescriptor(IMFAttributes attributes)
    {
        var nv12 = CreateType(PixelFormat.Nv12);
        var rgb32 = CreateType(PixelFormat.Rgb32);
        Check(Functions.MFCreateStreamDescriptor(0, 2, new[] { nv12, rgb32 }, out var sd));
        Fill(sd); // el descriptor lleva los mismos atributos de flujo que devuelve GetStreamAttributes
        Check(sd.GetMediaTypeHandler(out var handler));
        Check(handler.SetCurrentMediaType(nv12));
        return sd;
    }

    private static IMFMediaType CreateType(PixelFormat format)
    {
        Check(Functions.MFCreateMediaType(out var t));
        Check(t.SetGUID(MFConstants.MF_MT_MAJOR_TYPE, MFConstants.MFMediaType_Video));
        Check(t.SetGUID(MFConstants.MF_MT_SUBTYPE,
            format == PixelFormat.Nv12 ? MFConstants.MFVideoFormat_NV12 : MFConstants.MFVideoFormat_RGB32));
        Check(Functions.MFSetAttributeSize(t, MFConstants.MF_MT_FRAME_SIZE, TestPattern.Width, TestPattern.Height));
        Check(Functions.MFSetAttributeRatio(t, MFConstants.MF_MT_FRAME_RATE, TestPattern.FramesPerSecond, 1));
        Check(Functions.MFSetAttributeRatio(t, MFConstants.MF_MT_PIXEL_ASPECT_RATIO, 1, 1));
        Check(t.SetUINT32(MFConstants.MF_MT_INTERLACE_MODE, InterlaceProgressive));
        Check(t.SetUINT32(MFConstants.MF_MT_ALL_SAMPLES_INDEPENDENT, 1));
        Check(t.SetUINT32(MFConstants.MF_MT_SAMPLE_SIZE,
            (uint)(format == PixelFormat.Nv12 ? TestPattern.Nv12Size : TestPattern.Rgb32Size)));
        if (format == PixelFormat.Rgb32)
            Check(t.SetUINT32(MFConstants.MF_MT_DEFAULT_STRIDE, (uint)(TestPattern.Width * 4))); // positivo = de arriba abajo
        return t;
    }

    private static void Check(HRESULT hr)
    {
        if (hr.IsError) Marshal.ThrowExceptionForHR((int)hr);
    }
}
