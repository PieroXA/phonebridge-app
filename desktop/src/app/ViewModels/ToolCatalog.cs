namespace PhoneBridge.Desktop.ViewModels;

/// <summary>Una función del producto. Hoy solo la bocina está disponible; el resto se muestra como «Próximamente».</summary>
public sealed record ToolEntry(string Id, string TitleKey, string IconKey, bool IsAvailable, string SoonKey = "feature_soon");

/// <summary>
/// Lista de funciones del inicio. Añadir una función = una entrada aquí (+ su caso de uso y su pantalla);
/// el inicio y la pantalla «Funciones» se generan desde esta lista (regla shell-add-feature).
/// </summary>
public static class ToolCatalog
{
    public const string SpeakerId = "speaker";

    public static IReadOnlyList<ToolEntry> All { get; } = new[]
    {
        new ToolEntry(SpeakerId, "feature_speaker", "speaker", IsAvailable: true),
        new ToolEntry("mic", "feature_mic", "mic", false, "feature_mic_soon"),
        new ToolEntry("camera", "feature_camera", "camera", false, "feature_camera_soon"),
        new ToolEntry("screen", "feature_screen", "screen", false),
        new ToolEntry("keyboard", "feature_keyboard", "keyboard", false),
        new ToolEntry("morse", "feature_morse", "morse", false),
        new ToolEntry("remote", "feature_remote", "remote", false),
    };

    /// <summary>Cuántas tarjetas caben en el resumen del inicio (una fila).</summary>
    public const int HomeCount = 3;
}
