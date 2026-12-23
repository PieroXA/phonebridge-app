using PhoneBridge.Application;
using PhoneBridge.Domain;

namespace PhoneBridge.Tests.Application;

/// <summary>Pruebas del servicio con un transporte y una captura falsos.</summary>
public class TransmissionServiceTests
{
    private sealed class FakeTransport : IPacketTransport
    {
        public bool IsRunning { get; private set; }
        public int Port { get; private set; }
        public bool HasClient { get; set; }
        public string? ClientEndpoint { get; set; }
        public long PacketsSent { get; set; }
        public long BytesSent { get; set; }
        public long PacketsDropped { get; set; }
        public int Disposed, Stopped;
        public readonly List<byte[]> Published = new();

        public event Action<string>? StatusChanged;
        public event Action<string?>? ClientChanged;

        public void Start(int port) { IsRunning = true; Port = port; StatusChanged?.Invoke($"Escuchando {port}"); }
        public Task StopAsync() { IsRunning = false; Stopped++; return Task.CompletedTask; }
        public void Publish(byte[] packet) { lock (Published) Published.Add(packet); }
        public void Dispose() => Disposed++;
        public void RaiseClient(string? endpoint) => ClientChanged?.Invoke(endpoint);
    }

    private sealed class SilentCapture : ICaptureSource
    {
        public static bool FailOnStart;
        public event Action<byte[], int, CaptureFormat>? DataAvailable { add { } remove { } }
        public event Action<Exception?>? Stopped { add { } remove { } }
        public CaptureFormat? Format => new CaptureFormat(48000, 2, 16, false);
        public void Start() { if (FailOnStart) throw new InvalidOperationException("sin dispositivo"); }
        public void Stop() { }
        public void Dispose() { }
    }

    private sealed class NoConverterFactory : IPcmConverterFactory
    {
        public IPcmConverter Create(CaptureFormat source) => throw new NotSupportedException();
    }

    private static (TransmissionService svc, FakeTransport transport) Make()
    {
        SilentCapture.FailOnStart = false;
        var transport = new FakeTransport();
        var svc = new TransmissionService(
            new TransmissionPipeline(() => new SilentCapture(), new NoConverterFactory()), transport);
        return (svc, transport);
    }

    [Fact]
    public async Task Start_OpensTransportOnRequestedPort_AndStopClosesIt()
    {
        var (svc, transport) = Make();
        using var _ = svc;
        svc.Start(4321);

        Assert.True(svc.IsRunning);
        Assert.True(transport.IsRunning);
        Assert.Equal(4321, svc.Port);

        await svc.StopAsync();
        Assert.False(svc.IsRunning);
        Assert.False(transport.IsRunning);
    }

    [Fact]
    public async Task PacketsFromThePipelineReachTheTransport_WhenCaptureIsIdle()
    {
        var (svc, transport) = Make();
        using var _ = svc;
        svc.Start(1);
        // Pasado el umbral de inactividad el pipeline genera silencio: se espera con tolerancia (un equipo cargado tarda).
        var sw = System.Diagnostics.Stopwatch.StartNew();
        bool any = false;
        while (!any && sw.ElapsedMilliseconds < 5000)
        {
            await Task.Delay(20);
            lock (transport.Published) any = transport.Published.Count > 0;
        }

        Assert.True(any, "No llegó ningún paquete de silencio al transporte");
        await svc.StopAsync();
    }

    [Fact]
    public void Start_WhenCaptureFails_ClosesTheTransportAndRethrows()
    {
        var (svc, transport) = Make();
        SilentCapture.FailOnStart = true;

        Assert.Throws<InvalidOperationException>(() => svc.Start(1));
        Assert.False(svc.IsRunning);
        Assert.True(transport.Disposed >= 1, "No debe quedar el puerto abierto si falla la captura");
    }

    [Fact]
    public void StatusAndClientEventsAreForwarded()
    {
        var (svc, transport) = Make();
        using var _ = svc;
        var statuses = new List<string>();
        var clients = new List<string?>();
        svc.Status += statuses.Add;
        svc.ClientChanged += clients.Add;

        svc.Start(7);
        transport.RaiseClient("10.0.0.5:5555");
        transport.RaiseClient(null);

        Assert.Contains(statuses, s => s.Contains("Escuchando 7"));
        Assert.Equal(new string?[] { "10.0.0.5:5555", null }, clients);
    }

    [Fact]
    public void StatsReflectTransportCounters()
    {
        var (svc, transport) = Make();
        using var _ = svc;
        svc.Start(1);
        transport.HasClient = true;
        transport.ClientEndpoint = "1.2.3.4:5";
        transport.PacketsSent = 10;
        transport.BytesSent = 19320;
        transport.PacketsDropped = 2;

        var s = svc.Stats;
        Assert.True(s.IsRunning);
        Assert.True(s.HasClient);
        Assert.Equal("1.2.3.4:5", s.ClientEndpoint);
        Assert.Equal(10, s.PacketsSent);
        Assert.Equal(19320, s.BytesSent);
        Assert.Equal(2, s.PacketsDropped);
    }
}
