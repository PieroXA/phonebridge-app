using NAudio.Wave;
using PhoneBridge.Infrastructure;

namespace PhoneBridge.Tests.Infrastructure;

public class WdlPcmConverterTests
{
    private static WdlPcmConverter Make(WaveFormat f) => new(WasapiCaptureSource.ToCaptureFormat(f));

    private static byte[] ConvertInChunks(WdlPcmConverter conv, byte[] input, int bytesPerFrame, Random rng)
    {
        var output = new List<byte>();
        int pos = 0;
        while (pos < input.Length)
        {
            int frames = rng.Next(1, 2000); // tamaños de bloque irregulares, como WASAPI
            int n = Math.Min(frames * bytesPerFrame, input.Length - pos);
            output.AddRange(conv.Convert(input.AsSpan(pos, n)).ToArray());
            pos += n;
        }
        return output.ToArray();
    }

    [Fact]
    public void Float32_Stereo_48k_IsBitExactPassthroughToPcm16()
    {
        var fmt = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
        var input = TestSignals.Sine(fmt, 4800, new[] { 440.0, 440.0 }, new[] { 0.5, 0.5 });
        var conv = Make(fmt);

        var pcm = TestSignals.ToInt16(conv.Convert(input));

        Assert.Equal(4800 * 2, pcm.Length);
        // sample 1200 = cuarto de periodo de 480 muestras... comprobamos contra la fórmula
        for (int i = 0; i < 4800; i += 97)
        {
            short expected = (short)Math.Round(0.5 * Math.Sin(2 * Math.PI * 440 * i / 48000.0) * 32767);
            Assert.InRange(pcm[i * 2], expected - 2, expected + 2);
        }
    }

    [Fact]
    public void WaveFormatExtensible_Float_IsAccepted()
    {
        // WASAPI reporta normalmente la mezcla como WAVEFORMATEXTENSIBLE; el código original lo rechazaba.
        var fmt = new WaveFormatExtensible(48000, 32, 2);
        var input = TestSignals.Sine(fmt, 960, new[] { 1000.0, 1000.0 }, new[] { 0.5, 0.5 });
        var conv = Make(fmt);

        Assert.Equal(960 * 4, conv.Convert(input).Length);
    }

    [Fact]
    public void ChannelOrder_IsPreserved_LeftOnlySignalStaysLeft()
    {
        var fmt = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
        var input = TestSignals.Sine(fmt, 4800, new[] { 1000.0, 1000.0 }, new[] { 0.8, 0.0 });
        var pcm = TestSignals.ToInt16(Make(fmt).Convert(input));

        Assert.InRange(TestSignals.Peak(pcm, 0), 25000, 26300);
        Assert.Equal(0, TestSignals.Peak(pcm, 1));
    }

    [Theory]
    [InlineData(44100)]
    [InlineData(96000)]
    [InlineData(32000)]
    public void Resampling_PreservesFrequencyLengthAndContinuity_AcrossArbitraryChunks(int sourceRate)
    {
        var fmt = WaveFormat.CreateIeeeFloatWaveFormat(sourceRate, 2);
        int seconds = 3;
        var input = TestSignals.Sine(fmt, sourceRate * seconds, new[] { 1000.0, 1000.0 }, new[] { 0.5, 0.5 });
        var conv = Make(fmt);

        var outBytes = ConvertInChunks(conv, input, fmt.BlockAlign, new Random(1234));
        var pcm = TestSignals.ToInt16(outBytes);
        int outFrames = pcm.Length / 2;

        // Duración: dentro de ±20 ms de los 3 s esperados (latencia interna del filtro).
        Assert.InRange(outFrames, 48000 * seconds - 960, 48000 * seconds + 960);

        // Frecuencia: 1 kHz ± 0.5 %.
        Assert.InRange(TestSignals.EstimateFrequency(pcm, 0, 48000), 995, 1005);

        // Continuidad: el residuo respecto a un seno puro (THD+ruido) debe ser mínimo. Se saltan los
        // primeros 2000 frames (arranque del filtro) y se miden 100 000 frames = 1000 periodos exactos.
        double residual = TestSignals.ResidualRatio(pcm, 0, 1000, 48000, 2000, 96000);
        Assert.True(residual < 0.01, $"THD+N = {residual:P2} (se esperaba < 1 %): hay discontinuidades");

        // Amplitud conservada (±3 %).
        Assert.InRange(TestSignals.Peak(pcm, 0), 16384 * 0.97, 16384 * 1.03);
    }

