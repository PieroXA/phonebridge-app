
namespace PhoneBridge.Domain;

/// <summary>
/// Reagrupa PCM en paquetes de duración fija (cabecera + payload) listos para enviar.
/// Cada paquete es un array nuevo porque la cola de red conserva la referencia.
/// No es thread-safe: el llamador serializa el acceso.
/// </summary>
public sealed class AudioPacketizer
{
    public const int DefaultFramesPerPacket = 480; // 10 ms a 48 kHz

    private readonly AudioStreamFormat _format;
    private readonly int _payloadBytes;
    private readonly int _framesPerPacket;
    private readonly Action<byte[]> _emit;
    private byte[] _packet;
    private int _filled;
    private uint _sequence;
    private long _framesEmitted;

    public AudioPacketizer(AudioStreamFormat format, Action<byte[]> emit,
                           int framesPerPacket = DefaultFramesPerPacket)
    {
        _format = format;
        _emit = emit;
        _framesPerPacket = framesPerPacket;
        _payloadBytes = framesPerPacket * format.BytesPerFrame;
        _packet = NewPacket();
    }

    public uint NextSequence => _sequence;

    public void Append(ReadOnlySpan<byte> pcm)
    {
        if (pcm.Length % _format.BytesPerFrame != 0)
            throw new ArgumentException("El PCM debe contener frames completos.", nameof(pcm));

        while (!pcm.IsEmpty)
        {
            int n = Math.Min(pcm.Length, _payloadBytes - _filled);
            pcm[..n].CopyTo(_packet.AsSpan(StreamProtocol.PacketHeaderSize + _filled));
            _filled += n;
            pcm = pcm[n..];
            if (_filled == _payloadBytes) Emit();
        }
    }

    public void AppendSilence(int frames)
    {
        long bytes = (long)frames * _format.BytesPerFrame;
        while (bytes > 0)
        {
            int n = (int)Math.Min(bytes, _payloadBytes - _filled);
            // El array es nuevo (ceros), por lo que no hace falta escribir nada.
            _filled += n;
            bytes -= n;
            if (_filled == _payloadBytes) Emit();
        }
    }

    private void Emit()
    {
        uint ts = (uint)(_framesEmitted * 1000 / _format.SampleRate);
        StreamProtocol.WritePacketHeader(_packet, _payloadBytes, _sequence++, ts);
        _framesEmitted += _framesPerPacket;
        var ready = _packet;
        _packet = NewPacket();
        _filled = 0;
        _emit(ready);
    }

    private byte[] NewPacket() => new byte[StreamProtocol.PacketHeaderSize + _payloadBytes];
}
