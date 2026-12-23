using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using PhoneBridge.Application;
using PhoneBridge.Domain;
using PhoneBridge.Infrastructure;

namespace PhoneBridge.Tests.Infrastructure;

public class TcpPacketServerTests
{
    private static byte[] MakePacket(uint seq)
    {
        var p = new byte[StreamProtocol.PacketHeaderSize + 1920];
        StreamProtocol.WritePacketHeader(p, 1920, seq, seq * 10);
        return p;
    }

    private static async Task<byte[]> ReadExactAsync(Stream s, int count, TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        var buf = new byte[count];
        int got = 0;
        while (got < count)
        {
            int n = await s.ReadAsync(buf.AsMemory(got), cts.Token);
            if (n == 0) throw new EndOfStreamException();
            got += n;
        }
        return buf;
    }

    private static async Task<TcpClient> ConnectAsync(TcpPacketServer server)
    {
        var c = new TcpClient();
        await c.ConnectAsync(IPAddress.Loopback, server.Port);
        return c;
    }

    private static async Task WaitUntil(Func<bool> condition, int timeoutMs = 5000)
    {
        var sw = Stopwatch.StartNew();
        while (!condition())
        {
            if (sw.ElapsedMilliseconds > timeoutMs) throw new TimeoutException("Condición no cumplida a tiempo");
            await Task.Delay(10);
        }
    }

    [Fact]
    public async Task Client_ReceivesHello_ThenContiguousPackets()
    {
        using var server = new TcpPacketServer();
        server.Start(0);
        using var client = await ConnectAsync(server);
        var stream = client.GetStream();
        await WaitUntil(() => server.HasClient);

        var hello = await ReadExactAsync(stream, StreamProtocol.HelloSize, TimeSpan.FromSeconds(3));
        Assert.True(StreamProtocol.TryParseHello(hello, out var fmt));
        Assert.Equal(AudioStreamFormat.Default, fmt);

        // El cliente lee mientras el servidor publica: no se puede suponer que el búfer del SO absorba
        // 20 paquetes sin leer (la cola es de 8 y el envío de 16 KB; en otro equipo se descartarían).
        var reader = Task.Run(async () =>
        {
            for (uint i = 0; i < 20; i++)
            {
                var header = await ReadExactAsync(stream, StreamProtocol.PacketHeaderSize, TimeSpan.FromSeconds(3));
                Assert.True(StreamProtocol.TryParsePacketHeader(header, out var h));
                Assert.Equal(i, h.Sequence);
                await ReadExactAsync(stream, h.PayloadLength, TimeSpan.FromSeconds(3));
            }
        });
        for (uint i = 0; i < 20; i++)
        {
            server.Publish(MakePacket(i));
            await Task.Delay(5);
        }
        await reader;
        Assert.Equal(20, server.PacketsSent);
    }

