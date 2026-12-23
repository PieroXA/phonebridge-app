using System.Buffers.Binary;

namespace PhoneBridge.Domain;

/// <summary>Formato PCM del flujo (siempre little-endian, entrelazado).</summary>
public readonly record struct AudioStreamFormat(int SampleRate, int Channels, int BitsPerSample)
{
    public static AudioStreamFormat Default => new(48000, 2, 16);
    /// <summary>Formato del micrófono del teléfono (decisión de INI-06): voz, mono, la mitad de ancho de banda.</summary>
    public static AudioStreamFormat Microphone => new(48000, 1, 16);
    public int BytesPerFrame => Channels * BitsPerSample / 8;
}

/// <summary>Función de la conexión (protocolo v3): qué herramienta usa este socket.</summary>
public enum StreamFunction : byte
{
    /// <summary>Audio del PC al teléfono (la única función hasta la v2).</summary>
    Speaker = 0,
    /// <summary>Audio del teléfono al PC.</summary>
    Microphone = 1,
}

/// <summary>Saludo ya interpretado: formato, versión que habla quien lo envía y función de la conexión.</summary>
public readonly record struct StreamHello(AudioStreamFormat Format, byte Version, StreamFunction Function);

/// <summary>Códec del vídeo de la cámara (protocolo v4). El byte es el del saludo.</summary>
public enum VideoCodec : byte
{
    /// <summary>H.264 en formato Annex B (códigos de inicio 00 00 01), un fotograma por paquete.</summary>
    H264 = 1,
}

/// <summary>Formato del vídeo que declara el teléfono en el saludo de cámara. Ancho y alto pares (requisito de H.264).</summary>
public readonly record struct VideoStreamFormat(VideoCodec Codec, int Width, int Height, int Fps, int BitrateKbps);

public readonly record struct PacketHeader(int PayloadLength, uint Sequence, uint TimestampMs);

/// <summary>Sondeo de latencia del cliente: el servidor devuelve <see cref="Pong"/> con los mismos valores.</summary>
public readonly record struct Ping(uint Id, uint ClientTimeMs);

/// <summary>Respuesta al <see cref="Ping"/>; <c>ServerTimeMs</c> es el reloj del servidor al responder.</summary>
public readonly record struct Pong(uint Id, uint ClientTimeMs, uint ServerTimeMs);

/// <summary>
/// Protocolo de transporte v3 (todo little-endian). Ver docs/protocol.md.
///
/// Un saludo mide 12 bytes y lo usan ambos sentidos:
///   [0..3]  magic "PCSP"
///   [4]     versión (1, 2 o 3)
///   [5]     canales
///   [6]     bits por muestra
///   [7]     función (v3: 0 = bocina, 1 = micrófono; en v1/v2 era «reservado», siempre 0)
///   [8..11] frecuencia de muestreo (u32)
///
/// La bocina no cambia: el servidor envía su saludo v2 al conectar (<see cref="CreateHello(AudioStreamFormat)"/>).
/// Para otra función, el cliente habla primero con un saludo v3 (<see cref="CreateHello(AudioStreamFormat, StreamFunction)"/>)
/// y el servidor responde con otro v3 que acepta. Un servidor que en <see cref="LegacyClientGraceMs"/> no
/// recibe nada trata la conexión como bocina (clientes v1/v2).
///
/// Después envía tramas ininterrumpidas con cabecera de 12 bytes:
///   [0..3]  longitud del payload en bytes (u32); 0 = trama de control (v2)
///   [4..7]  número de secuencia (u32, +1 por paquete de audio generado; los saltos = descartados)
///   [8..11] marca de tiempo del stream en ms (u32, desde que arrancó el pipeline)
/// Si la longitud es &gt; 0 sigue el payload PCM (múltiplo del tamaño de frame).
/// Si es 0 sigue el cuerpo de un <see cref="Pong"/> (12 bytes) y secuencia/marca van a 0.
///
/// El cliente puede enviar <see cref="Ping"/> (9 bytes: 'P', id u32, t_cliente u32) en cualquier momento;
/// el servidor responde en el mismo flujo, ordenado con el audio.
/// </summary>
public static class StreamProtocol
{
    public const int DefaultPort = 48123;
    /// <summary>Versión del saludo de la bocina (sin cambios desde la v2).</summary>
    public const byte Version = 2;
    /// <summary>Versión de los saludos que declaran función (cliente → servidor y aceptación del servidor).</summary>
    public const byte FunctionVersion = 3;
    public const byte MinSupportedVersion = 1;
    public const byte MaxSupportedVersion = FunctionVersion;
    /// <summary>Espera del servidor al saludo del cliente antes de tratarlo como un cliente v1/v2 (bocina).</summary>
    public const int LegacyClientGraceMs = 300;
    public const int HelloSize = 12;
    public const int PacketHeaderSize = 12;
    public const int MaxPayloadBytes = 64 * 1024;

