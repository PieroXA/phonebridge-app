namespace PhoneBridge.CameraSpike;

/// <summary>Registro de diagnóstico: Frame Server no tiene consola. Nunca lanza.</summary>
internal static class SpikeLog
{
    private static readonly object Gate = new();

    public static void Write(string message)
    {
        try
        {
            var path = Path.Combine(Ids.InstallRoot, "log.txt");
            lock (Gate)
                File.AppendAllText(path, $"{DateTime.Now:HH:mm:ss.fff} [{Environment.ProcessId}] {message}{Environment.NewLine}");
        }
        catch
        {
            // Sin permiso de escritura (o la carpeta ya no existe): el diagnóstico es opcional.
        }
    }
}
