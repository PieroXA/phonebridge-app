using System.Buffers.Binary;
using NAudio.Dsp;
using PhoneBridge.Application;
using PhoneBridge.Domain;

namespace PhoneBridge.Infrastructure;

/// <summary>
/// Convierte el formato nativo de WASAPI (float32 / PCM 16, 24, 32 bits; 1..8 canales;
/// cualquier frecuencia) a PCM 16-bit, 48 kHz, estéreo, little-endian.
///
/// Es una conversión con estado: el resampleador conserva su fase y su historial entre
/// llamadas, de modo que el audio es continuo sin importar cómo WASAPI trocee los buffers.
/// No es thread-safe.
/// </summary>
public sealed class WdlPcmConverter : IPcmConverter
{
    public const int OutputRate = 48000;

    private enum SampleKind { Float32, Pcm16, Pcm24, Pcm32 }

    private const float Sqrt1_2 = 0.70710678f;


    private readonly SampleKind _kind;
    private readonly int _channels;
    private readonly int _bytesPerSample;
    private readonly int _sourceRate;
    private readonly float _downmixNorm;
    private readonly float[] _frame;
    private readonly WdlResampler? _resampler;

    private float[] _decoded = new float[4096];
    private float[] _resampled = new float[4096];
    private byte[] _output = new byte[4096];

    public WdlPcmConverter(CaptureFormat source)
    {
        _kind = DetectKind(source);
        _channels = source.Channels;
        _bytesPerSample = source.BitsPerSample / 8;
        _sourceRate = source.SampleRate;
        _frame = new float[_channels];

        if (_channels < 1) throw new NotSupportedException("El dispositivo no tiene canales.");

        // Normaliza el downmix para que la suma de coeficientes por lado sea 1 (como ffmpeg).
        _downmixNorm = _channels switch
        {
            4 => 1f / (1f + Sqrt1_2),
            >= 8 => 1f / (1f + 3 * Sqrt1_2),
            >= 6 => 1f / (1f + 2 * Sqrt1_2),
            _ => 1f
        };

        if (_sourceRate != OutputRate)
        {
            // Modo guiado por la ENTRADA: se le dan N frames y devuelve los que pueda generar,
            // conservando fase e historial del filtro entre llamadas. (WdlResamplingSampleProvider
            // es guiado por la salida y corrompe su estado si la fuente entrega menos de lo pedido.)
            _resampler = new WdlResampler();
            _resampler.SetMode(true, 2, true);
            _resampler.SetFilterParms();
            _resampler.SetFeedMode(true);
            _resampler.SetRates(_sourceRate, OutputRate);
        }
    }

    /// <summary>Pico (0..1) del último bloque convertido; sirve para el medidor de nivel.</summary>
    public float LastPeak { get; private set; }

    /// <summary>
    /// Convierte un bloque. El span devuelto es válido solo hasta la siguiente llamada.
    /// </summary>
    public ReadOnlySpan<byte> Convert(ReadOnlySpan<byte> input)
    {
        int frameBytes = _channels * _bytesPerSample;
        int frames = input.Length / frameBytes; // descarta cualquier resto parcial
        if (frames == 0) { LastPeak = 0; return ReadOnlySpan<byte>.Empty; }

        EnsureCapacity(ref _decoded, frames * 2);
        Decode(input, frames, _decoded);

        float[] stereo;
        int outFrames;
        if (_resampler is null)
        {
            stereo = _decoded;
            outFrames = frames;
        }
        else
        {
            int capacity = (int)((long)frames * OutputRate / _sourceRate) + 64;
            EnsureCapacity(ref _resampled, capacity * 2);
            int prepared = _resampler.ResamplePrepare(frames, 2, out float[] inBuf, out int inOffset);
            Array.Copy(_decoded, 0, inBuf, inOffset, prepared * 2);
            outFrames = _resampler.ResampleOut(_resampled, 0, prepared, capacity, 2);
            stereo = _resampled;
        }

        EnsureCapacity(ref _output, outFrames * 4);
        float peak = 0;
        for (int i = 0; i < outFrames * 2; i++)
        {
            float v = stereo[i];
            float a = Math.Abs(v);
            if (a > peak) peak = a;
            int s = (int)MathF.Round(v * 32767f);
            s = s > short.MaxValue ? short.MaxValue : s < short.MinValue ? short.MinValue : s;
            BinaryPrimitives.WriteInt16LittleEndian(_output.AsSpan(i * 2), (short)s);
        }
        LastPeak = Math.Min(peak, 1f);
        return _output.AsSpan(0, outFrames * 4);
    }

    private void Decode(ReadOnlySpan<byte> input, int frames, float[] dst)
    {
        int pos = 0;
        for (int f = 0; f < frames; f++)
        {
            for (int c = 0; c < _channels; c++, pos += _bytesPerSample)
            {
                var s = input.Slice(pos, _bytesPerSample);
                _frame[c] = _kind switch
                {
                    SampleKind.Float32 => BinaryPrimitives.ReadSingleLittleEndian(s),
                    SampleKind.Pcm16 => BinaryPrimitives.ReadInt16LittleEndian(s) / 32768f,
                    SampleKind.Pcm24 => ((s[0] << 8 | s[1] << 16 | s[2] << 24) >> 8) / 8388608f,
                    _ => BinaryPrimitives.ReadInt32LittleEndian(s) / 2147483648f
                };
            }
            Downmix(out float l, out float r);
            dst[f * 2] = l;
            dst[f * 2 + 1] = r;
        }
    }

    // Orden de canales de Windows: FL FR [FC LFE BL BR [SL SR]]. El LFE se descarta.
    private void Downmix(out float l, out float r)
    {
        var f = _frame;
        switch (_channels)
        {
            case 1: l = r = f[0]; return;
            case 2: l = f[0]; r = f[1]; return;
            case 4: // quad: FL FR BL BR
                l = (f[0] + Sqrt1_2 * f[2]) * _downmixNorm;
                r = (f[1] + Sqrt1_2 * f[3]) * _downmixNorm;
                return;
            case >= 6:
                l = f[0] + Sqrt1_2 * f[2] + Sqrt1_2 * f[4];
                r = f[1] + Sqrt1_2 * f[2] + Sqrt1_2 * f[5];
                if (_channels >= 8) { l += Sqrt1_2 * f[6]; r += Sqrt1_2 * f[7]; }
                l *= _downmixNorm;
                r *= _downmixNorm;
                return;
            default: // 3 o 5 canales: solo el par frontal
                l = f[0]; r = f[1]; return;
        }
    }

    private static SampleKind DetectKind(CaptureFormat f)
    {
        if (f.IsFloat && f.BitsPerSample == 32) return SampleKind.Float32;
        if (!f.IsFloat)
        {
            switch (f.BitsPerSample)
            {
                case 16: return SampleKind.Pcm16;
                case 24: return SampleKind.Pcm24;
                case 32: return SampleKind.Pcm32;
            }
        }
        throw new NotSupportedException($"Formato de captura no soportado: {f}");
    }

    private static void EnsureCapacity<T>(ref T[] array, int needed)
    {
        if (array.Length < needed) array = new T[Math.Max(needed, array.Length * 2)];
    }
}

/// <summary>Fábrica del adaptador de conversión (puerto <see cref="IPcmConverterFactory"/>).</summary>
public sealed class WdlPcmConverterFactory : IPcmConverterFactory
{
    public IPcmConverter Create(CaptureFormat source) => new WdlPcmConverter(source);
}
