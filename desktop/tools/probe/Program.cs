// PhoneBridge – herramienta de verificación del lado Windows.
//
//   selftest   Reproduce un tono (440 Hz izq / 880 Hz der) por el dispositivo de salida
//              predeterminado, lo captura con WASAPI loopback, lo transmite por TCP con el
//              servidor real y analiza el flujo recibido con un cliente independiente.
//              Código de salida 0 = OK, 1 = fallo.  Dura ≈ 8 s.  Se oye el tono (volumen bajo).
//
//   rtt        Mide el RTT ping/pong (protocolo v2) contra el servidor real por loopback y comprueba
//              que el audio no pierde paquetes. NO reproduce sonido. Código de salida 0 = OK.
//
//   serve      Arranca pipeline + servidor sin interfaz gráfica (útil para probar el cliente
//              Android con adb reverse). Opción --tone para reproducir un tono continuo.
//
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using NAudio.Wave;
using PhoneBridge.Application;
using PhoneBridge.Domain;
using PhoneBridge.Infrastructure;

internal static class Program
{
    private const double LeftHz = 440, RightHz = 880;

    private static async Task<int> Main(string[] args)
    {
        string mode = args.FirstOrDefault() ?? "selftest";
        return mode switch
        {
            "selftest" => await SelfTestAsync(),
            "serve" => await ServeAsync(args.Contains("--tone")),
            "rtt" => await RttAsync(sendPings: !args.Contains("--no-ping")),
            _ => Usage()
        };
    }

    /// <summary>Composición idéntica a la de la app WPF (raíz de composición de herramienta).</summary>
    private static TransmissionService NewService() => new(
        new TransmissionPipeline(() => new WasapiCaptureSource(), new WdlPcmConverterFactory()),
        new TcpPacketServer());

    private static int Usage()
    {
        Console.WriteLine("Uso: PhoneBridge.Probe [selftest | rtt | serve [--tone]]");
        return 2;
    }

    // ───────────────────────────── rtt ─────────────────────────────

    /// <summary>Un cliente envía pings durante 5 s mientras recibe el audio (o el silencio sintético) del servidor real.</summary>
    private static async Task<int> RttAsync(bool sendPings)
    {
        using var service = NewService();
        service.Start(0);
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, service.Port);
        var stream = client.GetStream();

        var hello = new byte[StreamProtocol.HelloSize];
        await ReadExactAsync(stream, hello);
        if (!StreamProtocol.TryParseHello(hello, out _, out var version)) throw new InvalidDataException("Saludo inválido");
        Console.WriteLine($"Servidor habla protocolo v{version}");

        var clock = Stopwatch.StartNew();
        var rtts = new List<double>();
        var seqs = new List<uint>();
        var pingsSent = 0;
        using var done = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        var reader = Task.Run(async () =>
        {
            var header = new byte[StreamProtocol.PacketHeaderSize];
            while (!done.IsCancellationRequested)
            {
                await ReadExactAsync(stream, header);
                if (StreamProtocol.IsControlFrame(header))
                {
                    var body = new byte[StreamProtocol.PongBodySize];
                    await ReadExactAsync(stream, body);
                    if (!StreamProtocol.TryParsePongBody(body, out var pong)) throw new InvalidDataException("Pong inválido");
                    rtts.Add(clock.Elapsed.TotalMilliseconds - pong.ClientTimeMs);
                }
                else
                {
                    if (!StreamProtocol.TryParsePacketHeader(header, out var h)) throw new InvalidDataException("Cabecera de paquete inválida");
                    await ReadExactAsync(stream, new byte[h.PayloadLength]);
                    seqs.Add(h.Sequence);
                }
            }
        });

        var ping = new byte[StreamProtocol.PingSize];
        try
        {
            while (!done.IsCancellationRequested)
            {
                if (sendPings) StreamProtocol.WritePing(ping, new Ping((uint)pingsSent++, (uint)clock.ElapsedMilliseconds));
                if (sendPings) await stream.WriteAsync(ping, done.Token);
                await Task.Delay(50, done.Token);
            }
        }
        catch (OperationCanceledException) { }
        // Esperar al lector antes de tocar sus listas; su fallo (si lo hubo) se muestra, no se oculta.
        string? readerError = null;
        try { await reader.WaitAsync(TimeSpan.FromSeconds(2)); }
        catch (OperationCanceledException) { }
        catch (Exception ex) { readerError = ex.Message; }
        if (readerError is not null) Console.WriteLine($"Lector terminó con error: {readerError}");

