using System.Diagnostics;
using System.Security.Principal;

namespace PhoneBridge.CameraSpike;

internal static class Commands
{
    public static async Task<int> RunAsync(string[] args)
    {
        string cmd = args.Length > 0 ? args[0].ToLowerInvariant() : "help";
        try
        {
            return cmd switch
            {
                "selftest" => SelfTest.Run(),
                "changes" => Installer.PrintChanges(),
                "status" => Installer.PrintStatus(),
                "install" => Installer.Install(),
                "uninstall" => Installer.Uninstall(),
                "serve" => CameraHost.Serve(args.Length > 1 && int.TryParse(args[1], out var s) ? s : 120),
                "verify" => await FrameVerifier.RunAsync(args.Length > 1 && int.TryParse(args[1], out var n) ? n : 30),
                _ => Help(),
            };
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"ERROR: {ex.GetType().Name}: {ex.Message}");
            return 1;
        }
    }

    private static int Help()
    {
        Console.WriteLine("""
            camera-spike: estudio de la cámara virtual (INI-03). Solo 'selftest', 'changes' y 'status' no tocan el sistema.
              selftest        comprueba el patrón de prueba (sin tocar el sistema)
              changes         lista los cambios exactos que harían 'install' y 'serve'
              status          muestra el estado actual (registro, carpeta, cámara, procesos)
              install         [ADMINISTRADOR] copia la fuente a C:\ProgramData y registra la clase COM en HKLM
              serve [seg]     crea la cámara virtual (solo de la sesión) y espera; al terminar la quita
              verify [n]      lee n fotogramas desde otra aplicación (Windows.Media.Capture) y comprueba el patrón
              uninstall       [ADMINISTRADOR] quita el registro y borra la carpeta
            """);
        return 0;
    }

    public static bool IsAdministrator()
    {
        using var id = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
    }

    /// <summary>Ejecuta un programa y devuelve su código de salida y su salida.</summary>
    public static (int Code, string Output) Run(string file, string arguments)
    {
        var psi = new ProcessStartInfo(file, arguments)
        {
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
        };
        using var p = Process.Start(psi)!;
        string text = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        p.WaitForExit();
        return (p.ExitCode, text.Trim());
    }
}
