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
    public static bool TryParsePacketHeader(ReadOnlySpan<byte> data, out PacketHeader header)
    {
        header = default;
        if (data.Length < PacketHeaderSize) return false;
        uint len = BinaryPrimitives.ReadUInt32LittleEndian(data);
        if (len == 0 || len > MaxPayloadBytes) return false;
        header = new PacketHeader((int)len,
            BinaryPrimitives.ReadUInt32LittleEndian(data[4..]),
            BinaryPrimitives.ReadUInt32LittleEndian(data[8..]));
        return true;
    }

    /// <summary>La cabecera anuncia una trama de control (longitud 0; solo existe desde v2).</summary>
    public static bool IsControlFrame(ReadOnlySpan<byte> header) =>
        header.Length >= PacketHeaderSize && BinaryPrimitives.ReadUInt32LittleEndian(header) == 0;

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