    // --- Cámara (v4, INI-07): teléfono → PC. Ver docs/protocol.md ---

    /// <summary>Versión del saludo de cámara. No es un saludo de audio: <see cref="TryReadHello"/> la rechaza.</summary>
    public const byte CameraVersion = 4;
    /// <summary>Valor del byte 7 del saludo de cámara.</summary>
    public const byte CameraFunctionCode = 2;
    /// <summary>Saludo de cámara: los 12 bytes de siempre (audio a 0) + 12 bytes de vídeo.</summary>
    public const int CameraHelloSize = HelloSize + 12;
    /// <summary>Un fotograma clave de 1080p supera con facilidad los 64 KiB del audio.</summary>
    public const int MaxVideoPayloadBytes = 4 * 1024 * 1024;
    /// <summary>PC → teléfono: «envía un fotograma clave (IDR) ya». Un solo byte, sin cuerpo.</summary>
    public const byte KeyframeRequestMarker = (byte)'K';
    public const int KeyframeRequestSize = 1;

    private const int MinVideoSide = 16, MaxVideoWidth = 7680, MaxVideoHeight = 4320;
    private const int MinFps = 1, MaxFps = 120;
    private const int MinBitrateKbps = 100, MaxBitrateKbps = 200_000;

    public const byte PingMarker = (byte)'P';
    public const int PingSize = 9;
    public const int PongBodySize = 12;
    /// <summary>Cabecera de control (12) + cuerpo (12).</summary>
    public const int PongFrameSize = PacketHeaderSize + PongBodySize;

    /// <summary>Saludo de la bocina (v2, byte 7 = 0): lo que el servidor envía al conectar.</summary>
    public static byte[] CreateHello(AudioStreamFormat format) => BuildHello(format, Version, StreamFunction.Speaker);

    /// <summary>Saludo v3 que declara la función (cliente → servidor, y aceptación servidor → cliente).</summary>
    public static byte[] CreateHello(AudioStreamFormat format, StreamFunction function) =>
        BuildHello(format, FunctionVersion, function);