        rtts.Sort();
        double Pct(double p) => rtts.Count == 0 ? double.NaN : rtts[Math.Clamp((int)Math.Ceiling(p * rtts.Count) - 1, 0, rtts.Count - 1)];
        int gaps = 0;
        var gapAt = new List<int>();
        for (int i = 1; i < seqs.Count; i++) if (seqs[i] != seqs[i - 1] + 1) { gaps++; gapAt.Add(i); }
        Console.WriteLine($"Pings enviados={pingsSent} respondidos={rtts.Count}  RTT mediana={Pct(0.5):F1} ms  p95={Pct(0.95):F1} ms");
        Console.WriteLine($"Paquetes de audio recibidos={seqs.Count}  huecos de secuencia={gaps}" + (gaps > 0 ? $" (en los paquetes nº {string.Join(", ", gapAt)})" : ""));

        await service.StopAsync();
        bool ok = readerError is null && seqs.Count > 100 && gaps == 0 && (!sendPings || (rtts.Count >= pingsSent - 2 && Pct(0.5) < 50));
        Console.WriteLine(ok ? "RESULTADO: OK" : "RESULTADO: FALLO");
        return ok ? 0 : 1;
    }

    // ───────────────────────────── serve ─────────────────────────────

    private static async Task<int> ServeAsync(bool tone)
    {
        using var service = NewService();
        service.Status += m => Console.WriteLine($"[server] {m}");

        service.Start();
        using var player = tone ? StartTone(0.2f) : null;

        using var stop = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
        Console.WriteLine("Sirviendo en el puerto 48123. Ctrl+C para salir.");
        try
        {
            while (true)
            {
                await Task.Delay(2000, stop.Token);
                Console.WriteLine($"[stats ] cliente={(service.Stats.HasClient ? service.Stats.ClientEndpoint : "-")} " +
                                  $"enviados={service.Stats.PacketsSent} descartados={service.Stats.PacketsDropped} nivel={service.Stats.PeakLevel:F2}");
            }
        }
        catch (OperationCanceledException) { }
        await service.StopAsync();
        return 0;
    }

    // ──────────────────────────── selftest ────────────────────────────

    private sealed record Capture(
        AudioStreamFormat Format, List<(uint seq, uint ts)> Headers, List<byte> Pcm, long WallMs);

    private static async Task<int> SelfTestAsync()
    {
        var failures = new List<string>();
        void Check(bool ok, string what, string detail)
        {
            Console.WriteLine($"  [{(ok ? " OK " : "FAIL")}] {what}: {detail}");
            if (!ok) failures.Add(what);
        }

        Console.WriteLine("PhoneBridge – autoprueba de transmisión Windows → TCP");
        using var service = NewService();
        service.Status += m => Console.WriteLine($"  [audio] {m}");
        service.Start(0);

        // ── Fase 0: audio ambiente ───────────────────────────────────────
        // El loopback captura TODO lo que suena en el PC. Si hay música/vídeo de fondo, el tono no
        // estará "puro" y el silencio no será silencio: se miden y se ajustan las comprobaciones.
        var ambient = await RecordAsync(service.Port, TimeSpan.FromSeconds(1.5));
        var ambientPcm = Samples(ambient.Pcm);
        int ambientPeak = Math.Max(Peak(ambientPcm, 0), Peak(ambientPcm, 1));
        bool quiet = ambientPeak < 100;
        Console.WriteLine(quiet
            ? $"Fase 0: sistema en silencio (pico ambiente {ambientPeak}): comprobaciones estrictas"
            : $"Fase 0: el PC está reproduciendo otro audio (pico ambiente {ambientPeak}); se relajan las " +
              "comprobaciones de pureza y silencio. Pausa otros sonidos para la prueba estricta.");
        double purity = quiet ? 0.9 : 0.4;

        // ── Fase 1: tono sonando ─────────────────────────────────────────
        Console.WriteLine("Fase 1: tono 440 Hz (L) + 880 Hz (R) durante 4 s");
        var player = StartTone(0.2f);
        await Task.Delay(700); // deja que el tono llegue a la mezcla del sistema
        var tone = await RecordAsync(service.Port, TimeSpan.FromSeconds(4));

        Check(tone.Format == AudioStreamFormat.Default, "Saludo/formato", tone.Format.ToString());
        var pcm = Samples(tone.Pcm);
        int frames = pcm.Length / 2;
        double seconds = frames / 48000.0;

        var seqGaps = SequenceGaps(tone.Headers);
        Check(seqGaps == 0, "Secuencia continua (sin paquetes perdidos)", $"{tone.Headers.Count} paquetes, huecos={seqGaps}");
        double realtime = seconds * 1000.0 / tone.WallMs;
        Check(realtime is > 0.93 and < 1.07, "Ritmo = tiempo real", $"{seconds:F2} s de audio en {tone.WallMs / 1000.0:F2} s de reloj (x{realtime:F3})");

        int skip = 48000 / 2; // descarta 0.5 s iniciales
        var seg = pcm.AsSpan(skip * 2).ToArray();
        double lAtL = ToneShare(seg, 0, LeftHz), lAtR = ToneShare(seg, 0, RightHz);
        double rAtR = ToneShare(seg, 1, RightHz), rAtL = ToneShare(seg, 1, LeftHz);
        Check(lAtL > purity, "Canal IZQUIERDO contiene 440 Hz", $"{lAtL:P1} de la energía");
        Check(rAtR > purity, "Canal DERECHO contiene 880 Hz", $"{rAtR:P1} de la energía");
        // 880 Hz solo suena en R y 440 Hz solo en L: si estuvieran intercambiados, esto fallaría
        Check(lAtR < lAtL / 5 && rAtL < rAtR / 5, "Sin intercambio L/R ni fugas", $"L@880={lAtR:P2}  R@440={rAtL:P2}");
        int peakL = Peak(seg, 0), peakR = Peak(seg, 1);
        Check(peakL > 3000 && peakR > 3000, "Nivel de señal presente", $"pico L={peakL} R={peakR} (de 32767)");
        Console.WriteLine($"         nivel del medidor: {service.Stats.PeakLevel:F2}");

        // ── Fase 2: silencio ─────────────────────────────────────────────
        Console.WriteLine("Fase 2: se detiene el tono; el flujo debe seguir vivo (silencio continuo)");
        player.Dispose();
        await Task.Delay(800); // deja pasar el umbral de inactividad
        var idle = await RecordAsync(service.Port, TimeSpan.FromSeconds(2));
        var idlePcm = Samples(idle.Pcm);
        double idleSeconds = idlePcm.Length / 2 / 48000.0;
        double idleRatio = idleSeconds * 1000.0 / idle.WallMs;
        Check(idleRatio is > 0.9 and < 1.1, "Flujo continuo durante el silencio",
              $"{idleSeconds:F2} s de audio en {idle.WallMs / 1000.0:F2} s (x{idleRatio:F3})");
        int idlePeak = Math.Max(Peak(idlePcm, 0), Peak(idlePcm, 1));
        if (quiet) Check(idlePeak < 50, "El silencio es silencio (no se inventa audio)", $"pico={idlePeak}");
        else Console.WriteLine($"  [ -- ] Comprobación de silencio omitida: hay audio ambiente (pico {idlePeak})");
        Check(SequenceGaps(idle.Headers) == 0, "Secuencia continua en silencio", $"huecos={SequenceGaps(idle.Headers)}");

        // ── Fase 3: reanudación ──────────────────────────────────────────
        Console.WriteLine("Fase 3: el tono vuelve tras el silencio");
        player = StartTone(0.2f);
        await Task.Delay(700);
        var again = await RecordAsync(service.Port, TimeSpan.FromSeconds(2));
        var seg2 = Samples(again.Pcm).AsSpan(48000 / 4 * 2).ToArray();
        Check(ToneShare(seg2, 0, LeftHz) > purity && ToneShare(seg2, 1, RightHz) > purity, "Audio reanudado tras silencio",
              $"L={ToneShare(seg2, 0, LeftHz):P1} R={ToneShare(seg2, 1, RightHz):P1}");
        player.Dispose();

        Console.WriteLine($"Servidor: paquetes enviados={service.Stats.PacketsSent}, descartados={service.Stats.PacketsDropped}");
        await service.StopAsync();

        Console.WriteLine(failures.Count == 0 ? "RESULTADO: OK" : $"RESULTADO: FALLO ({failures.Count}): {string.Join("; ", failures)}");
        return failures.Count == 0 ? 0 : 1;
    }

    private static async Task<Capture> RecordAsync(int port, TimeSpan duration)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, port);
        var stream = client.GetStream();

        var hello = new byte[StreamProtocol.HelloSize];
        await ReadExactAsync(stream, hello);
        if (!StreamProtocol.TryParseHello(hello, out var format))
            throw new InvalidDataException("Saludo inválido");

        var headers = new List<(uint, uint)>();
        var pcm = new List<byte>();
        var header = new byte[StreamProtocol.PacketHeaderSize];
        var sw = Stopwatch.StartNew();
        // El primer paquete marca el inicio del cronómetro (el saludo llega al conectar).
        long startMs = -1;
        while (startMs < 0 || sw.ElapsedMilliseconds - startMs < duration.TotalMilliseconds)
        {
            await ReadExactAsync(stream, header);
            if (!StreamProtocol.TryParsePacketHeader(header, out var h))
                throw new InvalidDataException("Cabecera de paquete inválida");
            var payload = new byte[h.PayloadLength];
            await ReadExactAsync(stream, payload);
            if (startMs < 0) startMs = sw.ElapsedMilliseconds;
            headers.Add((h.Sequence, h.TimestampMs));
            pcm.AddRange(payload);
        }
        // El primer paquete llegó en bloque con los acumulados; se excluye del cálculo de ritmo.
        return new Capture(format, headers, pcm, sw.ElapsedMilliseconds - startMs);
    }

    private static async Task ReadExactAsync(Stream s, byte[] buf)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        int got = 0;
        while (got < buf.Length)
        {
            int n = await s.ReadAsync(buf.AsMemory(got), cts.Token);
            if (n == 0) throw new EndOfStreamException("El servidor cerró la conexión");
            got += n;
        }
    }

    private static int SequenceGaps(List<(uint seq, uint ts)> h)
    {
        int gaps = 0;
        for (int i = 1; i < h.Count; i++) if (h[i].seq != h[i - 1].seq + 1) gaps++;
        return gaps;
    }

    private static short[] Samples(List<byte> pcm)
    {
        var s = new short[pcm.Count / 2];
        for (int i = 0; i < s.Length; i++) s[i] = (short)(pcm[i * 2] | pcm[i * 2 + 1] << 8);
        return s;
    }

    private static int Peak(short[] stereo, int ch)
    {
        int p = 0;
        for (int i = ch; i < stereo.Length; i += 2) p = Math.Max(p, Math.Abs((int)stereo[i]));
        return p;
    }

    /// <summary>Fracción de la energía del canal que está en la frecuencia dada (Goertzel).</summary>
    private static double ToneShare(short[] stereo, int ch, double hz)
    {
        int n = stereo.Length / 2;
        double w = 2 * Math.PI * hz / 48000.0, coeff = 2 * Math.Cos(w), s1 = 0, s2 = 0, total = 0;
        for (int i = 0; i < n; i++)
        {
            double x = stereo[i * 2 + ch];
            double s0 = x + coeff * s1 - s2;
            s2 = s1; s1 = s0;
            total += x * x;
        }
        if (total < 1) return 0;
        double power = s1 * s1 + s2 * s2 - coeff * s1 * s2;
        return Math.Min(1.0, 2 * power / n / total);
    }

    // ───────────────────────────── tono ─────────────────────────────

    private static IDisposable StartTone(float amplitude)
    {
        var provider = new StereoTone(amplitude);
        var output = new WasapiOut(NAudio.CoreAudioApi.AudioClientShareMode.Shared, 50);
        output.Init(provider);
        output.Play();
        return new ToneHandle(output);
    }

    private sealed class ToneHandle(WasapiOut output) : IDisposable
    {
        public void Dispose() { try { output.Stop(); } catch { } output.Dispose(); }
    }

    private sealed class StereoTone : ISampleProvider
    {
        private readonly float _amp;
        private long _n;
        public StereoTone(float amp) => _amp = amp;
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);

        public int Read(float[] buffer, int offset, int count)
        {
            for (int i = 0; i < count; i += 2, _n++)
            {
                buffer[offset + i] = _amp * (float)Math.Sin(2 * Math.PI * LeftHz * _n / 48000.0);
                buffer[offset + i + 1] = _amp * (float)Math.Sin(2 * Math.PI * RightHz * _n / 48000.0);
            }
            return count;
        }
    }
}
