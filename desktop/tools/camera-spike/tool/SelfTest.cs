namespace PhoneBridge.CameraSpike;

/// <summary>Autoprueba del patrón: no toca el sistema. Incluye un control negativo (una imagen en blanco no decodifica).</summary>
internal static class SelfTest
{
    public static int Run()
    {
        int failures = 0;
        void Check(bool ok, string what)
        {
            Console.WriteLine($"{(ok ? "OK " : "FALLA")} {what}");
            if (!ok) failures++;
        }

        uint[] counters = { 0, 1, 2, 255, 256, 4660, 12345, 65535 };
        var rgb = new byte[TestPattern.Rgb32Size];
        var nv12 = new byte[TestPattern.Nv12Size];
        foreach (var c in counters)
        {
            TestPattern.FillRgb32(rgb, c);
            var fromRgb = TestPattern.DecodeCounter((x, y) =>
            {
                int o = (y * TestPattern.Width + x) * 4;
                return (rgb[o + 2] * 299 + rgb[o + 1] * 587 + rgb[o] * 114) / 1000; // luminancia de B,G,R
            });
            Check(fromRgb == c, $"RGB32: contador {c} se lee como {fromRgb?.ToString() ?? "null"}");

            TestPattern.FillNv12(nv12, c);
            var fromNv12 = TestPattern.DecodeCounter((x, y) => nv12[y * TestPattern.Width + x]);
            Check(fromNv12 == c, $"NV12: contador {c} se lee como {fromNv12?.ToString() ?? "null"}");
        }

        // Control negativo: sin referencias blanca y negra no hay nada que decodificar.
        Check(TestPattern.DecodeCounter((_, _) => 128) is null, "control negativo: imagen gris uniforme no decodifica");
        // Dos fotogramas consecutivos deben diferir (si no, la prueba de «el patrón cambia» no serviría).
        var a = new byte[TestPattern.Rgb32Size]; var b = new byte[TestPattern.Rgb32Size];
        TestPattern.FillRgb32(a, 10); TestPattern.FillRgb32(b, 11);
        Check(!a.AsSpan().SequenceEqual(b), "fotogramas consecutivos son distintos");

        Console.WriteLine(failures == 0 ? "AUTOPRUEBA CORRECTA" : $"AUTOPRUEBA CON {failures} FALLOS");
        return failures == 0 ? 0 : 1;
    }
}
