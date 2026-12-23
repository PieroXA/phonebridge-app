using System.Text.Json;
using System.Text.Json.Serialization;
using PhoneBridge.Application;

namespace PhoneBridge.Infrastructure;

/// <summary>Guarda las preferencias en un JSON (por defecto <c>%APPDATA%\PhoneBridge\settings.json</c>).</summary>
public sealed class JsonSettingsStore : ISettingsStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _path;

    public JsonSettingsStore(string path) => _path = path;

    public static string DefaultPath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PhoneBridge", "settings.json");

    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(_path)) return new AppSettings();
            return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path), Options) ?? new AppSettings();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // Un archivo ilegible no debe impedir abrir la app: se arranca con los valores por defecto
            // y el siguiente Save lo reemplaza.
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            // Se escribe a un temporal y se renombra: un corte a mitad no deja un JSON a medias.
            var temp = _path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(settings, Options));
            File.Move(temp, _path, overwrite: true);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException
                                       or NotSupportedException or ArgumentException)
        {
            throw new IOException(ex.Message, ex); // un solo tipo de fallo para quien guarda
        }
        finally
        {
            TryDeleteTemp(); // si el renombrado falló, el temporal no se queda en disco
        }
    }

    private void TryDeleteTemp()
    {
        try { File.Delete(_path + ".tmp"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // No se pudo limpiar: no es grave, el siguiente Save lo sobrescribe.
        }
    }
}