    private static byte[] BuildHello(AudioStreamFormat format, byte version, StreamFunction function)
    {
        var b = new byte[HelloSize];
        "PCSP"u8.CopyTo(b);
        b[4] = version;
        b[5] = (byte)format.Channels;
        b[6] = (byte)format.BitsPerSample;
        b[7] = (byte)function;
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(8), (uint)format.SampleRate);
        return b;
    }

    public static bool TryParseHello(ReadOnlySpan<byte> data, out AudioStreamFormat format) =>
        TryParseHello(data, out format, out _);

    public static bool TryParseHello(ReadOnlySpan<byte> data, out AudioStreamFormat format, out byte version)
    {
        var ok = TryReadHello(data, out var hello);
        format = hello.Format;
        version = hello.Version;
        return ok;
    }

    /// <summary>
    /// Interpreta un saludo de cualquier versión (1–3). En v1/v2 el byte 7 es «reservado» y se ignora (= bocina);
    /// en v3 debe ser una función conocida.
    /// </summary>
    public static bool TryReadHello(ReadOnlySpan<byte> data, out StreamHello hello)
    {
        hello = default;
        if (data.Length < HelloSize || !data[..4].SequenceEqual("PCSP"u8)) return false;
        byte version = data[4];
        if (version is < MinSupportedVersion or > MaxSupportedVersion) return false;
        var function = StreamFunction.Speaker;
        if (version >= FunctionVersion)
        {
            if (!Enum.IsDefined((StreamFunction)data[7])) return false;
            function = (StreamFunction)data[7];
        }
        var format = new AudioStreamFormat(
            (int)BinaryPrimitives.ReadUInt32LittleEndian(data[8..]), data[5], data[6]);
        if (format.SampleRate is < 8_000 or > 192_000 || format.Channels is < 1 or > 2 || format.BitsPerSample != 16)
            return false;
        hello = new StreamHello(format, version, function);
        return true;
    }

    public static void WritePacketHeader(Span<byte> dst, int payloadLength, uint sequence, uint timestampMs)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(dst, (uint)payloadLength);
        BinaryPrimitives.WriteUInt32LittleEndian(dst[4..], sequence);
        BinaryPrimitives.WriteUInt32LittleEndian(dst[8..], timestampMs);
    }

    /// <summary>Cabecera de una trama de AUDIO (longitud ≥ 1). Las tramas de control se detectan con <see cref="IsControlFrame"/>.</summary>
    public static bool TryParsePacketHeader(ReadOnlySpan<byte> data, out PacketHeader header) =>
        TryParseHeader(data, MaxPayloadBytes, out header);

    private static bool TryParseHeader(ReadOnlySpan<byte> data, int maxPayload, out PacketHeader header)
    {
        header = default;
        if (data.Length < PacketHeaderSize) return false;
        uint len = BinaryPrimitives.ReadUInt32LittleEndian(data);
        if (len == 0 || len > maxPayload) return false;
        header = new PacketHeader((int)len,
            BinaryPrimitives.ReadUInt32LittleEndian(data[4..]),
            BinaryPrimitives.ReadUInt32LittleEndian(data[8..]));
        return true;
    }

    /// <summary>La cabecera anuncia una trama de control (longitud 0; solo existe desde v2).</summary>
    public static bool IsControlFrame(ReadOnlySpan<byte> header) =>
        header.Length >= PacketHeaderSize && BinaryPrimitives.ReadUInt32LittleEndian(header) == 0;

    /// <summary>
    /// Saludo de cámara (24 bytes, cliente → servidor y aceptación servidor → cliente):
    ///   [0..11]  "PCSP", versión 4, canales 0, bits 0, función 2, frecuencia 0 (el audio no aplica)
    ///   [12]     códec (1 = H.264)        [13]    reservado, 0
    ///   [14..15] ancho (u16)              [16..17] alto (u16)
    ///   [18..19] fotogramas por segundo   [20..23] bitrate en kbps (u32)
    /// </summary>
    public static byte[] CreateCameraHello(VideoStreamFormat format)
    {
        var b = new byte[CameraHelloSize];
        "PCSP"u8.CopyTo(b);
        b[4] = CameraVersion;
        b[7] = CameraFunctionCode;
        b[12] = (byte)format.Codec;
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(14), (ushort)format.Width);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(16), (ushort)format.Height);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(18), (ushort)format.Fps);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(20), (uint)format.BitrateKbps);
        return b;
    }

    /// <summary>
    /// ¿Los primeros 12 bytes de un saludo son la cabecera de un saludo de cámara? El servidor lee 12 bytes primero y,
    /// si es de cámara, lee los 12 de vídeo que faltan.
    /// </summary>
    public static bool IsCameraHelloPrefix(ReadOnlySpan<byte> first12) =>
        first12.Length >= HelloSize && first12[..4].SequenceEqual("PCSP"u8)
        && first12[4] == CameraVersion && first12[7] == CameraFunctionCode;

    /// <summary>Interpreta el saludo de cámara completo. Estricto: audio a 0, reservado a 0, rangos sensatos, medidas pares.</summary>
    public static bool TryReadCameraHello(ReadOnlySpan<byte> data, out VideoStreamFormat format)
    {
        format = default;
        if (data.Length < CameraHelloSize || !IsCameraHelloPrefix(data)) return false;
        if (data[5] != 0 || data[6] != 0 || BinaryPrimitives.ReadUInt32LittleEndian(data[8..]) != 0) return false;
        if (!Enum.IsDefined((VideoCodec)data[12]) || data[13] != 0) return false;
        int width = BinaryPrimitives.ReadUInt16LittleEndian(data[14..]);
        int height = BinaryPrimitives.ReadUInt16LittleEndian(data[16..]);
        int fps = BinaryPrimitives.ReadUInt16LittleEndian(data[18..]);
        uint bitrate = BinaryPrimitives.ReadUInt32LittleEndian(data[20..]);
        if (width is < MinVideoSide or > MaxVideoWidth || height is < MinVideoSide or > MaxVideoHeight) return false;
        if ((width & 1) != 0 || (height & 1) != 0) return false;
        if (fps is < MinFps or > MaxFps || bitrate is < MinBitrateKbps or > MaxBitrateKbps) return false;
        format = new VideoStreamFormat((VideoCodec)data[12], width, height, fps, (int)bitrate);
        return true;
    }

    /// <summary>Cabecera de un paquete de VÍDEO (longitud 1..<see cref="MaxVideoPayloadBytes"/>); mismo formato de 12 bytes.</summary>
    public static bool TryParseVideoPacketHeader(ReadOnlySpan<byte> data, out PacketHeader header) =>
        TryParseHeader(data, MaxVideoPayloadBytes, out header);

    public static byte[] CreateKeyframeRequest() => new[] { KeyframeRequestMarker };

    public static bool TryParseKeyframeRequest(ReadOnlySpan<byte> data) =>
        data.Length >= KeyframeRequestSize && data[0] == KeyframeRequestMarker;

    /// <summary>
    /// ¿Este fotograma H.264 (Annex B) es un fotograma clave (IDR)? Decide la primera NAL de imagen: tipo 5 = sí,
    /// tipo 1 = no. SPS, PPS, SEI y delimitadores (7, 8, 6, 9) se saltan. Sin NAL de imagen = no.
    /// </summary>
    public static bool IsH264Keyframe(ReadOnlySpan<byte> annexB)
    {
        for (int i = 0; i + 3 < annexB.Length; i++)
        {
            if (annexB[i] != 0 || annexB[i + 1] != 0 || annexB[i + 2] != 1) continue;
            int nalType = annexB[i + 3] & 0x1F;
            if (nalType == 5) return true;
            if (nalType == 1) return false;
            i += 2; // pasa el código de inicio (un 00 00 01 de 3 bytes o el final de uno de 4)
        }
        return false;
    }

    public static void WritePing(Span<byte> dst, Ping ping)
    {
        dst[0] = PingMarker;
        BinaryPrimitives.WriteUInt32LittleEndian(dst[1..], ping.Id);
        BinaryPrimitives.WriteUInt32LittleEndian(dst[5..], ping.ClientTimeMs);
    }

    public static bool TryParsePing(ReadOnlySpan<byte> data, out Ping ping)
    {
        ping = default;
        if (data.Length < PingSize || data[0] != PingMarker) return false;
        ping = new Ping(BinaryPrimitives.ReadUInt32LittleEndian(data[1..]),
                        BinaryPrimitives.ReadUInt32LittleEndian(data[5..]));
        return true;
    }

    /// <summary>Escribe la trama completa (<see cref="PongFrameSize"/> bytes): cabecera de control + cuerpo.</summary>
    public static void WritePongFrame(Span<byte> dst, Pong pong)
    {
        WritePacketHeader(dst, 0, 0, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(dst[12..], pong.Id);
        BinaryPrimitives.WriteUInt32LittleEndian(dst[16..], pong.ClientTimeMs);
        BinaryPrimitives.WriteUInt32LittleEndian(dst[20..], pong.ServerTimeMs);
    }

    /// <summary>Lee el cuerpo de 12 bytes que sigue a una cabecera de control.</summary>
    public static bool TryParsePongBody(ReadOnlySpan<byte> body, out Pong pong)
    {
        pong = default;
        if (body.Length < PongBodySize) return false;
        pong = new Pong(BinaryPrimitives.ReadUInt32LittleEndian(body),
                        BinaryPrimitives.ReadUInt32LittleEndian(body[4..]),
                        BinaryPrimitives.ReadUInt32LittleEndian(body[8..]));
        return true;
    }
}
