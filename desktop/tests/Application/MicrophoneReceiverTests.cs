using PhoneBridge.Application;
using PhoneBridge.Domain;

namespace PhoneBridge.Tests.Application;

/// <summary>Entrada de micrófono falsa: los tests disparan los eventos a mano.</summary>
public sealed class FakeMicrophoneIngress : IMicrophoneIngress
{
    private bool _accept;
    public bool AcceptMicrophone
    {
        get => _accept;
        set { _accept = value; if (!value) Disconnect(null); }
    }

    public bool Connected { get; private set; }
    public event Action<AudioStreamFormat, string>? MicrophoneConnected;
    public event Action<string?>? MicrophoneDisconnected;
    public event MicrophonePacketHandler? MicrophonePacketReceived;

    public void Connect(string endpoint = "127.0.0.1:50000")
    {
        Connected = true;
        MicrophoneConnected?.Invoke(AudioStreamFormat.Microphone, endpoint);
    }

    public void Disconnect(string? reason)
    {
        if (!Connected) return;
        Connected = false;
        MicrophoneDisconnected?.Invoke(reason);
    }

    public void Send(uint sequence, byte[] payload) =>
        MicrophonePacketReceived?.Invoke(new PacketHeader(payload.Length, sequence, sequence * 10), payload);

    public bool HasSubscribers => MicrophonePacketReceived is not null;
}

/// <summary>Salida de audio falsa: guarda lo escrito y si se liberó.</summary>
public sealed class FakePcmOutput : IPcmOutput
{
    public List<byte[]> Written { get; } = new();
    public bool Disposed { get; private set; }
    public void Write(ReadOnlySpan<byte> pcm) => Written.Add(pcm.ToArray());
    public void Dispose() => Disposed = true;
}

public class MicrophoneReceiverTests
{
    private readonly FakeMicrophoneIngress _ingress = new();
    private readonly List<FakePcmOutput> _outputs = new();
    private readonly List<AudioStreamFormat> _formats = new();

    private MicrophoneReceiver NewReceiver() => new(_ingress, format =>
    {
        _formats.Add(format);
        var o = new FakePcmOutput();
        _outputs.Add(o);
        return o;
    });

    /// <summary>Paquete de 10 ms mono (480 muestras) con valores distinguibles según <paramref name="id"/>.</summary>
    private static byte[] Payload(int id, short peak = 1000)
    {
        var b = new byte[960];
        for (int i = 0; i < 480; i++)
        {
            short v = (short)(i == 0 ? peak : (id * 31 + i) % 500);
            b[i * 2] = (byte)(v & 0xFF);
            b[i * 2 + 1] = (byte)(v >> 8);
        }
        return b;
    }

    [Fact]
    public void Enabled_IsTheIngressSwitch_AndStartsOff()
    {
        using var r = NewReceiver();
        Assert.False(r.Enabled);
        r.Enabled = true;
        Assert.True(_ingress.AcceptMicrophone);
        Assert.True(r.Stats.IsEnabled);
    }

    [Fact]
    public void PacketsInOrder_ReachTheOutputUntouched_WithNoLoss()
    {
        using var r = NewReceiver();
        r.Enabled = true;
        _ingress.Connect();
        Assert.Equal(AudioStreamFormat.Microphone, _formats.Single());

        for (uint i = 0; i < 50; i++) _ingress.Send(100 + i, Payload((int)i));

        var written = _outputs.Single().Written;
        Assert.Equal(50, written.Count);
        for (int i = 0; i < 50; i++) Assert.Equal(Payload(i), written[i]);
        var s = r.Stats;
        Assert.True(s.IsConnected);
        Assert.Equal(50, s.PacketsReceived);
        Assert.Equal(0, s.PacketsLost);
        Assert.Equal(0, s.PacketsRejected);
        Assert.Equal(50 * 960, s.BytesReceived);
    }

    // Control negativo (criterio 2): si falta un paquete en el medio, la métrica debe delatarlo.
    [Fact]
    public void AMissingPacket_IsDetectedAsLoss()
    {
        using var r = NewReceiver();
        r.Enabled = true;
        _ingress.Connect();
        _ingress.Send(0, Payload(0));
        _ingress.Send(1, Payload(1));
        // se quita el 2
        _ingress.Send(3, Payload(3));
        _ingress.Send(4, Payload(4));
        _ingress.Send(7, Payload(7)); // faltan 5 y 6

        var s = r.Stats;
        Assert.Equal(5, s.PacketsReceived);
        Assert.Equal(3, s.PacketsLost);
    }

    [Fact]
    public void TheFirstSequenceNumberIsArbitrary_AndTheCounterWrapsAround()
    {
        using var r = NewReceiver();
        r.Enabled = true;
        _ingress.Connect();
        _ingress.Send(uint.MaxValue - 1, Payload(0));
        _ingress.Send(uint.MaxValue, Payload(1));
        _ingress.Send(0, Payload(2)); // vuelta del contador: no es una pérdida
        Assert.Equal(0, r.Stats.PacketsLost);
        Assert.Equal(3, r.Stats.PacketsReceived);
    }

