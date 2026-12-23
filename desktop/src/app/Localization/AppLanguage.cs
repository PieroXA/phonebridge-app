using System.Globalization;

namespace PhoneBridge.Desktop.Localization;

public enum AppLanguage { Spanish, English, Portuguese, French, German }

public static class AppLanguageExtensions
{
    public static string Tag(this AppLanguage language) => language switch
    {
        AppLanguage.Spanish => "es",
        AppLanguage.English => "en",
        AppLanguage.Portuguese => "pt",
        AppLanguage.French => "fr",
        AppLanguage.German => "de",
        _ => "en",
    };

    /// <summary>Cada idioma se nombra en sí mismo para que se reconozca aunque la app esté en otro.</summary>
    public static string NativeName(this AppLanguage language) => language switch
    {
        AppLanguage.Spanish => "Español",
        AppLanguage.English => "English",
        AppLanguage.Portuguese => "Português",
        AppLanguage.French => "Français",
        AppLanguage.German => "Deutsch",
        _ => "English",
    };

    public static CultureInfo Culture(this AppLanguage language) => CultureInfo.GetCultureInfo(language.Tag());

    /// <summary>Acepta «es», «es-PE», «PT-br»…; lo desconocido o vacío cae en inglés (igual que Android).</summary>
    public static AppLanguage FromTag(string? tag)
    {
        var primary = (tag ?? "").Split('-', '_')[0].ToLowerInvariant();
        return Enum.GetValues<AppLanguage>().FirstOrDefault(l => l.Tag() == primary, AppLanguage.English);
    }
}
