using PhoneBridge.Application;

namespace PhoneBridge.Desktop.Services;

/// <summary>Aplica el tema (claro, oscuro, automático o alto contraste) a la aplicación.</summary>
public interface IThemeService
{
    void Apply(ThemeMode mode);
}

public interface IClipboardService
{
    void SetText(string text);
}
