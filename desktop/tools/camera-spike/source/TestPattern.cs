namespace PhoneBridge.CameraSpike;

/// <summary>
/// Imagen de prueba: barras de color que se desplazan y, arriba, el número de fotograma en bits blancos/negros.
/// Los bits van en celdas grandes y se leen con un umbral entre una celda de referencia blanca y otra negra, así
/// sobreviven a las conversiones de color (RGB ↔ YUV) que hace Windows entre la cámara y la aplicación.
/// </summary>
public static class TestPattern
{
    public const int Width = 640;
    public const int Height = 480;
    public const int FramesPerSecond = 30;

    public const int Rgb32Size = Width * Height * 4;
    public const int Nv12Size = Width * Height * 3 / 2;

    /// <summary>Celda 0 = blanco de referencia, celda 1 = negro de referencia, después los bits (el más alto primero).</summary>
    public const int CellSize = 24;
    public const int CounterBits = 16;
    public const int CellsOriginX = 16;
    public const int CellsOriginY = 16;
    private const int BarsTop = CellsOriginY + CellSize + 16;

    // Barras (R, G, B). El orden y los valores son fijos: la prueba los usa.
    private static readonly (byte R, byte G, byte B)[] Bars =
    {
        (255, 255, 255), (255, 255, 0), (0, 255, 255), (0, 255, 0), (255, 0, 255), (255, 0, 0), (0, 0, 255), (128, 128, 128),
    };

    /// <summary>Escribe un fotograma BGRA (X8R8G8B8, memoria B,G,R,X) con paso <c>Width*4</c>.</summary>
    public static void FillRgb32(Span<byte> frame, uint counter)
    {
        if (frame.Length < Rgb32Size) throw new ArgumentException("Búfer demasiado pequeño", nameof(frame));
        int shift = (int)(counter * 4 % Width);
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                var (r, g, b) = ColorAt(x, y, shift, counter);
                int o = (y * Width + x) * 4;
                frame[o] = b; frame[o + 1] = g; frame[o + 2] = r; frame[o + 3] = 0;
            }
        }
    }

    /// <summary>Escribe un fotograma NV12 (plano Y y luego UV entrelazado, rango limitado BT.601).</summary>
    public static void FillNv12(Span<byte> frame, uint counter)
    {
        if (frame.Length < Nv12Size) throw new ArgumentException("Búfer demasiado pequeño", nameof(frame));
        int shift = (int)(counter * 4 % Width);
        int uvBase = Width * Height;
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                var (r, g, b) = ColorAt(x, y, shift, counter);
                frame[y * Width + x] = (byte)Math.Clamp(16 + (66 * r + 129 * g + 25 * b + 128) / 256, 16, 235);
                if ((x & 1) == 0 && (y & 1) == 0)
                {
                    int uvo = uvBase + (y / 2) * Width + x;
                    frame[uvo] = (byte)Math.Clamp(128 + (-38 * r - 74 * g + 112 * b + 128) / 256, 16, 240);
                    frame[uvo + 1] = (byte)Math.Clamp(128 + (112 * r - 94 * g - 18 * b + 128) / 256, 16, 240);
                }
            }
        }
    }

    private static (byte R, byte G, byte B) ColorAt(int x, int y, int shift, uint counter)
    {
        int cellsEnd = CellsOriginX + (2 + CounterBits) * CellSize;
        if (y >= CellsOriginY && y < CellsOriginY + CellSize && x >= CellsOriginX && x < cellsEnd)
        {
            int cell = (x - CellsOriginX) / CellSize;
            bool on = cell == 0 || (cell >= 2 && ((counter >> (CounterBits - 1 - (cell - 2))) & 1) == 1);
            return on ? ((byte)255, (byte)255, (byte)255) : ((byte)0, (byte)0, (byte)0);
        }
        if (y < BarsTop) return (32, 32, 32);
        return Bars[(x + shift) % Width * Bars.Length / Width];
    }

    /// <summary>
    /// Lee el número de fotograma de una imagen cualquiera a partir de su luminancia. <paramref name="luma"/> devuelve
    /// 0..255 para un píxel (x, y). Devuelve <c>null</c> si las referencias blanca y negra no se distinguen.
    /// </summary>
    public static uint? DecodeCounter(Func<int, int, int> luma)
    {
        int y = CellsOriginY + CellSize / 2;
        int CellLuma(int cell) => luma(CellsOriginX + cell * CellSize + CellSize / 2, y);
        int white = CellLuma(0), black = CellLuma(1);
        if (white - black < 100) return null;
        int threshold = (white + black) / 2;
        uint value = 0;
        for (int bit = 0; bit < CounterBits; bit++)
            value = (value << 1) | (CellLuma(2 + bit) > threshold ? 1u : 0u);
        return value;
    }
}
