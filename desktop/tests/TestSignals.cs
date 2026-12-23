using System.Buffers.Binary;
using NAudio.Wave;

namespace PhoneBridge.Tests;

internal static class TestSignals
{
    /// <summary>Genera bytes en el formato dado con un seno por canal (amplitud/frecuencia por canal).</summary>
    public static byte[] Sine(WaveFormat format, int frames, double[] freqs, double[] amps, long startFrame = 0)
    {
        bool isFloat = format.Encoding == WaveFormatEncoding.IeeeFloat ||
                       (format is WaveFormatExtensible e && e.SubFormat == new Guid("00000003-0000-0010-8000-00aa00389b71"));
        int bps = format.BitsPerSample / 8;
        var data = new byte[frames * format.Channels * bps];
        int pos = 0;
        for (int f = 0; f < frames; f++)
        {
            for (int c = 0; c < format.Channels; c++, pos += bps)
            {
                double v = amps[c] * Math.Sin(2 * Math.PI * freqs[c] * (startFrame + f) / format.SampleRate);
                var s = data.AsSpan(pos, bps);
                if (isFloat) BinaryPrimitives.WriteSingleLittleEndian(s, (float)v);
                else if (bps == 2) BinaryPrimitives.WriteInt16LittleEndian(s, (short)Math.Round(v * 32767));
                else if (bps == 3)
                {
                    int i = (int)Math.Round(v * 8388607);
                    s[0] = (byte)i; s[1] = (byte)(i >> 8); s[2] = (byte)(i >> 16);
                }
                else BinaryPrimitives.WriteInt32LittleEndian(s, (int)Math.Round(v * 2147483647));
            }
        }
        return data;
    }

    public static short[] ToInt16(ReadOnlySpan<byte> pcm)
    {
        var r = new short[pcm.Length / 2];
        for (int i = 0; i < r.Length; i++) r[i] = BinaryPrimitives.ReadInt16LittleEndian(pcm[(i * 2)..]);
        return r;
    }

    /// <summary>Estima la frecuencia de un canal por cruces por cero ascendentes.</summary>
    public static double EstimateFrequency(short[] interleavedStereo, int channel, int sampleRate)
    {
        int frames = interleavedStereo.Length / 2;
        int crossings = 0;
        double first = -1, last = -1;
        for (int i = 1; i < frames; i++)
        {
            short a = interleavedStereo[(i - 1) * 2 + channel], b = interleavedStereo[i * 2 + channel];
            if (a < 0 && b >= 0)
            {
                double pos = i - 1 + (double)(-a) / (b - a);
                if (first < 0) first = pos;
                last = pos;
                crossings++;
            }
        }
        return crossings < 2 ? 0 : (crossings - 1) * sampleRate / (last - first);
    }

    /// <summary>
    /// Ajusta por mínimos cuadrados un seno puro a <paramref name="freq"/> y devuelve
    /// RMS(residuo) / RMS(señal): equivale a (THD+ruido) relativo. Una conversión limpia da un
    /// valor muy bajo; saltos, clicks o pérdida de fase en los límites de bloque lo elevan.
    /// <paramref name="length"/> debe cubrir un número entero de periodos.
    /// </summary>
    public static double ResidualRatio(short[] interleaved, int channel, double freq, int rate, int skipFrames, int length)
    {
        double sa = 0, sb = 0;
        for (int i = 0; i < length; i++)
        {
            double x = interleaved[(skipFrames + i) * 2 + channel];
            double ph = 2 * Math.PI * freq * (skipFrames + i) / rate;
            sa += x * Math.Sin(ph);
            sb += x * Math.Cos(ph);
        }
        double a = 2 * sa / length, b = 2 * sb / length;
        double err = 0, sig = 0;
        for (int i = 0; i < length; i++)
        {
            double x = interleaved[(skipFrames + i) * 2 + channel];
            double ph = 2 * Math.PI * freq * (skipFrames + i) / rate;
            double fit = a * Math.Sin(ph) + b * Math.Cos(ph);
            err += (x - fit) * (x - fit);
            sig += x * x;
        }
        return Math.Sqrt(err / sig);
    }

    public static int Peak(short[] interleavedStereo, int channel)
    {
        int p = 0;
        for (int i = channel; i < interleavedStereo.Length; i += 2) p = Math.Max(p, Math.Abs((int)interleavedStereo[i]));
        return p;
    }
}
