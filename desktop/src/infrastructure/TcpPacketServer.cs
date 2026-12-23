using System.Diagnostics;
using System.IO;
using PhoneBridge.Application;
using PhoneBridge.Domain;
using System.Net;
using System.Net.Sockets;
using System.Threading.Channels;

namespace PhoneBridge.Infrastructure;

/// <summary>
/// Servidor TCP con un solo puerto y una conexión por función (protocolo v3): la bocina (PC → teléfono) y el
/// micrófono (teléfono → PC) conviven; un teléfono nuevo de la misma función reemplaza al anterior.
///
/// Al aceptar, espera <see cref="StreamProtocol.LegacyClientGraceMs"/> el saludo del cliente: si no llega nada es un
/// cliente v1/v2 y se trata como bocina; si llega, declara su función. La espera sondea el socket sin cancelar
/// lecturas, así que no se pierde ningún byte.
///
/// Decisiones de diseño para evitar latencia acumulada y bloqueos (bocina):
///  - Cada cliente tiene su propia cola acotada (<see cref="QueueCapacity"/> paquetes). Si el
///    cliente no consume, se descarta lo MÁS ANTIGUO: el audio viejo no sirve en tiempo real.
///  - El búfer de envío del socket es pequeño: el kernel tampoco debe acumular segundos de audio.
///  - Cada escritura tiene timeout: una red Wi-Fi caída no cuelga la sesión durante minutos.
///  - Todas las esperas usan ConfigureAwait(false): Dispose() síncrono es seguro desde la UI.
/// </summary>
public sealed class TcpPacketServer : IPacketTransport, IMicrophoneIngress
{

    public const int QueueCapacity = 8;                       // 8 × 10 ms = 80 ms
    public const int SocketSendBufferBytes = 16 * 1024;       // ≈ 85 ms de PCM 48 kHz estéreo
    public static readonly TimeSpan WriteTimeout = TimeSpan.FromSeconds(3);
    /// <summary>Tiempo para completar el saludo una vez que el cliente empezó a enviarlo.</summary>
    public static readonly TimeSpan HandshakeTimeout = TimeSpan.FromSeconds(3);
    /// <summary>Sin bytes del micrófono durante este tiempo el enlace se da por muerto (el teléfono envía sin parar).</summary>
    public static readonly TimeSpan MicrophoneReadTimeout = TimeSpan.FromSeconds(3);

    private readonly AudioStreamFormat _format;
    private readonly int _legacyGraceMs;
    private readonly byte[] _hello;
    private readonly object _gate = new();
    private readonly long _clockStart = System.Diagnostics.Stopwatch.GetTimestamp();

    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private Task? _acceptTask;
    private ClientSession? _session;
    private MicrophoneSession? _micSession;
    private bool _acceptMicrophone;

    private long _packetsSent;
    private long _bytesSent;
    private long _packetsDropped;

    /// <param name="legacyGraceMs">Espera al saludo del cliente antes de tratarlo como bocina v1/v2 (en pruebas se alarga para no depender del reloj).</param>
    public TcpPacketServer(AudioStreamFormat? format = null, int legacyGraceMs = StreamProtocol.LegacyClientGraceMs)
    {
        _format = format ?? AudioStreamFormat.Default;
        _legacyGraceMs = legacyGraceMs;
        _hello = StreamProtocol.CreateHello(_format);
    }

    public bool IsRunning => _listener is not null;
    public int Port => (_listener?.LocalEndpoint as IPEndPoint)?.Port ?? 0;
    public bool HasClient => Volatile.Read(ref _session) is not null;
    public string? ClientEndpoint => Volatile.Read(ref _session)?.RemoteEndpoint;
    public long PacketsSent => Interlocked.Read(ref _packetsSent);
    public long BytesSent => Interlocked.Read(ref _bytesSent);
    public long PacketsDropped => Interlocked.Read(ref _packetsDropped);

    /// <summary>Mensajes de estado para la UI (se invocan desde hilos del ThreadPool).</summary>
    public event Action<string>? StatusChanged;

    /// <summary>Endpoint remoto al conectar un cliente, o null al desconectarse.</summary>
    public event Action<string?>? ClientChanged;

