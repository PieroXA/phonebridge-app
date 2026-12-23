using System.Net;
using System.Net.Sockets;
using System.Text;

namespace PhoneBridge.Tests.Infrastructure;

/// <summary>Servidor adb falso por TCP (solo el trozo del protocolo que usa AdbUsbBridge), para probar sin teléfono.</summary>
internal sealed class FakeAdbServer : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _cts = new();
    private readonly List<NetworkStream> _trackers = new();
    private readonly List<string> _requests = new();
    private readonly object _gate = new();
    private string _devices = "";

    public FakeAdbServer()
    {
        _listener.Start();
        _ = Task.Run(AcceptLoopAsync);
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    /// <summary>Salida que devuelve <c>shell:am start …</c>.</summary>
    public string ShellOutput { get; set; } = "Starting: Intent { cmp=com.phonebridge/.presentation.MainActivity }\n";

    /// <summary>Si no está vacío, <c>reverse:forward</c> responde FAIL con este motivo.</summary>
    public string ReverseFailure { get; set; } = "";

    public IReadOnlyList<string> Requests { get { lock (_gate) return _requests.ToArray(); } }

    public void SetDevices(string text)
    {
        NetworkStream[] trackers;
        lock (_gate) { _devices = text; trackers = _trackers.ToArray(); }
        foreach (var t in trackers) _ = TrySendBlockAsync(t, text);
    }

    /// <summary>Cierra las conexiones de vigilancia (como si el servidor adb se reiniciara).</summary>
    public void DropTrackers()
    {
        lock (_gate)
        {
            foreach (var t in _trackers) t.Close();
            _trackers.Clear();
        }
    }

    private async Task AcceptLoopAsync()
    {
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                var client = await _listener.AcceptTcpClientAsync(_cts.Token);
                _ = Task.Run(() => HandleAsync(client));
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or SocketException) { }
    }

    private async Task HandleAsync(TcpClient client)
    {
        using var _ = client;
        var stream = client.GetStream();
        try
        {
            string? transport = null;
            while (true)
            {
                var request = await ReadRequestAsync(stream);
                lock (_gate) _requests.Add(request);

                if (request == "host:track-devices")
                {
                    await WriteAsync(stream, "OKAY");
                    string current;
                    lock (_gate) { current = _devices; _trackers.Add(stream); }
                    await TrySendBlockAsync(stream, current);
                    await Task.Delay(Timeout.Infinite, _cts.Token); // la conexión queda abierta
                }
                else if (request.StartsWith("host:transport:", StringComparison.Ordinal))
                {
                    transport = request["host:transport:".Length..];
                    await WriteAsync(stream, "OKAY");
                }
                else if (request.StartsWith("reverse:forward:", StringComparison.Ordinal) && transport is not null)
                {
                    if (ReverseFailure.Length > 0) { await WriteAsync(stream, "FAIL" + $"{ReverseFailure.Length:x4}" + ReverseFailure); return; }
                    await WriteAsync(stream, "OKAYOKAY");
                    return;
                }
                else if (request.StartsWith("shell:", StringComparison.Ordinal) && transport is not null)
                {
                    await WriteAsync(stream, "OKAY" + ShellOutput);
                    return; // cerrar la conexión marca el fin de la salida
                }
                else
                {
                    await WriteAsync(stream, "FAIL0007unknown");
                    return;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or ObjectDisposedException or SocketException or EndOfStreamException) { }
    }

    private static async Task<string> ReadRequestAsync(NetworkStream stream)
    {
        var header = new byte[4];
        await ReadExactAsync(stream, header);
        var length = Convert.ToInt32(Encoding.ASCII.GetString(header), 16);
        var payload = new byte[length];
        await ReadExactAsync(stream, payload);
        return Encoding.ASCII.GetString(payload);
    }

    private static async Task ReadExactAsync(NetworkStream stream, byte[] buffer)
    {
        int read = 0;
        while (read < buffer.Length)
        {
            int n = await stream.ReadAsync(buffer.AsMemory(read));
            if (n == 0) throw new EndOfStreamException();
            read += n;
        }
    }

    private static Task WriteAsync(NetworkStream stream, string text) =>
        stream.WriteAsync(Encoding.ASCII.GetBytes(text)).AsTask();

    private static async Task TrySendBlockAsync(NetworkStream stream, string text)
    {
        try { await WriteAsync(stream, $"{Encoding.UTF8.GetByteCount(text):x4}{text}"); }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException) { }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _listener.Stop();
        DropTrackers();
        _cts.Dispose();
    }
}
