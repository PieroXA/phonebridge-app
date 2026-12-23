using PhoneBridge.Domain;

namespace PhoneBridge.Tests.Domain;

public class ProtocolAndPacketizerTests
{
    [Fact]
    public void Hello_RoundTrips()
    {
        var hello = StreamProtocol.CreateHello(new AudioStreamFormat(48000, 2, 16));
        Assert.Equal(StreamProtocol.HelloSize, hello.Length);
        Assert.True(StreamProtocol.TryParseHello(hello, out var f));
        Assert.Equal(new AudioStreamFormat(48000, 2, 16), f);
    }

    [Fact]
    public void Hello_RejectsBadMagicVersionAndTruncation()
    {
        var hello = StreamProtocol.CreateHello(AudioStreamFormat.Default);
        var badMagic = (byte[])hello.Clone(); badMagic[0] = (byte)'X';
        var badVersion = (byte[])hello.Clone(); badVersion[4] = 99;
        Assert.False(StreamProtocol.TryParseHello(badMagic, out _));
        Assert.False(StreamProtocol.TryParseHello(badVersion, out _));
        Assert.False(StreamProtocol.TryParseHello(hello.AsSpan(0, 11), out _));
    }

    [Fact]
    public void PacketHeader_RoundTripsAndRejectsInsaneLengths()
    {
        var buf = new byte[StreamProtocol.PacketHeaderSize];
        StreamProtocol.WritePacketHeader(buf, 1920, 0xFFFFFFFE, 123456);
        Assert.True(StreamProtocol.TryParsePacketHeader(buf, out var h));
        Assert.Equal(new PacketHeader(1920, 0xFFFFFFFE, 123456), h);

        StreamProtocol.WritePacketHeader(buf, StreamProtocol.MaxPayloadBytes + 1, 0, 0);
        Assert.False(StreamProtocol.TryParsePacketHeader(buf, out _));
        StreamProtocol.WritePacketHeader(buf, 0, 0, 0);
        Assert.False(StreamProtocol.TryParsePacketHeader(buf, out _));
    }

    [Fact]
    public void Packetizer_EmitsFixedSizePackets_WithContiguousSequenceAndTimestamps()
    {
        var packets = new List<byte[]>();
        var p = new AudioPacketizer(AudioStreamFormat.Default, packets.Add);

        // 7 bloques de tamaño irregular (en frames de 4 bytes) que suman 3000 frames = 6.25 paquetes
        foreach (int frames in new[] { 1, 479, 1000, 3, 517, 800, 200 })
            p.Append(new byte[frames * 4]);

        Assert.Equal(6, packets.Count);
        for (int i = 0; i < packets.Count; i++)
        {
            Assert.Equal(StreamProtocol.PacketHeaderSize + 1920, packets[i].Length);
            Assert.True(StreamProtocol.TryParsePacketHeader(packets[i], out var h));
            Assert.Equal(1920, h.PayloadLength);
            Assert.Equal((uint)i, h.Sequence);
            Assert.Equal((uint)(i * 10), h.TimestampMs);
        }
    }

    [Fact]
    public void Packetizer_PreservesPcmBytesInOrder()
    {
        var packets = new List<byte[]>();
        var p = new AudioPacketizer(AudioStreamFormat.Default, packets.Add);
        var pcm = new byte[480 * 4 * 3];
        new Random(7).NextBytes(pcm);
        for (int pos = 0; pos < pcm.Length; pos += 1000) // 1000 es múltiplo de 4
            p.Append(pcm.AsSpan(pos, Math.Min(1000, pcm.Length - pos)));

        var joined = packets.SelectMany(x => x.Skip(StreamProtocol.PacketHeaderSize)).ToArray();
        Assert.Equal(pcm, joined);
    }

    [Fact]
    public void Packetizer_SilenceCompletesPartialPacket_AndKeepsRealtimeTimeline()
    {
        var packets = new List<byte[]>();
        var p = new AudioPacketizer(AudioStreamFormat.Default, packets.Add);
        var audio = Enumerable.Repeat((byte)0x55, 100 * 4).ToArray();
        p.Append(audio);
        p.AppendSilence(380); // 100 + 380 = 480 frames → un paquete

        Assert.Single(packets);
        var payload = packets[0].AsSpan(StreamProtocol.PacketHeaderSize);
        Assert.True(payload[..400].ToArray().All(b => b == 0x55));
        Assert.True(payload[400..].ToArray().All(b => b == 0));
    }

    [Fact]
    public void Packetizer_RejectsPartialFrames()
    {
        var p = new AudioPacketizer(AudioStreamFormat.Default, _ => { });
        Assert.Throws<ArgumentException>(() => p.Append(new byte[6]));
    }

