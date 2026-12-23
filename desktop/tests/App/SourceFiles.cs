namespace PhoneBridge.Tests.App;

/// <summary>Localiza los archivos XAML/C# de la app subiendo desde la carpeta de pruebas (no dependen del directorio actual).</summary>
internal static class SourceFiles
{
    public static string AppDir { get; } = Find();

    private static string Find()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "src", "app", "Localization");
            if (Directory.Exists(candidate)) return Path.Combine(dir.FullName, "src", "app");
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("No se encontró desktop/src/app subiendo desde " + AppContext.BaseDirectory);
    }
}