    [Fact]
    public void RepeatedOrLatePackets_AreRejectedAndNotPlayed()
    {
        using var r = NewReceiver();
        r.Enabled = true;
        _ingress.Connect();
        _ingress.Send(10, Payload(10));
        _ingress.Send(11, Payload(11));
        _ingress.Send(11, Payload(11)); // repetido
        _ingress.Send(9, Payload(9));   // atrasado
        _ingress.Send(12, Payload(12));

        Assert.Equal(3, _outputs.Single().Written.Count);
        var s = r.Stats;
        Assert.Equal(3, s.PacketsReceived);
        Assert.Equal(2, s.PacketsRejected);
        Assert.Equal(0, s.PacketsLost);
    }

    [Fact]
    public void AMisalignedPayload_IsRejectedBeforeItDesyncsTheAudio()
    {
        using var r = NewReceiver();
        r.Enabled = true;
        _ingress.Connect();
        _ingress.Send(0, new byte[961]); // un byte de más: medio frame
        _ingress.Send(1, Array.Empty<byte>());
        _ingress.Send(2, Payload(2));
        Assert.Single(_outputs.Single().Written);
        Assert.Equal(2, r.Stats.PacketsRejected);
    }

    [Fact]
    public void PeakLevelFollowsTheLastPacket()
    {
        using var r = NewReceiver();
        r.Enabled = true;
        _ingress.Connect();
        _ingress.Send(0, Payload(0, peak: 16384));
        Assert.Equal(0.5f, r.Stats.PeakLevel, 3);
        _ingress.Send(1, Payload(1, peak: -32768));
        Assert.Equal(1.0f, r.Stats.PeakLevel, 3);
        _ingress.Send(2, new byte[960]); // silencio
        Assert.Equal(0f, r.Stats.PeakLevel);
    }

    [Fact]
    public void Disconnect_ReleasesTheOutput_AndClearsTheConnectedState()
    {
        using var r = NewReceiver();
        r.Enabled = true;
        _ingress.Connect("10.0.0.5:4000");
        Assert.Equal("10.0.0.5:4000", r.Stats.Endpoint);
        _ingress.Send(0, Payload(0));

        _ingress.Disconnect("conexión perdida");

        Assert.True(_outputs.Single().Disposed);
        var s = r.Stats;
        Assert.False(s.IsConnected);
        Assert.Null(s.Endpoint);
        Assert.Equal(0f, s.PeakLevel);
        _ingress.Send(1, Payload(1)); // un paquete tardío no debe tocar una salida ya liberada
        Assert.Single(_outputs.Single().Written);
    }

    [Fact]
    public void Reconnecting_StartsFreshCountersAndANewOutput()
    {
        using var r = NewReceiver();
        r.Enabled = true;
        _ingress.Connect();
        _ingress.Send(5, Payload(0));
        _ingress.Send(9, Payload(1)); // 3 perdidos
        _ingress.Disconnect(null);

        _ingress.Connect();
        _ingress.Send(500, Payload(0)); // otra conexión: la primera secuencia puede ser cualquiera
        Assert.Equal(2, _outputs.Count);
        var s = r.Stats;
        Assert.Equal(1, s.PacketsReceived);
        Assert.Equal(0, s.PacketsLost);
    }

    [Fact]
    public void AConnectionThatReplacesAnother_DisposesThePreviousOutput()
    {
        using var r = NewReceiver();
        r.Enabled = true;
        _ingress.Connect("a");
        _ingress.Connect("b"); // el servidor reemplaza sin avisar de la desconexión de la primera
        Assert.True(_outputs[0].Disposed);
        Assert.False(_outputs[1].Disposed);
        Assert.Equal("b", r.Stats.Endpoint);
    }

    [Fact]
    public void WhenTheOutputCannotBeOpened_TheErrorReachesTheServer_AndNothingStaysConnected()
    {
        using var r = new MicrophoneReceiver(_ingress, _ => throw new InvalidOperationException("sin dispositivo"));
        r.Enabled = true;
        Assert.Throws<InvalidOperationException>(() => _ingress.Connect());
        Assert.False(r.Stats.IsConnected);
        _ingress.Send(0, Payload(0)); // sin salida: se ignora sin fallar
    }

    [Fact]
    public void Dispose_TurnsTheMicrophoneOffAndStopsListening()
    {
        var r = NewReceiver();
        r.Enabled = true;
        _ingress.Connect();
        r.Dispose();

        Assert.False(_ingress.AcceptMicrophone);
        Assert.True(_outputs.Single().Disposed);
        Assert.False(_ingress.HasSubscribers);
        r.Dispose(); // idempotente
    }
}
