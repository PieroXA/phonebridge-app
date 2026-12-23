using Microsoft.Win32;
using Windows.Devices.Enumeration;

namespace PhoneBridge.CameraSpike;

/// <summary>
/// Instala y quita la clase COM de la fuente. Todo lo que toca está en <see cref="PrintChanges"/> y se deshace con
/// <see cref="Uninstall"/>. Solo estos dos comandos (y <c>status</c>) hablan con el sistema.
/// </summary>
internal static class Installer
{
    private static string Root => Ids.InstallRoot;
    private static string BinDir => Path.Combine(Root, "bin");
    private static string ComHost => Path.Combine(BinDir, "PhoneBridge.CameraSpike.Source.comhost.dll");
    private static string SourceFiles => Path.Combine(AppContext.BaseDirectory, "source-files");
    private static string ClsidKey => $@"SOFTWARE\Classes\CLSID\{Ids.SourceClsidBraces}";
    private const string LocalServiceSid = "*S-1-5-19";

    public static int PrintChanges()
    {
        Console.WriteLine($"""
            CAMBIOS QUE HACE LA PRUEBA EN EL SISTEMA (todo se deshace con 'uninstall'):

            install  (administrador)
              1. Crea la carpeta {Root}
                 y copia en {BinDir} los archivos de la fuente de medios ({FileCount()} archivos, {FileSizeMb():F1} MB).
              2. Da permiso de modificación sobre esa carpeta a la cuenta LocalService (S-1-5-19), que es la que usa
                 Frame Server para cargar la DLL (la carpeta del usuario no se puede leer desde esa cuenta).
              3. Registra la clase COM con regsvr32: crea HKLM\{ClsidKey}
                 (InprocServer32 apunta a {ComHost}).

            serve  (usuario normal)
              4. Crea con MFCreateVirtualCamera una cámara virtual SOLO DE LA SESIÓN llamada «{Ids.CameraName}»:
                 existe mientras el proceso vive y desaparece al cerrarse. Mientras tanto aparece como cámara en Windows
                 y Frame Server (servicio del sistema) carga la DLL.

            uninstall  (administrador)
              5. Quita el registro COM (regsvr32 /u) y borra {Root}.

            NO toca: Smart App Control, antivirus, firewall, directivas, controladores, otros servicios ni el proyecto.
            """);
        return 0;
    }

    public static int PrintStatus()
    {
        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var key = hklm.OpenSubKey(ClsidKey + @"\InprocServer32");
        Console.WriteLine($"administrador:          {Commands.IsAdministrator()}");
        Console.WriteLine($"clave HKLM\\{ClsidKey}: {(key is null ? "NO existe" : "existe -> " + key.GetValue(null))}");
        Console.WriteLine($"carpeta {Root}: {(Directory.Exists(Root) ? "existe" : "NO existe")}");
        Console.WriteLine($"Frame Server:           {FrameServerState()}");
        var loaders = Commands.Run("tasklist", "/m PhoneBridge.CameraSpike.Source.comhost.dll").Output;
        Console.WriteLine($"procesos con la DLL cargada: {(loaders.Contains("comhost", StringComparison.OrdinalIgnoreCase) ? "\n" + loaders : "ninguno")}");
        var cams = DeviceInformation.FindAllAsync(DeviceClass.VideoCapture).AsTask().GetAwaiter().GetResult()
            .Select(d => d.Name).ToList();
        Console.WriteLine($"cámaras de vídeo visibles: {(cams.Count == 0 ? "ninguna" : string.Join(" | ", cams))}");
        Console.WriteLine($"cámara de prueba visible:  {cams.Any(c => c.Contains("PhoneBridge", StringComparison.OrdinalIgnoreCase))}");
        return 0;
    }

    public static int Install()
    {
        RequireAdministrator();
        if (!Directory.Exists(SourceFiles)) throw new DirectoryNotFoundException($"Falta {SourceFiles}: compila la herramienta primero.");

        Directory.CreateDirectory(BinDir);
        foreach (var file in Directory.GetFiles(SourceFiles, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(BinDir, Path.GetRelativePath(SourceFiles, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
        Console.WriteLine($"1. Copiados {FileCount()} archivos a {BinDir}");

        var acl = Commands.Run("icacls", $"\"{Root}\" /grant {LocalServiceSid}:(OI)(CI)M /T /Q");
        Console.WriteLine($"2. icacls LocalService: código {acl.Code} {acl.Output}");
        if (acl.Code != 0) throw new InvalidOperationException("icacls falló");

        var reg = Commands.Run("regsvr32", $"/s \"{ComHost}\"");
        Console.WriteLine($"3. regsvr32: código {reg.Code} {reg.Output}");
        if (reg.Code != 0) throw new InvalidOperationException("regsvr32 falló (¿falta el runtime .NET 8 de escritorio?)");
        return PrintStatus();
    }

    public static int Uninstall()
    {
        RequireAdministrator();
        if (File.Exists(ComHost))
        {
            var reg = Commands.Run("regsvr32", $"/u /s \"{ComHost}\"");
            Console.WriteLine($"regsvr32 /u: código {reg.Code} {reg.Output}");
        }
        else Console.WriteLine("No hay DLL que desregistrar (ya estaba quitada).");

        // Borra la clave por si regsvr32 no pudo (no falla si no existe).
        using (var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            hklm.DeleteSubKeyTree(ClsidKey, throwOnMissingSubKey: false);

        // Frame Server puede tardar unos segundos en soltar la DLL tras cerrar la cámara.
        for (int i = 0; i < 20 && Directory.Exists(Root); i++)
        {
            try { Directory.Delete(Root, recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Thread.Sleep(500); }
        }
        Console.WriteLine($"carpeta {Root}: {(Directory.Exists(Root) ? "SIGUE EXISTIENDO (algún proceso tiene la DLL cargada)" : "borrada")}");
        return PrintStatus();
    }

    private static void RequireAdministrator()
    {
        if (!Commands.IsAdministrator())
            throw new UnauthorizedAccessException("Este comando necesita administrador (aviso UAC). Ejecútalo desde una consola elevada.");
    }

    private static string FrameServerState()
    {
        var q = Commands.Run("sc", "query FrameServer").Output;
        foreach (var line in q.Split('\n'))
            if (line.Contains("STATE") || line.Contains("ESTADO")) return line.Trim();
        return q.Length == 0 ? "desconocido" : q.Split('\n')[0].Trim();
    }

    private static int FileCount() => Directory.Exists(SourceFiles) ? Directory.GetFiles(SourceFiles, "*", SearchOption.AllDirectories).Length : 0;

    private static double FileSizeMb() => Directory.Exists(SourceFiles)
        ? Directory.GetFiles(SourceFiles, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length) / 1048576.0 : 0;
}
