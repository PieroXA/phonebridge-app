namespace PhoneBridge.Application;

/// <summary>Tema de color elegido por el usuario. <see cref="System"/> sigue el de Windows.</summary>
public enum ThemeMode { System, Light, Dark }

/// <summary>Preferencias que sobreviven entre sesiones. <c>Language</c> es una etiqueta («es», «en»…) o null = idioma del sistema.</summary>
public sealed record AppSettings(ThemeMode Theme = ThemeMode.System, string? Language = null);

/// <summary>Puerto de salida: dónde se guardan las preferencias (un archivo JSON en producción).</summary>
public interface ISettingsStore
{
    /// <summary>Devuelve lo guardado, o los valores por defecto si no hay nada o el archivo no se puede leer.</summary>
    AppSettings Load();

    /// <exception cref="IOException">Si no se pudo escribir.</exception>
    void Save(AppSettings settings);
}