    [Fact]
    public void SpeakerHello_StaysVersion2_AndParsingAcceptsV1ToV3ButNotNewer()
    {
        var hello = StreamProtocol.CreateHello(AudioStreamFormat.Default);
        Assert.Equal(2, hello[4]);
        Assert.True(StreamProtocol.TryParseHello(hello, out _, out var v2));
        Assert.Equal(2, v2);

        var v1 = (byte[])hello.Clone(); v1[4] = 1;
        Assert.True(StreamProtocol.TryParseHello(v1, out _, out var ver1));
        Assert.Equal(1, ver1);

        var v4 = (byte[])hello.Clone(); v4[4] = 4;
        var v0 = (byte[])hello.Clone(); v0[4] = 0;
        Assert.False(StreamProtocol.TryParseHello(v4, out _));
        Assert.False(StreamProtocol.TryParseHello(v0, out _));
    }

    // Bytes de referencia idénticos a los de las pruebas de Kotlin (garantía de que ambos lados hablan igual).
    private static readonly byte[] MicrophoneHelloGolden =
        { 0x50, 0x43, 0x53, 0x50, 0x03, 0x01, 0x10, 0x01, 0x80, 0xBB, 0x00, 0x00 }; // "PCSP", v3, mono, 16 bits, mic, 48000
    private static readonly byte[] SpeakerHelloGolden =
        { 0x50, 0x43, 0x53, 0x50, 0x02, 0x02, 0x10, 0x00, 0x80, 0xBB, 0x00, 0x00 }; // "PCSP", v2, estéreo, 16 bits, 48000

    [Fact]
    public void FunctionHello_MatchesTheGoldenBytesSharedWithTheAndroidSide()
    {
        Assert.Equal(MicrophoneHelloGolden, StreamProtocol.CreateHello(new AudioStreamFormat(48000, 1, 16), StreamFunction.Microphone));
        Assert.Equal(SpeakerHelloGolden, StreamProtocol.CreateHello(AudioStreamFormat.Default));
    }

    [Fact]
    public void FunctionHello_RoundTripsEveryFunction()
    {
        foreach (var function in new[] { StreamFunction.Speaker, StreamFunction.Microphone })
        {
            var bytes = StreamProtocol.CreateHello(new AudioStreamFormat(48000, 1, 16), function);
            Assert.True(StreamProtocol.TryReadHello(bytes, out StreamHello hello));
            Assert.Equal(new StreamHello(new AudioStreamFormat(48000, 1, 16), 3, function), hello);
        }
    }

    [Fact]
    public void Hello_V1AndV2IgnoreTheReservedByte_V3RejectsUnknownFunctions()
    {
        // Un servidor v2 viejo podría dejar basura en el byte reservado: se sigue tratando como bocina.
        var v2 = StreamProtocol.CreateHello(AudioStreamFormat.Default); v2[7] = 9;
        Assert.True(StreamProtocol.TryReadHello(v2, out StreamHello old));
        Assert.Equal(StreamFunction.Speaker, old.Function);

        var v3 = StreamProtocol.CreateHello(AudioStreamFormat.Default, StreamFunction.Microphone); v3[7] = 2;
        Assert.False(StreamProtocol.TryReadHello(v3, out StreamHello _));
    }

    [Fact]
    public void LegacyGrace_IsShortEnoughForConnectingButLongerThanALoopbackRoundTrip()
    {
        Assert.InRange(StreamProtocol.LegacyClientGraceMs, 100, 500);
    }

    // Bytes de referencia idénticos a los de las pruebas de Kotlin (cámara, v4).
    private static readonly byte[] CameraHelloGolden =
    {
        0x50, 0x43, 0x53, 0x50, 0x04, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, 0x00, // "PCSP", v4, sin audio, función 2
        0x01, 0x00, 0x80, 0x07, 0x38, 0x04, 0x1E, 0x00, 0x20, 0x4E, 0x00, 0x00, // H.264, 1920x1080, 30 fps, 20000 kbps
    };
    private static readonly VideoStreamFormat Full = new(VideoCodec.H264, 1920, 1080, 30, 20_000);

    [Fact]
    public void CameraHello_MatchesTheGoldenBytesSharedWithTheAndroidSide()
    {
        Assert.Equal(CameraHelloGolden, StreamProtocol.CreateCameraHello(Full));
        Assert.True(StreamProtocol.TryReadCameraHello(CameraHelloGolden, out var format));
        Assert.Equal(Full, format);
    }

