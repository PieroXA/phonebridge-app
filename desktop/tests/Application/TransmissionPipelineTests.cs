using System.Diagnostics;
using System.Buffers.Binary;
using PhoneBridge.Application;
using PhoneBridge.Domain;

namespace PhoneBridge.Tests.Application;

/// <summary>
/// Pruebas del caso de uso con fakes de los puertos: sin WASAPI, sin NAudio, sin sockets.
/// </summary>
public class TransmissionPipelineTests
{
    private static readonly CaptureFormat Pcm48 = new(48000, 2, 16, false);

    /// <summary>Fuente de captura controlada por el test (PCM16 estéreo).</summary>
    private sealed class FakeCapture : ICaptureSource
    {
        public event Action<byte[], int, CaptureFormat>? DataAvailable;
        public event Action<Exception?>? Stopped;
        public CaptureFormat? Format { get; }
        public bool Started, Disposed;
        private readonly CaptureFormat _fmt;
        private long _frame;

        public FakeCapture(CaptureFormat fmt) { _fmt = fmt; Format = fmt; }
        public void Start() => Started = true;
        public void Stop() { }
        public void Dispose() => Disposed = true;
        public void Fail(Exception? ex) => Stopped?.Invoke(ex);

        /// <summary>Emite `ms` milisegundos de un seno de 1 kHz en bloques de 10 ms, a ritmo real.</summary>
        public async Task PlayAsync(int ms, double amp = 0.5)
        {
            // Ritmo real con cronómetro: Task.Delay(10) dura ≈15.6 ms en Windows y emitiría audio
            // más lento que el tiempo real (como un dispositivo defectuoso).
            int perBlock = _fmt.SampleRate / 100;
            var clock = Stopwatch.StartNew();
            for (int i = 0; i < ms / 10; i++)
            {
                while (clock.ElapsedMilliseconds < i * 10) await Task.Delay(1);
                var data = new byte[perBlock * 4];
                for (int f = 0; f < perBlock; f++)
                {
                    short v = (short)(amp * 32767 * Math.Sin(2 * Math.PI * 1000 * (_frame + f) / _fmt.SampleRate));
                    BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(f * 4), v);
                    BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(f * 4 + 2), v);
                }
                _frame += perBlock;
                DataAvailable?.Invoke(data, data.Length, _fmt);
            }
            while (clock.ElapsedMilliseconds < ms) await Task.Delay(1);
        }
    }

    /// <summary>Conversor de paso directo: el fake ya genera PCM16 estéreo.</summary>
    private sealed class PassThroughConverter : IPcmConverter
    {
        public float LastPeak { get; private set; }
        public ReadOnlySpan<byte> Convert(ReadOnlySpan<byte> input)
        {
            LastPeak = input.IsEmpty ? 0 : 0.5f;
            return input;
        }
    }

    private sealed class FakeConverterFactory : IPcmConverterFactory
    {
        public readonly List<CaptureFormat> Created = new();
        public IPcmConverter Create(CaptureFormat source)
        {
            lock (Created) Created.Add(source);
            return new PassThroughConverter();
        }
    }

    private sealed class Collector
    {
        public readonly List<byte[]> Packets = new();
        public void Add(byte[] p) { lock (Packets) Packets.Add(p); }
        public List<byte[]> Snapshot() { lock (Packets) return Packets.ToList(); }

        public static (uint seq, bool silent) Parse(byte[] p)
        {
            Assert.True(StreamProtocol.TryParsePacketHeader(p, out var h));
            bool silent = p.AsSpan(StreamProtocol.PacketHeaderSize).ToArray().All(b => b == 0);
            return (h.Sequence, silent);
        }
    }

    private static TransmissionPipeline Make(Func<ICaptureSource> capture, FakeConverterFactory? factory = null) =>
        new(capture, factory ?? new FakeConverterFactory());

    [Fact]
    public async Task WhenCaptureGoesQuiet_PipelineKeepsStreamAliveAtRealtimeRate()
    {
        var fake = new FakeCapture(Pcm48);
        var col = new Collector();
        using var pipeline = Make(() => fake);
        pipeline.PacketReady += col.Add;
        pipeline.Start();

        await fake.PlayAsync(300);                 // audio real
        int realAudio = col.Snapshot().Count;
        await Task.Delay(1500);                    // WASAPI no entrega NADA: ni un callback

        var all = col.Snapshot();
        var idlePackets = all.Skip(realAudio).ToList();

        // 1) Hay silencio generado, y casi todo lo posterior a los 100 ms de umbral es silencio
        int silentCount = idlePackets.Count(p => Collector.Parse(p).silent);
        double idleSeconds = silentCount * 0.010;
        // 1.5 s de espera − 0.1 s de umbral = 1.4 s esperados (tolerancia para el timer de Windows)
        Assert.InRange(idleSeconds, 1.15, 1.55);

        // 2) Secuencia contigua de principio a fin (sin saltos ni duplicados)
        var seqs = all.Select(p => Collector.Parse(p).seq).ToList();
        for (int i = 1; i < seqs.Count; i++) Assert.Equal(seqs[i - 1] + 1, seqs[i]);

        // 3) Todos los paquetes tienen el tamaño fijo de 10 ms
        Assert.All(all, p => Assert.Equal(StreamProtocol.PacketHeaderSize + 1920, p.Length));
    }

    [Fact]
    public async Task WhenAudioResumesAfterIdle_NoExtraLatencyIsAccumulated()
    {
        var fake = new FakeCapture(Pcm48);
        var col = new Collector();
        using var pipeline = Make(() => fake);
        pipeline.PacketReady += col.Add;
        pipeline.Start();

        var sw = Stopwatch.StartNew();
        await fake.PlayAsync(200);
        await Task.Delay(1000);
        await fake.PlayAsync(500, amp: 0.8);
        sw.Stop();

        // La línea de tiempo del stream (paquetes × 10 ms) no puede adelantarse al reloj real:
        // si lo hiciera, el receptor acumularía latencia que nunca recuperaría.
        double streamSeconds = col.Snapshot().Count * 0.010;
        double wallSeconds = sw.Elapsed.TotalSeconds;
        Assert.True(streamSeconds <= wallSeconds + 0.05,
            $"El stream ({streamSeconds:F2} s) supera al reloj ({wallSeconds:F2} s): latencia acumulada");
        Assert.True(streamSeconds >= wallSeconds - 0.15,
            $"El stream ({streamSeconds:F2} s) va muy por detrás del reloj ({wallSeconds:F2} s): se perdió audio");

        // El último paquete debe contener audio real (la reanudación funcionó)
        Assert.False(Collector.Parse(col.Snapshot()[^3]).silent);
    }

    [Fact]
    public async Task WhenDeviceChanges_CaptureRestartsOnNewDevice_WithNewConverterForNewFormat()
    {
        var first = new FakeCapture(Pcm48);
        var second = new FakeCapture(new CaptureFormat(44100, 2, 16, false)); // otro dispositivo, otra frecuencia
        var queue = new Queue<FakeCapture>(new[] { first, second });
        var col = new Collector();
        var statuses = new List<string>();
        var factory = new FakeConverterFactory();

        using var pipeline = Make(() => queue.Dequeue(), factory);
        pipeline.PacketReady += col.Add;
        pipeline.Status += s => { lock (statuses) statuses.Add(s); };
        pipeline.Start();
        await first.PlayAsync(200);

        // Windows invalida el dispositivo (p. ej. se conectan auriculares)
        first.Fail(new InvalidOperationException("AUDCLNT_E_DEVICE_INVALIDATED"));

        // El pipeline debe reiniciar solo, sobre el segundo dispositivo
        var sw = Stopwatch.StartNew();
        while (!second.Started && sw.ElapsedMilliseconds < 5000) await Task.Delay(20);
        Assert.True(second.Started, "No se reinició la captura");
        Assert.True(first.Disposed, "No se liberó la captura anterior");

        await second.PlayAsync(300);

        // Un conversor por dispositivo/formato: el segundo no hereda el estado del primero
        lock (factory.Created)
            Assert.Equal(new[] { Pcm48, new CaptureFormat(44100, 2, 16, false) }, factory.Created.ToArray());

        var seqs = col.Snapshot().Select(p => Collector.Parse(p).seq).ToList();
        for (int i = 1; i < seqs.Count; i++) Assert.Equal(seqs[i - 1] + 1, seqs[i]);
        Assert.False(Collector.Parse(col.Snapshot()[^2]).silent);
        lock (statuses) Assert.Contains(statuses, s => s.Contains("reiniciando", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task WhenConverterRejectsFormat_ErrorIsReportedOnce_AndPipelineKeepsRunning()
    {
        var fake = new FakeCapture(new CaptureFormat(48000, 2, 8, false));
        var statuses = new List<string>();
        using var pipeline = new TransmissionPipeline(() => fake, new ThrowingConverterFactory());
        pipeline.Status += s => { lock (statuses) statuses.Add(s); };
        pipeline.Start();

        await fake.PlayAsync(200); // 20 bloques que fallan: el mensaje no debe repetirse 20 veces

        lock (statuses) Assert.Single(statuses, s => s.StartsWith("Error de audio"));
        Assert.True(pipeline.IsRunning);
    }

    private sealed class ThrowingConverterFactory : IPcmConverterFactory
    {
        public IPcmConverter Create(CaptureFormat source) => throw new NotSupportedException("8 bits no soportado");
    }

    [Fact]
    public void Stop_ReleasesCapture_AndRestartAfterStopWorks()
    {
        var cap1 = new FakeCapture(Pcm48);
        var cap2 = new FakeCapture(Pcm48);
        var queue = new Queue<FakeCapture>(new[] { cap1, cap2 });
        using var pipeline = Make(() => queue.Dequeue());

        pipeline.Start();
        Assert.True(pipeline.IsRunning);
        pipeline.Stop();
        Assert.False(pipeline.IsRunning);
        Assert.True(cap1.Disposed);

        pipeline.Start();
        Assert.True(cap2.Started);
        pipeline.Stop();
    }

    [Fact]
    public void Start_WhenCaptureFails_LeavesPipelineStopped_AndRethrows()
    {
        using var pipeline = Make(() => new ThrowingCapture());
        Assert.Throws<InvalidOperationException>(() => pipeline.Start());
        Assert.False(pipeline.IsRunning);
    }

    private sealed class ThrowingCapture : ICaptureSource
    {
        public event Action<byte[], int, CaptureFormat>? DataAvailable { add { } remove { } }
        public event Action<Exception?>? Stopped { add { } remove { } }
        public CaptureFormat? Format => null;
        public void Start() => throw new InvalidOperationException("sin dispositivo de audio");
        public void Stop() { }
        public void Dispose() { }
    }
}