    [Fact]
    public async Task Publish_WithoutClient_DoesNotThrowOrAccumulate()
    {
        using var server = new TcpPacketServer();
        server.Start(0);
        for (uint i = 0; i < 1000; i++) server.Publish(MakePacket(i));
        Assert.Equal(0, server.PacketsSent);
        Assert.False(server.HasClient);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task StalledClient_NeverBlocksPublisher_AndOldPacketsAreDropped()
    {
        using var server = new TcpPacketServer();
        server.Start(0);
        using var client = await ConnectAsync(server); // conecta pero NO lee jamás
        await WaitUntil(() => server.HasClient);

        var sw = Stopwatch.StartNew();
        for (uint i = 0; i < 20_000; i++) server.Publish(MakePacket(i)); // ≈ 39 MB: desborda los búferes del kernel
        sw.Stop();

        Assert.True(sw.ElapsedMilliseconds < 2000, $"Publish bloqueó {sw.ElapsedMilliseconds} ms");
        await WaitUntil(() => server.PacketsDropped > 0);
        Assert.True(server.PacketsDropped > 1000);
    }

    [Fact]
    public async Task NewClient_ReplacesOldOne_AndOnlyNewOneReceivesAudio()
    {
        using var server = new TcpPacketServer();
        server.Start(0);

        using var a = await ConnectAsync(server);
        await WaitUntil(() => server.HasClient);
        await ReadExactAsync(a.GetStream(), StreamProtocol.HelloSize, TimeSpan.FromSeconds(3));
        string endpointA = server.ClientEndpoint!;

        using var b = await ConnectAsync(server);
        await WaitUntil(() => server.ClientEndpoint != endpointA && server.HasClient);
        await ReadExactAsync(b.GetStream(), StreamProtocol.HelloSize, TimeSpan.FromSeconds(3));

        // A debe ver el cierre de su conexión (EOF o reset)
        var drain = new byte[16];
        int n;
        try { n = await a.GetStream().ReadAsync(drain).AsTask().WaitAsync(TimeSpan.FromSeconds(3)); }
        catch (IOException) { n = 0; }
        Assert.Equal(0, n);

        // B recibe los paquetes nuevos
        for (uint i = 0; i < 5; i++) { server.Publish(MakePacket(i)); await Task.Delay(5); }
        var header = await ReadExactAsync(b.GetStream(), StreamProtocol.PacketHeaderSize, TimeSpan.FromSeconds(3));
        Assert.True(StreamProtocol.TryParsePacketHeader(header, out _));
        Assert.True(server.HasClient);
    }

    [Fact]
    public async Task ClientDisconnect_IsDetectedWhileStreaming_AndClientCanReconnect()
    {
        using var server = new TcpPacketServer();
        var events = new List<string?>();
        server.ClientChanged += e => { lock (events) events.Add(e); };
        server.Start(0);

        var first = await ConnectAsync(server);
        await WaitUntil(() => server.HasClient);
        await ReadExactAsync(first.GetStream(), StreamProtocol.HelloSize, TimeSpan.FromSeconds(3));
        first.Client.LingerState = new LingerOption(true, 0); // cierre abrupto (RST), como un Wi-Fi que se corta
        first.Close();

        // El pipeline real publica siempre (audio o silencio): la escritura revela la desconexión.
        uint seq = 0;
        await WaitUntil(() => { server.Publish(MakePacket(seq++)); return !server.HasClient; }, 5000);

        using var second = await ConnectAsync(server);
        await WaitUntil(() => server.HasClient);
        var hello = await ReadExactAsync(second.GetStream(), StreamProtocol.HelloSize, TimeSpan.FromSeconds(3));
        Assert.True(StreamProtocol.TryParseHello(hello, out _));

        lock (events) { Assert.Contains(null, events); Assert.True(events.Count(e => e is not null) >= 2); }
    }

    [Fact]
    public async Task StopAsync_ReleasesPortAndServerCanRestart()
    {
        var server = new TcpPacketServer();
        server.Start(0);
        int port = server.Port;
        using var client = await ConnectAsync(server);
        await WaitUntil(() => server.HasClient);

        await server.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(server.IsRunning);
        Assert.False(server.HasClient);

        // el puerto queda libre y el mismo objeto puede arrancar de nuevo
        server.Start(port);
        Assert.True(server.IsRunning);
        Assert.Equal(port, server.Port);
        server.Dispose();
    }

    [Fact]
    public void Start_OnBusyPort_ThrowsAddressInUse()
    {
        using var first = new TcpPacketServer();
        first.Start(0);
        using var second = new TcpPacketServer();
        var ex = Assert.Throws<SocketException>(() => second.Start(first.Port));
        Assert.Equal(SocketError.AddressAlreadyInUse, ex.SocketErrorCode);
    }

    [Fact]
    public async Task Dispose_FromSynchronizationContext_DoesNotDeadlock()
    {
        // La UI llama a Dispose() síncrono desde el hilo de WPF; con ConfigureAwait(false) no se cuelga.
        var server = new TcpPacketServer();
        server.Start(0);
        using var client = await ConnectAsync(server);
        await WaitUntil(() => server.HasClient);

        var done = Task.Run(() =>
        {
            var prev = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(new SingleThreadBlockingContext());
            try { server.Dispose(); }
            finally { SynchronizationContext.SetSynchronizationContext(prev); }
        });
        await done.WaitAsync(TimeSpan.FromSeconds(5));
    }

    // Contexto que nunca ejecuta continuaciones: si Dispose() las necesitara, se bloquearía.
    private sealed class SingleThreadBlockingContext : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) { /* se pierde a propósito */ }
    }

    /// <summary>Lee una trama completa: devuelve el pong si es de control, o la secuencia de audio.</summary>
    private static async Task<(Pong? Pong, uint Sequence)> ReadFrameAsync(Stream s)
    {
        var header = await ReadExactAsync(s, StreamProtocol.PacketHeaderSize, TimeSpan.FromSeconds(3));
        if (StreamProtocol.IsControlFrame(header))
        {
            var body = await ReadExactAsync(s, StreamProtocol.PongBodySize, TimeSpan.FromSeconds(3));
            Assert.True(StreamProtocol.TryParsePongBody(body, out var pong));
            return (pong, 0);
        }
        Assert.True(StreamProtocol.TryParsePacketHeader(header, out var h));
        await ReadExactAsync(s, h.PayloadLength, TimeSpan.FromSeconds(3));
        return (null, h.Sequence);
    }

    [Fact]
    public async Task Ping_IsAnsweredInOrderWithTheAudio_WithoutDisturbingTheAudio()
    {
        using var server = new TcpPacketServer();
        server.Start(0);
        using var client = await ConnectAsync(server);
        var stream = client.GetStream();
        await WaitUntil(() => server.HasClient);
        await ReadExactAsync(stream, StreamProtocol.HelloSize, TimeSpan.FromSeconds(3));

        // El cliente lee mientras el servidor publica: no se puede suponer que el búfer del SO absorba
        // 30 paquetes sin leer (la cola es de 8 y el envío de 16 KB; en otro equipo se descartarían).
        var seqs = new List<uint>();
        var pongs = new List<Pong>();
        var reader = Task.Run(async () =>
        {
            while (seqs.Count < 30 || pongs.Count < 3)
            {
                var (pong, seq) = await ReadFrameAsync(stream);
                if (pong is { } p) pongs.Add(p); else seqs.Add(seq);
            }
        });

        // Audio y sondeos entremezclados: 30 paquetes, un ping cada 10.
        var ping = new byte[StreamProtocol.PingSize];
        var pings = new List<uint>();
        for (uint i = 0; i < 30; i++)
        {
            if (i % 10 == 5)
            {
                StreamProtocol.WritePing(ping, new Ping(100 + i, 5000 + i));
                await stream.WriteAsync(ping);
                pings.Add(100 + i);
            }
            server.Publish(MakePacket(i));
            await Task.Delay(8);
        }
        await reader;

        Assert.Equal(Enumerable.Range(0, 30).Select(i => (uint)i), seqs); // el audio no se altera
        Assert.Equal(pings, pongs.Select(p => p.Id));
        Assert.All(pongs, p => Assert.Equal(p.Id - 100 + 5000, p.ClientTimeMs)); // eco exacto

        // Las estadísticas cuentan solo audio: los 3 pong no suman paquetes ni bytes enviados.
        await WaitUntil(() => server.PacketsSent >= 30);
        await Task.Delay(50);
        Assert.Equal(30, server.PacketsSent);
        Assert.Equal(30L * (StreamProtocol.PacketHeaderSize + 1920), server.BytesSent);
    }

    [Fact]
    public async Task GarbageFromClient_EndsTheSession()
    {
        using var server = new TcpPacketServer();
        server.Start(0);
        using var client = await ConnectAsync(server);
        var stream = client.GetStream();
        await WaitUntil(() => server.HasClient);
        await ReadExactAsync(stream, StreamProtocol.HelloSize, TimeSpan.FromSeconds(3));

        await stream.WriteAsync(new byte[StreamProtocol.PingSize].Select(_ => (byte)'Z').ToArray());
        await WaitUntil(() => !server.HasClient);
    }

    [Fact]
    public async Task ClientThatNeverPings_ReceivesAudioNormally_V1Behaviour()
    {
        using var server = new TcpPacketServer();
        server.Start(0);
        using var client = await ConnectAsync(server);
        var stream = client.GetStream();
        await WaitUntil(() => server.HasClient);
        await ReadExactAsync(stream, StreamProtocol.HelloSize, TimeSpan.FromSeconds(3));
        await Task.Delay(300); // un cliente mudo no debe cerrar la sesión
        Assert.True(server.HasClient);
        server.Publish(MakePacket(0));
        var (pong, seq) = await ReadFrameAsync(stream);
        Assert.Null(pong);
        Assert.Equal(0u, seq);
    }
}