    [Fact]
    public void CameraHello_IsNotAnAudioHello_SoOldParsersRejectIt()
    {
        Assert.True(StreamProtocol.IsCameraHelloPrefix(CameraHelloGolden.AsSpan(0, StreamProtocol.HelloSize)));
        Assert.False(StreamProtocol.TryReadHello(CameraHelloGolden, out StreamHello _));
        Assert.False(StreamProtocol.IsCameraHelloPrefix(StreamProtocol.CreateHello(AudioStreamFormat.Default)));
        Assert.False(StreamProtocol.IsCameraHelloPrefix(
            StreamProtocol.CreateHello(AudioStreamFormat.Microphone, StreamFunction.Microphone)));
    }

    [Theory]
    [InlineData(5, 1)]      // canales de audio distintos de 0
    [InlineData(6, 16)]     // bits de audio distintos de 0
    [InlineData(8, 1)]      // frecuencia distinta de 0
    [InlineData(12, 0)]     // códec 0 no existe
    [InlineData(12, 2)]     // códec desconocido
    [InlineData(13, 1)]     // reservado distinto de 0
    [InlineData(14, 0x81)]  // ancho impar (1921)
    [InlineData(16, 0x39)]  // alto impar (1081)
    [InlineData(18, 0)]     // 0 fps
    [InlineData(19, 0x01)]  // 286 fps
    public void CameraHello_RejectsEveryInvalidField(int index, byte value)
    {
        var bytes = (byte[])CameraHelloGolden.Clone();
        bytes[index] = value;
        Assert.False(StreamProtocol.TryReadCameraHello(bytes, out _));
    }

    [Fact]
    public void CameraHello_RejectsTruncationBadMagicAndOutOfRangeSizes()
    {
        Assert.False(StreamProtocol.TryReadCameraHello(CameraHelloGolden.AsSpan(0, 23), out _));
        var badMagic = (byte[])CameraHelloGolden.Clone(); badMagic[0] = (byte)'X';
        Assert.False(StreamProtocol.TryReadCameraHello(badMagic, out _));
        Assert.False(StreamProtocol.TryReadCameraHello(StreamProtocol.CreateCameraHello(Full with { Width = 8 }), out _));
        Assert.False(StreamProtocol.TryReadCameraHello(StreamProtocol.CreateCameraHello(Full with { Width = 7682 }), out _));
        Assert.False(StreamProtocol.TryReadCameraHello(StreamProtocol.CreateCameraHello(Full with { BitrateKbps = 50 }), out _));
        Assert.False(StreamProtocol.TryReadCameraHello(StreamProtocol.CreateCameraHello(Full with { BitrateKbps = 300_000 }), out _));
        Assert.True(StreamProtocol.TryReadCameraHello(StreamProtocol.CreateCameraHello(Full with { Width = 3840, Height = 2160, Fps = 60 }), out _));
    }

    [Fact]
    public void VideoPacketHeader_AllowsKeyframesBeyondTheAudioLimit()
    {
        var buf = new byte[StreamProtocol.PacketHeaderSize];
        StreamProtocol.WritePacketHeader(buf, 200_000, 7, 1234);
        Assert.True(StreamProtocol.TryParseVideoPacketHeader(buf, out var h));
        Assert.Equal(new PacketHeader(200_000, 7, 1234), h);
        Assert.False(StreamProtocol.TryParsePacketHeader(buf, out _)); // el audio sigue limitado a 64 KiB

        StreamProtocol.WritePacketHeader(buf, StreamProtocol.MaxVideoPayloadBytes, 0, 0);
        Assert.True(StreamProtocol.TryParseVideoPacketHeader(buf, out _));
        StreamProtocol.WritePacketHeader(buf, StreamProtocol.MaxVideoPayloadBytes + 1, 0, 0);
        Assert.False(StreamProtocol.TryParseVideoPacketHeader(buf, out _));
        StreamProtocol.WritePacketHeader(buf, 0, 0, 0);
        Assert.False(StreamProtocol.TryParseVideoPacketHeader(buf, out _));
    }

    [Fact]
    public void KeyframeRequest_IsOneByteK_AndRejectsOthers()
    {
        Assert.Equal(new byte[] { 0x4B }, StreamProtocol.CreateKeyframeRequest());
        Assert.True(StreamProtocol.TryParseKeyframeRequest(new byte[] { 0x4B }));
        Assert.False(StreamProtocol.TryParseKeyframeRequest(new byte[] { 0x50 })); // un ping no es una petición
        Assert.False(StreamProtocol.TryParseKeyframeRequest(ReadOnlySpan<byte>.Empty));
    }