    public bool AcceptMicrophone
    {
        get { lock (_gate) return _acceptMicrophone; }
        set
        {
            MicrophoneSession? toClose = null;
            lock (_gate)
            {
                _acceptMicrophone = value;
                if (!value) toClose = _micSession;
            }
            toClose?.Close(); // su cierre llega a MicrophoneDisconnected por el camino normal
        }
    }

    public event Action<AudioStreamFormat, string>? MicrophoneConnected;
    public event Action<string?>? MicrophoneDisconnected;
    public event MicrophonePacketHandler? MicrophonePacketReceived;

    public void Start(int port = StreamProtocol.DefaultPort)
    {
        if (IsRunning) return;

        var listener = CreateListener(port);
        _cts = new CancellationTokenSource();
        _listener = listener;
        _acceptTask = AcceptLoopAsync(listener, _cts.Token);
        StatusChanged?.Invoke($"Escuchando en el puerto {Port}");
    }

    private static TcpListener CreateListener(int port)
    {
        // Doble pila: acepta 127.0.0.1 (adb reverse) y ::1, además de la LAN.
        if (Socket.OSSupportsIPv6)
        {
            try
            {
                var l6 = new TcpListener(IPAddress.IPv6Any, port);
                l6.Server.DualMode = true;
                l6.Start();
                return l6;
            }
            catch (SocketException ex) when (ex.SocketErrorCode is
                SocketError.AddressFamilyNotSupported or SocketError.OperationNotSupported) { }
        }
        var l4 = new TcpListener(IPAddress.Any, port);
        l4.Start();
        return l4;
    }

    /// <summary>Entrega un paquete al cliente actual. No bloquea nunca.</summary>
    public void Publish(byte[] packet) => Volatile.Read(ref _session)?.Enqueue(packet);

