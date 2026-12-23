using DirectN;

namespace PhoneBridge.CameraSpike;

/// <summary>Crea la cámara virtual (de la sesión: desaparece al cerrar este proceso) y la mantiene viva un tiempo.</summary>
internal static class CameraHost
{
    private const uint MF_VERSION = 0x00020070;

    public static int Serve(int seconds)
    {
        Check(Functions.MFStartup(MF_VERSION, 0), "MFStartup");
        // Tipo = fuente de software (0), vida = sesión (0), acceso = solo el usuario actual (0).
        var hr = Functions.MFCreateVirtualCamera(
            (__MIDL___MIDL_itf_mfvirtualcamera_0000_0000_0001)0,
            (__MIDL___MIDL_itf_mfvirtualcamera_0000_0000_0002)0,
            (__MIDL___MIDL_itf_mfvirtualcamera_0000_0000_0003)0,
            Ids.CameraName, Ids.SourceClsidBraces, null!, 0, out var camera);
        Console.WriteLine($"MFCreateVirtualCamera: 0x{(uint)hr:X8}");
        Check(hr, "MFCreateVirtualCamera");

        try
        {
            hr = camera.Start(null!);
            Console.WriteLine($"IMFVirtualCamera.Start: 0x{(uint)hr:X8}");
            Check(hr, "IMFVirtualCamera.Start");

            Console.WriteLine($"CAMARA ACTIVA «{Ids.CameraName}» durante {seconds} s (se quita sola al terminar).");
            var done = new ManualResetEventSlim();
            Console.CancelKeyPress += (_, e) => { e.Cancel = true; done.Set(); };
            done.Wait(TimeSpan.FromSeconds(seconds));
            return 0;
        }
        finally
        {
            Console.WriteLine("Quitando la cámara virtual…");
            Console.WriteLine($"Stop: 0x{(uint)camera.Stop():X8}");
            Console.WriteLine($"Remove: 0x{(uint)camera.Remove():X8}");
            Console.WriteLine($"Shutdown: 0x{(uint)camera.Shutdown():X8}");
        }
    }

    private static void Check(HRESULT hr, string what)
    {
        if (hr.IsError) throw new InvalidOperationException($"{what} falló con 0x{(uint)hr:X8}");
    }
}
