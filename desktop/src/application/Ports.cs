using PhoneBridge.Domain;

namespace PhoneBridge.Application;

// Puertos de salida de la capa de aplicación. Los implementan los adaptadores de infraestructura
// (WASAPI, NAudio, TCP, red local). Solo usan tipos del dominio o de la BCL.

/// <summary>Fuente de audio capturado del sistema (WASAPI loopback en producción).</summary>
public interface ICaptureSource : IDisposable
{
    /// <summary>
    /// Se invoca en el hilo de captura. El buffer puede reutilizarse: el manejador debe
    /// consumirlo de forma síncrona.
    /// </summary>
    event Action<byte[], int, CaptureFormat>? DataAvailable;

    /// <summary>La captura terminó. Exception != null si fue un fallo (p. ej. cambio de dispositivo).</summary>
    event Action<Exception?>? Stopped;

    CaptureFormat? Format { get; }
    void Start();
    void Stop();
}

/// <summary>Convierte el formato nativo del dispositivo a PCM16 48 kHz estéreo. Con estado.</summary>
public interface IPcmConverter
{
    /// <summary>Pico (0..1) del último bloque convertido.</summary>
    float LastPeak { get; }

    /// <summary>El span devuelto es válido solo hasta la siguiente llamada.</summary>
    ReadOnlySpan<byte> Convert(ReadOnlySpan<byte> input);
}

public interface IPcmConverterFactory
{
    /// <exception cref="NotSupportedException">Si el formato no se puede convertir.</exception>
    IPcmConverter Create(CaptureFormat source);
}

/// <summary>Transporte de paquetes hacia el teléfono (servidor TCP en producción).</summary>
public interface IPacketTransport : IDisposable
{
    bool IsRunning { get; }
    int Port { get; }
    bool HasClient { get; }
    string? ClientEndpoint { get; }
    long PacketsSent { get; }
    long BytesSent { get; }
    long PacketsDropped { get; }

    /// <summary>Mensajes de estado legibles (pueden llegar desde cualquier hilo).</summary>
    event Action<string>? StatusChanged;

    /// <summary>Endpoint remoto al conectar un cliente, o null al desconectarse.</summary>
    event Action<string?>? ClientChanged;

    void Start(int port);
    Task StopAsync();

    /// <summary>Entrega un paquete al cliente actual. No debe bloquear nunca.</summary>
    void Publish(byte[] packet);
}

public sealed record LocalAddress(string Address, string InterfaceName, bool HasGateway, bool IsVirtual);

public interface ILocalAddressProvider
{
    /// <summary>Direcciones IPv4 utilizables desde el teléfono, las reales primero.</summary>
    IReadOnlyList<LocalAddress> GetAddresses();
}

/// <summary>
/// Paquete de audio del micrófono. <paramref name="payload"/> es un búfer reutilizado: el manejador debe
/// consumirlo de forma síncrona y no bloquear (corre en el hilo de lectura del socket).
/// </summary>
public delegate void MicrophonePacketHandler(in PacketHeader header, ReadOnlySpan<byte> payload);

/// <summary>
/// Entrada del micrófono del teléfono (TCP en producción): el audio va del teléfono al PC.
/// Una sola conexión de micrófono a la vez (una nueva reemplaza a la anterior).
/// </summary>
public interface IMicrophoneIngress
{
    /// <summary>
    /// Si es <c>false</c> (valor inicial) las conexiones de micrófono se rechazan: sin autenticación en el protocolo,
    /// solo el usuario decide, en el PC, si deja entrar audio. Ponerlo en <c>false</c> corta la conexión actual.
    /// </summary>
    bool AcceptMicrophone { get; set; }

    /// <summary>Se aceptó un micrófono: formato de audio y endpoint remoto. Antes del primer paquete.</summary>
    event Action<AudioStreamFormat, string>? MicrophoneConnected;

    /// <summary>La conexión de micrófono terminó (motivo legible o null si fue un cierre normal).</summary>
    event Action<string?>? MicrophoneDisconnected;

    event MicrophonePacketHandler? MicrophonePacketReceived;
}

/// <summary>Salida de audio PCM (el dispositivo elegido por el usuario en producción). <c>Write</c> no debe bloquear.</summary>
public interface IPcmOutput : IDisposable
{
    void Write(ReadOnlySpan<byte> pcm);
}

/// <summary>Crea la salida para el formato del micrófono que acaba de conectarse.</summary>
public delegate IPcmOutput PcmOutputFactory(AudioStreamFormat format);