    [Fact]
    public void IsH264Keyframe_DetectsIdrAndRejectsOtherFrames()
    {
        byte[] sps = { 0, 0, 0, 1, 0x67, 0x42, 0x00, 0x1F }, pps = { 0, 0, 0, 1, 0x68, 0xCE };
        byte[] idr = { 0, 0, 1, 0x65, 0x88, 0x84 }, delta = { 0, 0, 0, 1, 0x41, 0x9A, 0x24 };
        byte[] sei = { 0, 0, 1, 0x06, 0x05, 0x01 };

        Assert.True(StreamProtocol.IsH264Keyframe(sps.Concat(pps).Concat(idr).ToArray()));    // SPS+PPS+IDR
        Assert.True(StreamProtocol.IsH264Keyframe(sei.Concat(idr).ToArray()));                // SEI delante
        Assert.False(StreamProtocol.IsH264Keyframe(delta));                                    // control negativo: P
        Assert.False(StreamProtocol.IsH264Keyframe(sps.Concat(pps).ToArray()));                // solo parámetros
        Assert.False(StreamProtocol.IsH264Keyframe(Array.Empty<byte>()));
        Assert.False(StreamProtocol.IsH264Keyframe(new byte[] { 0x65, 0x88, 0x84 }));          // sin código de inicio
        // un 0x65 dentro de los datos de un fotograma delta no es un IDR
        Assert.False(StreamProtocol.IsH264Keyframe(delta.Concat(new byte[] { 0x65, 0x65 }).ToArray()));
    }

    [Fact]
    public void Ping_RoundTripsAndRejectsGarbage()
    {
        var buf = new byte[StreamProtocol.PingSize];
        StreamProtocol.WritePing(buf, new Ping(0xFFFFFFFF, 123456789));
        Assert.True(StreamProtocol.TryParsePing(buf, out var p));
        Assert.Equal(new Ping(0xFFFFFFFF, 123456789), p);

        buf[0] = (byte)'X';
        Assert.False(StreamProtocol.TryParsePing(buf, out _));
        Assert.False(StreamProtocol.TryParsePing(buf.AsSpan(0, 8), out _));
    }

    [Fact]
    public void PongFrame_HasControlHeader_AndRoundTrips()
    {
        var frame = new byte[StreamProtocol.PongFrameSize];
        StreamProtocol.WritePongFrame(frame, new Pong(7, 1000, 2000));

        Assert.Equal(24, frame.Length);
        Assert.True(StreamProtocol.IsControlFrame(frame));
        Assert.False(StreamProtocol.TryParsePacketHeader(frame, out _)); // no es audio
        Assert.True(StreamProtocol.TryParsePongBody(frame.AsSpan(StreamProtocol.PacketHeaderSize), out var pong));
        Assert.Equal(new Pong(7, 1000, 2000), pong);

        var audio = new byte[StreamProtocol.PacketHeaderSize];
        StreamProtocol.WritePacketHeader(audio, 1920, 1, 10);
        Assert.False(StreamProtocol.IsControlFrame(audio));
    }

    // Bytes de referencia idénticos a los de las pruebas de Kotlin (ambos lados hablan igual).
    [Fact]
    public void PingAndPong_MatchTheGoldenBytesSharedWithTheAndroidSide()
    {
        var ping = new byte[StreamProtocol.PingSize];
        StreamProtocol.WritePing(ping, new Ping(1, 2));
        Assert.Equal(new byte[] { 0x50, 1, 0, 0, 0, 2, 0, 0, 0 }, ping);

        var frame = new byte[StreamProtocol.PongFrameSize];
        StreamProtocol.WritePongFrame(frame, new Pong(7, 1000, 2000));
        Assert.Equal(new byte[12], frame[..12]); // cabecera de control: longitud 0, secuencia 0, marca 0
        Assert.Equal(new byte[] { 7, 0, 0, 0, 0xE8, 0x03, 0, 0, 0xD0, 0x07, 0, 0 }, frame[12..]);
    }

    [Fact]
    public void Hello_RejectsOutOfRangeFormatLikeTheAndroidClient()
    {
        var hello = StreamProtocol.CreateHello(AudioStreamFormat.Default);
        var lowRate = (byte[])hello.Clone(); lowRate[8] = 100; lowRate[9] = 0; lowRate[10] = 0; lowRate[11] = 0;
        var sixChannels = (byte[])hello.Clone(); sixChannels[5] = 6;
        var bits24 = (byte[])hello.Clone(); bits24[6] = 24;
        Assert.False(StreamProtocol.TryParseHello(lowRate, out _));
        Assert.False(StreamProtocol.TryParseHello(sixChannels, out _));
        Assert.False(StreamProtocol.TryParseHello(bits24, out _));
    }
}