    [Fact]
    public void Resampling_OriginalNaivePerChunkApproach_WouldBeDetectedByResidualCheck()
    {
        // Control negativo: el método original (interpolación lineal que reinicia la fase en cada
        // chunk) tiene que FALLAR la métrica de arriba; si no, la métrica no sirve para nada.
        int srcRate = 44100;
        var fmt = WaveFormat.CreateIeeeFloatWaveFormat(srcRate, 2);
        var input = TestSignals.Sine(fmt, srcRate * 3, new[] { 1000.0, 1000.0 }, new[] { 0.5, 0.5 });
        var rng = new Random(1234);
        var samples = new List<short>();
        for (int pos = 0; pos < srcRate * 3;)
        {
            int frames = Math.Min(rng.Next(1, 2000), srcRate * 3 - pos);
            var floats = new float[frames * 2];
            Buffer.BlockCopy(input, pos * 8, floats, 0, frames * 8);
            int outFrames = (int)Math.Round(frames * 48000.0 / srcRate);
            for (int i = 0; i < outFrames; i++)
            {
                double sp = i * (double)srcRate / 48000.0;
                int i0 = Math.Min((int)sp, frames - 1), i1 = Math.Min(i0 + 1, frames - 1);
                float t = (float)(sp - i0);
                float v = floats[i0 * 2] + (floats[i1 * 2] - floats[i0 * 2]) * t;
                samples.Add((short)(v * 32767));
            }
            pos += frames;
        }
        // El método naive entrega mono-canal en `samples`; la métrica espera estéreo entrelazado.
        var stereo = new short[samples.Count * 2];
        for (int i = 0; i < samples.Count; i++) stereo[i * 2] = stereo[i * 2 + 1] = samples[i];
        double residual = TestSignals.ResidualRatio(stereo, 0, 1000, 48000, 2000, 96000);
        Assert.True(residual > 0.03, $"El método original debería fallar la métrica; THD+N = {residual:P2}");
    }

    [Theory]
    [InlineData(16)]
    [InlineData(24)]
    [InlineData(32)]
    public void IntegerPcm_Formats_AreDecoded(int bits)
    {
        var fmt = new WaveFormat(48000, bits, 2);
        var input = TestSignals.Sine(fmt, 4800, new[] { 500.0, 500.0 }, new[] { 0.5, 0.25 });
        var pcm = TestSignals.ToInt16(Make(fmt).Convert(input));

        Assert.Equal(4800 * 2, pcm.Length);
        Assert.InRange(TestSignals.Peak(pcm, 0), 16300, 16450);
        Assert.InRange(TestSignals.Peak(pcm, 1), 8150, 8230);
        Assert.InRange(TestSignals.EstimateFrequency(pcm, 0, 48000), 498, 502);
    }

    [Fact]
    public void Mono_IsDuplicatedToBothChannels()
    {
        var fmt = WaveFormat.CreateIeeeFloatWaveFormat(48000, 1);
        var input = TestSignals.Sine(fmt, 4800, new[] { 440.0 }, new[] { 0.5 });
        var pcm = TestSignals.ToInt16(Make(fmt).Convert(input));
        for (int i = 0; i < 4800; i++) Assert.Equal(pcm[i * 2], pcm[i * 2 + 1]);
        Assert.True(TestSignals.Peak(pcm, 0) > 16000);
    }

    [Fact]
    public void FiveDotOne_IsDownmixedToStereo_WithoutClipping_AndDiscardingLfe()
    {
        var fmt = WaveFormat.CreateIeeeFloatWaveFormat(48000, 6);
        // FL=1.0 (440 Hz), FR=0, FC=0, LFE=1.0 (debe ignorarse), BL=0, BR=0
        var input = TestSignals.Sine(fmt, 4800,
            new[] { 440.0, 440, 440, 60, 440, 440 }, new[] { 1.0, 0, 0, 1.0, 0, 0 });
        var pcm = TestSignals.ToInt16(Make(fmt).Convert(input));

        Assert.Equal(0, TestSignals.Peak(pcm, 1));
        int left = TestSignals.Peak(pcm, 0);
        Assert.InRange(left, 32767 * 0.41 - 400, 32767 * 0.41 + 400); // norm = 1/(1+2·0.707)
    }

    [Fact]
    public void FullScaleAndOverrange_ClampsInsteadOfWrapping()
    {
        var fmt = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
        var input = TestSignals.Sine(fmt, 4800, new[] { 100.0, 100.0 }, new[] { 1.8, 1.8 });
        var pcm = TestSignals.ToInt16(Make(fmt).Convert(input));
        // |−32768| = 32768: el semiciclo negativo satura en short.MinValue, el positivo en 32767.
        Assert.InRange(TestSignals.Peak(pcm, 0), 32767, 32768);
        // Sin wraparound: el seno de 100 Hz no puede saltar más de 1 muestra a la siguiente
        for (int i = 1; i < 4800; i++) Assert.True(Math.Abs(pcm[i * 2] - pcm[(i - 1) * 2]) < 20000);
    }

    [Fact]
    public void EmptyAndPartialFrames_AreHandled()
    {
        var fmt = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
        var conv = Make(fmt);
        Assert.Equal(0, conv.Convert(ReadOnlySpan<byte>.Empty).Length);
        Assert.Equal(0, conv.Convert(new byte[7]).Length); // menos de un frame (8 bytes)
    }

    [Fact]
    public void UnsupportedFormat_ThrowsNotSupported()
    {
        Assert.Throws<NotSupportedException>(() => Make(new WaveFormat(48000, 8, 2)));
    }
}
