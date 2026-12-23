using System.Diagnostics;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics.Imaging;
using Windows.Media.Capture;
using Windows.Media.Capture.Frames;
using Windows.Media.MediaProperties;

namespace PhoneBridge.CameraSpike;

/// <summary>
/// Hace de «otra aplicación»: abre la cámara virtual con Windows.Media.Capture (la misma API que usan las apps),
/// lee fotogramas y comprueba que el contador del patrón crece. Devuelve 0 solo si todo coincide.
/// </summary>
internal static class FrameVerifier
{
    public static async Task<int> RunAsync(int wanted)
    {
        var groups = await MediaFrameSourceGroup.FindAllAsync();
        Console.WriteLine($"Grupos de cámara: {string.Join(" | ", groups.Select(g => g.DisplayName))}");
        var group = groups.FirstOrDefault(g => g.DisplayName.Contains("PhoneBridge", StringComparison.OrdinalIgnoreCase));
        if (group is null)
        {
            Console.WriteLine("RESULTADO: la cámara de prueba NO aparece (¿está 'serve' en marcha?).");
            return 2;
        }

        using var capture = new MediaCapture();
        await capture.InitializeAsync(new MediaCaptureInitializationSettings
        {
            SourceGroup = group,
            SharingMode = MediaCaptureSharingMode.SharedReadOnly,
            MemoryPreference = MediaCaptureMemoryPreference.Cpu,
            StreamingCaptureMode = StreamingCaptureMode.Video,
        });
        var source = capture.FrameSources.Values.First();
        Console.WriteLine($"Fuente: {source.Info.MediaStreamType}, formatos: {source.SupportedFormats.Count}, actual: " +
                          $"{source.CurrentFormat.Subtype} {source.CurrentFormat.VideoFormat.Width}x{source.CurrentFormat.VideoFormat.Height}");

        using var reader = await capture.CreateFrameReaderAsync(source, MediaEncodingSubtypes.Bgra8);
        var counters = new List<uint>();
        int undecodable = 0;
        var sw = Stopwatch.StartNew();
        var enough = new TaskCompletionSource();

        reader.FrameArrived += (r, _) =>
        {
            using var frame = r.TryAcquireLatestFrame();
            var bitmap = frame?.VideoMediaFrame?.SoftwareBitmap;
            if (bitmap is null) return;
            using var bgra = bitmap.BitmapPixelFormat == BitmapPixelFormat.Bgra8 ? bitmap : SoftwareBitmap.Convert(bitmap, BitmapPixelFormat.Bgra8);
            int w = bgra.PixelWidth, h = bgra.PixelHeight;
            var pixels = new byte[w * h * 4];
            bgra.CopyToBuffer(pixels.AsBuffer());
            var value = TestPattern.DecodeCounter((x, y) =>
            {
                int sx = x * w / TestPattern.Width, sy = y * h / TestPattern.Height; // por si Windows reescala
                int o = (sy * w + sx) * 4;
                return (pixels[o + 2] * 299 + pixels[o + 1] * 587 + pixels[o] * 114) / 1000;
            });
            lock (counters)
            {
                if (value is { } v) counters.Add(v); else undecodable++;
                if (counters.Count >= wanted) enough.TrySetResult();
            }
        };

        var status = await reader.StartAsync();
        Console.WriteLine($"Lector: {status}");
        await Task.WhenAny(enough.Task, Task.Delay(TimeSpan.FromSeconds(20)));
        await reader.StopAsync();

        uint[] seen;
        lock (counters) seen = counters.ToArray();
        int decreasing = 0;
        for (int i = 1; i < seen.Length; i++) if (seen[i] < seen[i - 1]) decreasing++;
        var distinct = seen.Distinct().Count();
        Console.WriteLine($"Fotogramas leídos: {seen.Length} (ilegibles: {undecodable}), contadores distintos: {distinct}, " +
                          $"en {sw.Elapsed.TotalSeconds:F1} s; primeros: {string.Join(",", seen.Take(8))}");

        bool ok = seen.Length >= wanted && decreasing == 0 && distinct >= Math.Min(wanted, seen.Length) * 9 / 10 && seen[^1] > seen[0];
        Console.WriteLine(ok ? "RESULTADO: CORRECTO, otra aplicación recibe fotogramas y el patrón avanza."
                             : "RESULTADO: FALLO, no se recibieron suficientes fotogramas con el patrón avanzando.");
        return ok ? 0 : 1;
    }
}
