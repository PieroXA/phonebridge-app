using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using PhoneBridge.Application;
using PhoneBridge.Domain;
using PhoneBridge.Infrastructure;
using PhoneBridge.Tests.Application;

namespace PhoneBridge.Tests.Infrastructure;

/// <summary>Protocolo v3 en el servidor real: una conexión por función, micrófono teléfono → PC, sockets de verdad.</summary>
public class TcpMicrophoneServerTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);

    /// <summary>Paquete de micrófono de 10 ms (480 muestras mono) con contenido distinguible por <paramref name="id"/>.</summary>
    private static byte[] MicPacket(uint seq, int id)
    {
        var p = new byte[StreamProtocol.PacketHeaderSize + 960];
        StreamProtocol.WritePacketHeader(p, 960, seq, seq * 10);
        for (int i = 0; i < 960; i++) p[StreamProtocol.PacketHeaderSize + i] = (byte)(id * 7 + i);
        return p;
    }

    private static byte[] MicPayload(int id) => MicPacket(0, id)[StreamProtocol.PacketHeaderSize..];

    private static async Task<byte[]> ReadExactAsync(Stream s, int count)
    {
        using var cts = new CancellationTokenSource(Wait);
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

    private static async Task WaitUntil(Func<bool> condition, int timeoutMs = 5000)
    {
        var sw = Stopwatch.StartNew();
        while (!condition())
        {
            if (sw.ElapsedMilliseconds > timeoutMs) throw new TimeoutException("Condición no cumplida a tiempo");
            await Task.Delay(10);
        }
    }

    private static async Task<TcpClient> ConnectAsync(TcpPacketServer server)
    {
        var c = new TcpClient { NoDelay = true };
        await c.ConnectAsync(IPAddress.Loopback, server.Port);
        return c;
    }

    /// <summary>Conecta como lo haría el teléfono para el micrófono: saludo v3 primero.</summary>
    private static async Task<(TcpClient Client, NetworkStream Stream)> ConnectMicAsync(
        TcpPacketServer server, AudioStreamFormat? format = null)
    {
        var client = await ConnectAsync(server);
        var stream = client.GetStream();
        await stream.WriteAsync(StreamProtocol.CreateHello(format ?? AudioStreamFormat.Microphone, StreamFunction.Microphone));
        return (client, stream);
    }

    /// <summary>La conexión debe terminar (cierre limpio o reinicio) antes de que venza el tiempo.</summary>
    private static async Task AssertClosedAsync(NetworkStream stream)
    {
        using var cts = new CancellationTokenSource(Wait);
        var buf = new byte[64];
        int received = 0;
        try
        {
            int n;
            while ((n = await stream.ReadAsync(buf, cts.Token)) > 0) received += n; // consume lo que quede en vuelo
        }
        catch (IOException) { }
        catch (OperationCanceledException)
        {
            throw new TimeoutException($"La conexión no se cerró en {Wait.TotalSeconds} s (llegaron {received} bytes antes).");
        }
    }

    private sealed class Rig : IDisposable
    {
        public readonly TcpPacketServer Server = new(legacyGraceMs: 1500); // holgada: un runner cargado puede retrasar el saludo
        public readonly MicrophoneReceiver Receiver;
        public readonly FakePcmOutput Output = new();
        public readonly ConcurrentQueue<string?> Disconnections = new();
        public int OutputsCreated;

        public Rig(bool enable = true)
        {
            Receiver = new MicrophoneReceiver(Server, _ => { Interlocked.Increment(ref OutputsCreated); return Output; });
            Server.MicrophoneDisconnected += reason => Disconnections.Enqueue(reason);
            Server.Start(0);
            Receiver.Enabled = enable;
        }

        public void Dispose()
        {
            Receiver.Dispose();
            Server.Dispose();
        }
    }

    [Fact]
    public async Task Microphone_ReceivesTheServerAcceptanceHello_ThenAudioArrivesInOrderAndIntact()
    {
        using var rig = new Rig();
        var (client, stream) = await ConnectMicAsync(rig.Server);
        using var _ = client;

        var reply = await ReadExactAsync(stream, StreamProtocol.HelloSize);
        Assert.True(StreamProtocol.TryReadHello(reply, out var hello));
        Assert.Equal(new StreamHello(AudioStreamFormat.Microphone, 3, StreamFunction.Microphone), hello);

        for (uint i = 0; i < 30; i++) await stream.WriteAsync(MicPacket(100 + i, (int)i));
        await WaitUntil(() => rig.Receiver.Stats.PacketsReceived == 30);

        var written = rig.Output.Written;
        Assert.Equal(30, written.Count);
        for (int i = 0; i < 30; i++) Assert.Equal(MicPayload(i), written[i]);
        var s = rig.Receiver.Stats;
        Assert.True(s.IsConnected);
        Assert.Equal(0, s.PacketsLost);
        Assert.Equal(0, s.PacketsRejected);
        Assert.Equal(30 * 960, s.BytesReceived);
    }

    // Control negativo (criterio 2) con sockets reales: un paquete que no llega debe verse como pérdida.
    [Fact]
    public async Task APacketRemovedFromTheStream_IsDetectedAsLoss()
    {
        using var rig = new Rig();
        var (client, stream) = await ConnectMicAsync(rig.Server);
        using var _ = client;
        await ReadExactAsync(stream, StreamProtocol.HelloSize);

        for (uint i = 0; i < 20; i++)
        {
            if (i == 7) continue; // el paquete que "se pierde"
            await stream.WriteAsync(MicPacket(i, (int)i));
        }
        await WaitUntil(() => rig.Receiver.Stats.PacketsReceived == 19);

        Assert.Equal(1, rig.Receiver.Stats.PacketsLost);
    }

    [Fact]
    public async Task Microphone_IsRejected_WhenTheUserDidNotEnableItOnThePc()
    {
        using var rig = new Rig(enable: false);
        var statuses = new ConcurrentQueue<string>();
        rig.Server.StatusChanged += statuses.Enqueue;
        var (client, stream) = await ConnectMicAsync(rig.Server);
        using var _ = client;

        await AssertClosedAsync(stream);
        Assert.Equal(0, rig.OutputsCreated);
        Assert.False(rig.Receiver.Stats.IsConnected);
        Assert.Contains(statuses, m => m.Contains("no está activado"));
    }

    [Fact]
    public async Task Microphone_WithAnotherFormat_IsRejected()
    {
        using var rig = new Rig();
        var (client, stream) = await ConnectMicAsync(rig.Server, new AudioStreamFormat(44100, 2, 16));
        using var _ = client;

        await AssertClosedAsync(stream);
        Assert.Equal(0, rig.OutputsCreated);
    }

    [Fact]
    public async Task GarbageInsteadOfAHello_IsRejected_AndTheSpeakerIsUnaffected()
    {
        using var rig = new Rig();
        using var garbage = await ConnectAsync(rig.Server);
        var gs = garbage.GetStream();
        await gs.WriteAsync("GET / HTTP/1.1\r\n\r\n"u8.ToArray());
        await AssertClosedAsync(gs);
        Assert.False(rig.Server.HasClient);
    }

    [Fact]
    public async Task DisablingTheMicrophone_CutsTheLiveConnection()
    {
        using var rig = new Rig();
        var (client, stream) = await ConnectMicAsync(rig.Server);
        using var _ = client;
        await ReadExactAsync(stream, StreamProtocol.HelloSize);
        await WaitUntil(() => rig.Receiver.Stats.IsConnected);

        rig.Receiver.Enabled = false;

        await AssertClosedAsync(stream);
        await WaitUntil(() => !rig.Receiver.Stats.IsConnected);
        Assert.True(rig.Output.Disposed);
        Assert.Single(rig.Disconnections);
    }

    [Fact]
    public async Task ANewMicrophone_ReplacesTheOldOne()
    {
        using var rig = new Rig();
        var (c1, s1) = await ConnectMicAsync(rig.Server);
        using var _1 = c1;
        await ReadExactAsync(s1, StreamProtocol.HelloSize);
        await WaitUntil(() => rig.Receiver.Stats.IsConnected);

        var (c2, s2) = await ConnectMicAsync(rig.Server);
        using var _2 = c2;
        await ReadExactAsync(s2, StreamProtocol.HelloSize);

        await AssertClosedAsync(s1);
        await s2.WriteAsync(MicPacket(0, 1));
        await WaitUntil(() => rig.Receiver.Stats.PacketsReceived == 1);
        Assert.True(rig.Receiver.Stats.IsConnected);
        Assert.Equal(2, rig.OutputsCreated);
        Assert.Empty(rig.Disconnections); // el reemplazado no cuenta como desconexión: el micrófono sigue activo
    }

    [Fact]
    public async Task AnInvalidFrameHeader_EndsTheMicrophoneSession_WithAReason()
    {
        using var rig = new Rig();
        var (client, stream) = await ConnectMicAsync(rig.Server);
        using var _ = client;
        await ReadExactAsync(stream, StreamProtocol.HelloSize);
        await stream.WriteAsync(new byte[StreamProtocol.PacketHeaderSize]); // longitud 0: no es audio

        await AssertClosedAsync(stream);
        await WaitUntil(() => !rig.Disconnections.IsEmpty);
        Assert.Equal("trama inválida", rig.Disconnections.Single());
    }

    [Fact]
    public async Task PhoneDisconnecting_IsReported_AndItCanReconnect()
    {
        using var rig = new Rig();
        var (c1, s1) = await ConnectMicAsync(rig.Server);
        await ReadExactAsync(s1, StreamProtocol.HelloSize);
        await s1.WriteAsync(MicPacket(0, 0));
        await WaitUntil(() => rig.Receiver.Stats.PacketsReceived == 1);
        c1.Dispose();
        await WaitUntil(() => !rig.Receiver.Stats.IsConnected);

        var (c2, s2) = await ConnectMicAsync(rig.Server);
        using var _ = c2;
        await ReadExactAsync(s2, StreamProtocol.HelloSize);
        await s2.WriteAsync(MicPacket(900, 0)); // otra conexión: la secuencia puede empezar en cualquier número
        await WaitUntil(() => rig.Receiver.Stats.PacketsReceived == 1 && rig.Receiver.Stats.IsConnected);
        Assert.Equal(0, rig.Receiver.Stats.PacketsLost);
    }

    // Criterio 3: bocina y micrófono a la vez, cada uno por su socket, sin estorbarse.
    [Fact]
    public async Task SpeakerAndMicrophone_WorkAtTheSameTime()
    {
        using var rig = new Rig();
        using var speaker = await ConnectAsync(rig.Server); // cliente v2: no envía nada
        var ss = speaker.GetStream();
        var (mic, ms) = await ConnectMicAsync(rig.Server);
        using var _ = mic;

        var speakerHello = await ReadExactAsync(ss, StreamProtocol.HelloSize);
        Assert.True(StreamProtocol.TryReadHello(speakerHello, out var sh));
        Assert.Equal(new StreamHello(AudioStreamFormat.Default, 2, StreamFunction.Speaker), sh);
        await ReadExactAsync(ms, StreamProtocol.HelloSize);
        await WaitUntil(() => rig.Server.HasClient && rig.Receiver.Stats.IsConnected);

        var speakerReader = Task.Run(async () =>
        {
            for (uint i = 0; i < 20; i++)
            {
                var header = await ReadExactAsync(ss, StreamProtocol.PacketHeaderSize);
                Assert.True(StreamProtocol.TryParsePacketHeader(header, out var h));
                Assert.Equal(i, h.Sequence);
                await ReadExactAsync(ss, h.PayloadLength);
            }
        });
        for (uint i = 0; i < 20; i++)
        {
            var pcm = new byte[StreamProtocol.PacketHeaderSize + 1920];
            StreamProtocol.WritePacketHeader(pcm, 1920, i, i * 10);
            rig.Server.Publish(pcm);
            await ms.WriteAsync(MicPacket(i, (int)i));
            await Task.Delay(10);
        }
        await speakerReader.WaitAsync(Wait);
        await WaitUntil(() => rig.Receiver.Stats.PacketsReceived == 20);
        Assert.Equal(0, rig.Receiver.Stats.PacketsLost);

        // Si el micrófono se corta, la bocina sigue como si nada.
        rig.Receiver.Enabled = false;
        await WaitUntil(() => !rig.Receiver.Stats.IsConnected);
        Assert.True(rig.Server.HasClient);
    }

    [Fact]
    public async Task LegacyClient_GetsItsSpeakerHelloOnlyAfterTheGrace()
    {
        using var server = new TcpPacketServer();
        server.Start(0);
        using var client = await ConnectAsync(server);
        var sw = Stopwatch.StartNew();
        var hello = await ReadExactAsync(client.GetStream(), StreamProtocol.HelloSize);
        sw.Stop();

        Assert.True(StreamProtocol.TryReadHello(hello, out var h));
        Assert.Equal(StreamFunction.Speaker, h.Function);
        // La espera existe (el servidor da tiempo a un saludo v3) y es acotada.
        Assert.InRange(sw.ElapsedMilliseconds, StreamProtocol.LegacyClientGraceMs - 100, 3000);
    }

    [Fact]
    public async Task ClientDeclaringTheSpeaker_DoesNotWaitForTheGrace()
    {
        using var server = new TcpPacketServer();
        server.Start(0);
        using var client = await ConnectAsync(server);
        var stream = client.GetStream();
        var sw = Stopwatch.StartNew();
        await stream.WriteAsync(StreamProtocol.CreateHello(AudioStreamFormat.Default, StreamFunction.Speaker));
        var hello = await ReadExactAsync(stream, StreamProtocol.HelloSize);
        sw.Stop();

        Assert.True(StreamProtocol.TryReadHello(hello, out var h));
        Assert.Equal(new StreamHello(AudioStreamFormat.Default, 2, StreamFunction.Speaker), h); // la bocina sigue en v2
        Assert.True(sw.ElapsedMilliseconds < StreamProtocol.LegacyClientGraceMs - 100,
            $"tardó {sw.ElapsedMilliseconds} ms: no debería esperar la gracia");
    }

    [Fact]
    public async Task StopAsync_ClosesTheMicrophoneAndReleasesTheOutput()
    {
        using var rig = new Rig();
        var (client, stream) = await ConnectMicAsync(rig.Server);
        using var _ = client;
        await ReadExactAsync(stream, StreamProtocol.HelloSize);
        await WaitUntil(() => rig.Receiver.Stats.IsConnected);

        await rig.Server.StopAsync();

        await AssertClosedAsync(stream);
        Assert.False(rig.Receiver.Stats.IsConnected);
        Assert.True(rig.Output.Disposed);
    }

    [Fact]
    public async Task WhenTheOutputCannotBeOpened_TheMicrophoneSessionEnds_WithTheReason()
    {
        using var server = new TcpPacketServer();
        using var receiver = new MicrophoneReceiver(server, _ => throw new InvalidOperationException("sin dispositivo"));
        var reasons = new ConcurrentQueue<string?>();
        server.MicrophoneDisconnected += reasons.Enqueue;
        server.Start(0);
        receiver.Enabled = true;
        var (client, stream) = await ConnectMicAsync(server);
        using var _ = client;

        await AssertClosedAsync(stream);
        await WaitUntil(() => !reasons.IsEmpty);
        Assert.Equal("sin dispositivo", reasons.Single());
    }
}