    private async Task AcceptLoopAsync(TcpListener listener, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                TcpClient client = await listener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
                try
                {
                    ConfigureSocket(client);
                }
                catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
                {
                    client.Dispose();
                    continue;
                }

                // El saludo puede tardar hasta la espera de clientes viejos: no se bloquea el accept.
                _ = Task.Run(() => HandleNewClientAsync(client, ct), CancellationToken.None);
            }
        }
        catch (OperationCanceledException) { }
        catch (ObjectDisposedException) { }
        catch (Exception ex)
        {
            StatusChanged?.Invoke($"Error del servidor: {ex.Message}");
        }
    }

    /// <summary>Decide la función de una conexión nueva y la entrega a su sesión. Nunca lanza.</summary>
    private async Task HandleNewClientAsync(TcpClient client, CancellationToken ct)
    {
        try
        {
            var declared = await ReadClientHelloAsync(client, ct).ConfigureAwait(false);
            if (declared is { Function: StreamFunction.Microphone } mic)
                await StartMicrophoneAsync(client, mic, ct).ConfigureAwait(false);
            else
                StartSpeaker(client, ct);
        }
        catch (Exception ex)
        {
            client.Dispose();
            if (!ct.IsCancellationRequested)
                StatusChanged?.Invoke($"Conexión rechazada: {(ex is InvalidDataException or EndOfStreamException or OperationCanceledException ? "saludo inválido" : ex.Message)}");
        }
    }

    /// <summary>
    /// Espera el saludo del cliente. <c>null</c> = no llegó nada en la espera (cliente v1/v2: bocina).
    /// La espera sondea el socket en vez de cancelar una lectura, para no perder ni un byte del cliente heredado.
    /// </summary>
    private async Task<StreamHello?> ReadClientHelloAsync(TcpClient client, CancellationToken ct)
    {
        var socket = client.Client;
        var waited = Stopwatch.StartNew();
        while (!socket.Poll(0, SelectMode.SelectRead)) // legible = hay datos o el cliente cerró
        {
            if (waited.ElapsedMilliseconds >= _legacyGraceMs) return null;
            await Task.Delay(5, ct).ConfigureAwait(false);
        }

        var buffer = new byte[StreamProtocol.HelloSize];
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(HandshakeTimeout);
        var stream = client.GetStream();
        int got = 0;
        while (got < buffer.Length)
        {
            int n = await stream.ReadAsync(buffer.AsMemory(got), timeout.Token).ConfigureAwait(false);
            if (n == 0) throw new EndOfStreamException();
            got += n;
        }
        if (!StreamProtocol.TryReadHello(buffer, out var hello) || hello.Version != StreamProtocol.FunctionVersion)
            throw new InvalidDataException("saludo inválido");
        return hello;
    }

    private void StartSpeaker(TcpClient client, CancellationToken ct)
    {
        var session = new ClientSession(this, client, ct);
        ClientSession? previous;
        lock (_gate)
        {
            if (ct.IsCancellationRequested) { client.Dispose(); return; } // el servidor se detuvo durante el saludo
            previous = _session;
            _session = session;
        }
        previous?.Close();
        StatusChanged?.Invoke($"Teléfono conectado: {session.RemoteEndpoint}");
        ClientChanged?.Invoke(session.RemoteEndpoint);
        session.Start();
    }

    private async Task StartMicrophoneAsync(TcpClient client, StreamHello hello, CancellationToken ct)
    {
        var endpoint = client.Client.RemoteEndPoint?.ToString() ?? "desconocido";
        if (hello.Format != AudioStreamFormat.Microphone)
        {
            client.Dispose();
            StatusChanged?.Invoke($"Micrófono rechazado ({endpoint}): formato no soportado");
            return;
        }

        var session = new MicrophoneSession(this, client, endpoint, ct);
        MicrophoneSession? previous;
        lock (_gate)
        {
            if (ct.IsCancellationRequested || !_acceptMicrophone)
            {
                client.Dispose();
                if (!ct.IsCancellationRequested)
                    StatusChanged?.Invoke($"Micrófono rechazado ({endpoint}): no está activado en el PC");
                return;
            }
            previous = _micSession;
            _micSession = session;
        }
        if (previous is not null)
        {
            previous.Close();
            // El anterior debe haber terminado antes de anunciar el nuevo: así no se mezclan sus paquetes.
            try { await previous.Completion.WaitAsync(TimeSpan.FromSeconds(1), ct).ConfigureAwait(false); }
            catch (Exception ex) when (ex is TimeoutException or OperationCanceledException) { }
        }
        session.Start();
    }

    private void OnMicrophoneEnded(MicrophoneSession session, string? reason)
    {
        bool wasCurrent;
        lock (_gate)
        {
            wasCurrent = ReferenceEquals(_micSession, session);
            if (wasCurrent) _micSession = null;
        }
        if (!wasCurrent) return; // lo reemplazó otro micrófono: el actual sigue conectado
        StatusChanged?.Invoke(reason is null ? "Micrófono desconectado" : $"Micrófono desconectado ({reason})");
        MicrophoneDisconnected?.Invoke(reason);
    }

    private static void ConfigureSocket(TcpClient client)
    {
        client.NoDelay = true;                       // sin algoritmo de Nagle: paquetes de 10 ms
        client.SendBufferSize = SocketSendBufferBytes;
        client.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
    }

    private void OnSessionEnded(ClientSession session, string? reason)
    {
        bool wasCurrent;
        lock (_gate)
        {
            wasCurrent = ReferenceEquals(_session, session);
            if (wasCurrent) _session = null;
        }
        // Si fue reemplazada por otro teléfono, el cliente "actual" sigue conectado.
        if (!wasCurrent) return;
        StatusChanged?.Invoke(reason is null ? "Teléfono desconectado" : $"Teléfono desconectado ({reason})");
        ClientChanged?.Invoke(null);
    }

    private uint ServerTimeMs() =>
        unchecked((uint)(long)System.Diagnostics.Stopwatch.GetElapsedTime(_clockStart).TotalMilliseconds); // u32 con giro

    public async Task StopAsync()
    {
        var cts = _cts;
        if (cts is null) return;

        cts.Cancel();
        var listener = _listener;
        try { listener?.Stop(); } catch { }

        ClientSession? session;
        MicrophoneSession? mic;
        lock (_gate)
        {
            session = _session;
            _session = null;
            mic = _micSession;
        }
        session?.Close();
        mic?.Close();

        try { if (_acceptTask is not null) await _acceptTask.ConfigureAwait(false); } catch { }
        try { if (session is not null) await session.Completion.ConfigureAwait(false); } catch { }
        try { if (mic is not null) await mic.Completion.ConfigureAwait(false); } catch { }

        _listener = null;
        _acceptTask = null;
        _cts = null;
        cts.Dispose();
        StatusChanged?.Invoke("Servidor detenido");
        if (session is not null) ClientChanged?.Invoke(null);
    }

    public void Dispose() => StopAsync().GetAwaiter().GetResult();

    /// <summary>
    /// Una conexión de micrófono: responde al saludo, anuncia el micrófono y lee paquetes del teléfono hasta que
    /// la conexión termina (cierre, basura, silencio de <see cref="MicrophoneReadTimeout"/> o cierre local).
    /// </summary>
    private sealed class MicrophoneSession
    {
        private readonly TcpPacketServer _owner;
        private readonly TcpClient _client;
        private readonly CancellationTokenSource _cts;

        public MicrophoneSession(TcpPacketServer owner, TcpClient client, string endpoint, CancellationToken serverToken)
        {
            _owner = owner;
            _client = client;
            _cts = CancellationTokenSource.CreateLinkedTokenSource(serverToken);
            Endpoint = endpoint;
            Completion = Task.CompletedTask;
        }

        public string Endpoint { get; }
        public Task Completion { get; private set; }

        public void Start() => Completion = Task.Run(RunAsync);

        public void Close()
        {
            try { _cts.Cancel(); } catch (ObjectDisposedException) { }
            try { _client.Close(); } catch { }
        }

        private async Task RunAsync()
        {
            string? reason = null;
            bool announced = false;
            try
            {
                var stream = _client.GetStream();
                using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token))
                {
                    timeout.CancelAfter(WriteTimeout);
                    await stream.WriteAsync(
                        StreamProtocol.CreateHello(AudioStreamFormat.Microphone, StreamFunction.Microphone),
                        timeout.Token).ConfigureAwait(false);
                }

                announced = true;
                _owner.StatusChanged?.Invoke($"Micrófono conectado: {Endpoint}");
                _owner.MicrophoneConnected?.Invoke(AudioStreamFormat.Microphone, Endpoint);
                await ReadPacketsAsync(stream).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (_cts.IsCancellationRequested) { }
            catch (OperationCanceledException) { reason = "tiempo de espera agotado"; }
            catch (EndOfStreamException) { }
            catch (InvalidDataException ex) { reason = ex.Message; }
            catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException)
            {
                reason = "conexión perdida";
            }
            catch (Exception ex)
            {
                reason = ex.Message; // p. ej. la salida de audio no se pudo abrir
            }
            finally
            {
                Close();
                _cts.Dispose();
                if (announced) _owner.OnMicrophoneEnded(this, reason);
                else _owner.DropUnannouncedMicrophone(this);
            }
        }

        private async Task ReadPacketsAsync(NetworkStream stream)
        {
            var header = new byte[StreamProtocol.PacketHeaderSize];
            var payload = new byte[StreamProtocol.MaxPayloadBytes];
            while (!_cts.IsCancellationRequested)
            {
                await ReadExactAsync(stream, header, header.Length).ConfigureAwait(false);
                if (!StreamProtocol.TryParsePacketHeader(header, out var h))
                    throw new InvalidDataException("trama inválida");
                await ReadExactAsync(stream, payload, h.PayloadLength).ConfigureAwait(false);
                _owner.MicrophonePacketReceived?.Invoke(h, payload.AsSpan(0, h.PayloadLength));
            }
        }

        private async Task ReadExactAsync(NetworkStream stream, byte[] buffer, int count)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
            timeout.CancelAfter(MicrophoneReadTimeout);
            int got = 0;
            while (got < count)
            {
                int n = await stream.ReadAsync(buffer.AsMemory(got, count - got), timeout.Token).ConfigureAwait(false);
                if (n == 0) throw new EndOfStreamException();
                got += n;
            }
        }
    }

    /// <summary>Una sesión que murió antes de anunciarse (no hubo <c>MicrophoneConnected</c>): solo se libera su hueco.</summary>
    private void DropUnannouncedMicrophone(MicrophoneSession session)
    {
        lock (_gate)
        {
            if (ReferenceEquals(_micSession, session)) _micSession = null;
        }
    }

    private sealed class ClientSession
    {
        private readonly TcpPacketServer _owner;
        private readonly TcpClient _client;
        private readonly Channel<byte[]> _queue;
        private readonly CancellationTokenSource _cts;

        public ClientSession(TcpPacketServer owner, TcpClient client, CancellationToken serverToken)
        {
            _owner = owner;
            _client = client;
            _cts = CancellationTokenSource.CreateLinkedTokenSource(serverToken);
            RemoteEndpoint = client.Client.RemoteEndPoint?.ToString() ?? "desconocido";
            _queue = Channel.CreateBounded<byte[]>(
                new BoundedChannelOptions(QueueCapacity)
                {
                    FullMode = BoundedChannelFullMode.DropOldest,
                    SingleReader = true,
                    SingleWriter = false
                },
                dropped => { if (!StreamProtocol.IsControlFrame(dropped)) Interlocked.Increment(ref owner._packetsDropped); });
            Completion = Task.CompletedTask;
        }

        public string RemoteEndpoint { get; }
        public Task Completion { get; private set; }

        public void Start() => Completion = Task.Run(RunAsync);

        public void Enqueue(byte[] packet) => _queue.Writer.TryWrite(packet);

        public void Close()
        {
            try { _cts.Cancel(); } catch (ObjectDisposedException) { }
            _queue.Writer.TryComplete();
            try { _client.Close(); } catch { }
        }

        private async Task RunAsync()
        {
            string? reason = null;
            try
            {
                var stream = _client.GetStream();
                await WriteAsync(stream, _owner._hello).ConfigureAwait(false);
                _ = Task.Run(() => ReadPingsAsync(stream));

                await foreach (var packet in _queue.Reader.ReadAllAsync(_cts.Token).ConfigureAwait(false))
                {
                    await WriteAsync(stream, packet).ConfigureAwait(false);
                    if (StreamProtocol.IsControlFrame(packet)) continue; // los pong no son paquetes de audio: no cuentan
                    Interlocked.Increment(ref _owner._packetsSent);
                    Interlocked.Add(ref _owner._bytesSent, packet.Length);
                }
            }
            catch (OperationCanceledException) when (_cts.IsCancellationRequested) { }
            catch (OperationCanceledException) { reason = "tiempo de espera agotado"; }
            catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException)
            {
                reason = "conexión perdida";
            }
            catch (Exception ex)
            {
                reason = ex.Message;
            }
            finally
            {
                Close();
                _owner.OnSessionEnded(this, reason);
                _cts.Dispose();
            }
        }


        /// <summary>
        /// Atiende los sondeos de latencia del cliente. Un cliente v1 no envía nada (la lectura queda
        /// esperando); si el cliente cierra o envía basura, la sesión termina.
        /// </summary>
        private async Task ReadPingsAsync(NetworkStream stream)
        {
            var buffer = new byte[StreamProtocol.PingSize];
            try
            {
                while (!_cts.IsCancellationRequested)
                {
                    int got = 0;
                    while (got < buffer.Length)
                    {
                        int n = await stream.ReadAsync(buffer.AsMemory(got), _cts.Token).ConfigureAwait(false);
                        if (n == 0) return; // el cliente cerró
                        got += n;
                    }
                    if (!StreamProtocol.TryParsePing(buffer, out var ping)) return; // basura: se corta
                    var frame = new byte[StreamProtocol.PongFrameSize];
                    StreamProtocol.WritePongFrame(frame, new Pong(ping.Id, ping.ClientTimeMs, _owner.ServerTimeMs()));
                    Enqueue(frame); // misma cola que el audio: el RTT incluye la espera real en cola
                }
            }
            catch (Exception ex) when (ex is OperationCanceledException or IOException or SocketException or ObjectDisposedException)
            {
                // Cierre normal o corte de red: el finally termina la sesión; no hay nada más que informar.
            }
            finally
            {
                Close(); // fin de lectura = fin de sesión (desbloquea al escritor)
            }
        }
        private async ValueTask WriteAsync(NetworkStream stream, byte[] data)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
            timeout.CancelAfter(WriteTimeout);
            await stream.WriteAsync(data, timeout.Token).ConfigureAwait(false);
        }
    }
}
