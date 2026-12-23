using PhoneBridge.Domain;

namespace PhoneBridge.Application;

/// <summary>
/// Caso de uso principal de Windows: iniciar y detener la transmisión del audio del sistema.
/// Une el pipeline de audio con el transporte. La interfaz de usuario solo habla con esta clase.
/// </summary>
public sealed class TransmissionService : IDisposable
{
    private readonly TransmissionPipeline _pipeline;
    private readonly IPacketTransport _transport;

    public TransmissionService(TransmissionPipeline pipeline, IPacketTransport transport)
    {
        _pipeline = pipeline;
        _transport = transport;
        _pipeline.PacketReady += _transport.Publish;
        _pipeline.Status += message => Status?.Invoke(message);
        _transport.StatusChanged += message => Status?.Invoke(message);
        _transport.ClientChanged += endpoint => ClientChanged?.Invoke(endpoint);
    }

    /// <summary>Mensajes de estado legibles; pueden llegar desde cualquier hilo.</summary>
    public event Action<string>? Status;

    /// <summary>Endpoint del teléfono conectado, o null si se desconectó.</summary>
    public event Action<string?>? ClientChanged;

    public bool IsRunning => _pipeline.IsRunning;
    public int Port => _transport.Port;

    public TransmissionStats Stats => new(
        _transport.IsRunning, _transport.HasClient, _transport.ClientEndpoint,
        _transport.PacketsSent, _transport.BytesSent, _transport.PacketsDropped,
        _pipeline.PeakLevel);

    /// <summary>Abre el puerto y empieza a capturar. Si algo falla no queda nada a medias.</summary>
    public void Start(int port = StreamProtocol.DefaultPort)
    {
        if (IsRunning) return;
        _transport.Start(port);
        try
        {
            _pipeline.Start();
        }
        catch
        {
            _transport.Dispose();
            throw;
        }
    }

    public async Task StopAsync()
    {
        _pipeline.Stop();
        await _transport.StopAsync().ConfigureAwait(false);
    }

    public void Dispose()
    {
        _pipeline.Dispose();
        _transport.Dispose();
    }
}
