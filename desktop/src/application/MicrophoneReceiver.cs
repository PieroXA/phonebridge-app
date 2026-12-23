using System.Buffers.Binary;
using PhoneBridge.Domain;

namespace PhoneBridge.Application;

/// <summary>
/// Caso de uso del micrófono del teléfono: recibe el audio por <see cref="IMicrophoneIngress"/>, comprueba que
/// llega en orden y sin pérdidas, mide el nivel y lo envía a una <see cref="IPcmOutput"/>. No guarda nada en disco.
/// </summary>
public sealed class MicrophoneReceiver : IDisposable
{
    private readonly IMicrophoneIngress _ingress;
    private readonly PcmOutputFactory _outputFactory;
    private readonly object _gate = new();

    private IPcmOutput? _output;
    private AudioStreamFormat _format;
    private bool _connected;
    private string? _endpoint;
    private bool _haveSequence;
    private uint _expectedSequence;
    private long _received, _lost, _rejected, _bytes;
    private float _peak;
    private bool _disposed;

    public MicrophoneReceiver(IMicrophoneIngress ingress, PcmOutputFactory outputFactory)
    {
        _ingress = ingress;
        _outputFactory = outputFactory;
        ingress.MicrophoneConnected += OnConnected;
        ingress.MicrophoneDisconnected += OnDisconnected;
        ingress.MicrophonePacketReceived += OnPacket;
    }

    /// <summary>Si el PC deja entrar el micrófono. Al apagarlo se corta la conexión actual.</summary>
    public bool Enabled
    {
        get => _ingress.AcceptMicrophone;
        set => _ingress.AcceptMicrophone = value;
    }

    public MicrophoneStats Stats
    {
        get
        {
            lock (_gate)
                return new MicrophoneStats(Enabled, _connected, _endpoint, _received, _lost, _rejected, _bytes, _peak);
        }
    }

    private void OnConnected(AudioStreamFormat format, string endpoint)
    {
        lock (_gate)
        {
            if (_disposed) return;
            _output?.Dispose();
            _output = null;
            _connected = false;
            _output = _outputFactory(format); // si falla, la excepción termina la sesión (el servidor la atrapa)
            _format = format;
            _connected = true;
            _endpoint = endpoint;
            _haveSequence = false;
            _received = _lost = _rejected = _bytes = 0;
            _peak = 0;
        }
    }

    private void OnDisconnected(string? reason)
    {
        lock (_gate)
        {
            _connected = false;
            _endpoint = null;
            _peak = 0;
            _output?.Dispose();
            _output = null;
        }
    }

    private void OnPacket(in PacketHeader header, ReadOnlySpan<byte> payload)
    {
        lock (_gate)
        {
            if (_output is null) return;

            // Un paquete incompleto (no múltiplo de un frame) desalinearía todo lo que sigue: se descarta.
            if (payload.Length == 0 || payload.Length % _format.BytesPerFrame != 0)
            {
                _rejected++;
                return;
            }

            if (_haveSequence)
            {
                uint gap = unchecked(header.Sequence - _expectedSequence);
                if (gap >= 0x8000_0000u)
                {
                    _rejected++; // repetido o atrasado: tocarlo ahora sonaría fuera de orden
                    return;
                }
                _lost += gap;
            }
            _haveSequence = true;
            _expectedSequence = unchecked(header.Sequence + 1);

            _received++;
            _bytes += payload.Length;
            _peak = Peak(payload);
            _output.Write(payload);
        }
    }

    /// <summary>Pico (0..1) de un bloque PCM16 little-endian.</summary>
    private static float Peak(ReadOnlySpan<byte> pcm16)
    {
        int max = 0;
        for (int i = 0; i + 1 < pcm16.Length; i += 2)
        {
            int v = Math.Abs((int)BinaryPrimitives.ReadInt16LittleEndian(pcm16[i..]));
            if (v > max) max = v;
        }
        return max / 32768f;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
        }
        _ingress.AcceptMicrophone = false; // corta la conexión; su cierre llega a OnDisconnected, que libera la salida
        _ingress.MicrophoneConnected -= OnConnected;
        _ingress.MicrophoneDisconnected -= OnDisconnected;
        _ingress.MicrophonePacketReceived -= OnPacket;
        lock (_gate)
        {
            _output?.Dispose();
            _output = null;
            _connected = false;
        }
    }
}
