using System.Windows;
using Microsoft.Win32;
using PhoneBridge.Application;

namespace PhoneBridge.Desktop.Services;

/// <summary>
/// Intercambia el diccionario de colores. «Auto» sigue el tema de aplicaciones de Windows y el modo de
/// alto contraste del sistema tiene prioridad sobre cualquier elección.
/// </summary>
public sealed class ThemeService : IThemeService, IDisposable
{
    private const string PersonalizeKey = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    private readonly ResourceDictionary _slot;
    private ThemeMode _mode = ThemeMode.System;

    public ThemeService(ResourceDictionary slot)
    {
        _slot = slot;
        SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
    }

    public void Apply(ThemeMode mode)
    {
        _mode = mode;
        Reload();
    }

    public void Dispose() => SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;

    private void OnPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e) =>
        System.Windows.Application.Current?.Dispatcher.BeginInvoke(Reload);

    private void Reload()
    {
        bool dark = _mode == ThemeMode.Dark || (_mode == ThemeMode.System && SystemUsesDarkApps());
        string name = SystemParameters.HighContrast ? "HighContrast" : dark ? "Dark" : "Light";

        _slot.MergedDictionaries.Clear();
        _slot.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri($"/PhoneBridge.Desktop;component/Themes/{name}.xaml", UriKind.Relative),
        });
    }

    private static bool SystemUsesDarkApps() =>
        Registry.GetValue(PersonalizeKey, "AppsUseLightTheme", 1) is int light && light == 0;
}
