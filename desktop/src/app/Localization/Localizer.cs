using System.Globalization;
using System.Windows;

namespace PhoneBridge.Desktop.Localization;

/// <summary>Textos de la interfaz que necesita el ViewModel (el XAML usa <c>DynamicResource</c> con las mismas claves).</summary>
public interface IStrings
{
    string Get(string key);
    string Format(string key, params object[] args);
}

public interface ILocalizer : IStrings
{
    AppLanguage Language { get; }
    void SetLanguage(AppLanguage language);
}

/// <summary>
/// Carga el diccionario XAML del idioma elegido en una «ranura» de los recursos de la aplicación.
/// Al cambiarlo, todo lo enlazado con <c>DynamicResource</c> se actualiza al instante.
/// </summary>
public sealed class Localizer : ILocalizer
{
    private readonly ResourceDictionary _slot;
    private ResourceDictionary _current = new();

    public Localizer(ResourceDictionary slot) => _slot = slot;

    public AppLanguage Language { get; private set; } = AppLanguage.English;

    public void SetLanguage(AppLanguage language)
    {
        _current = new ResourceDictionary
        {
            Source = new Uri($"/PhoneBridge.Desktop;component/Localization/Strings.{language.Tag()}.xaml", UriKind.Relative),
        };
        _slot.MergedDictionaries.Clear();
        _slot.MergedDictionaries.Add(_current);
        Language = language;
    }

    public string Get(string key) => _current[key] as string ?? key;

    public string Format(string key, params object[] args) =>
        string.Format(Language.Culture(), Get(key), args);
}
