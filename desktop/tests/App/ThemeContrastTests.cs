using System.Globalization;
using System.Xml.Linq;

namespace PhoneBridge.Tests.App;

/// <summary>Contraste WCAG de los pares texto/fondo reales de cada tema (criterio 3 de INI-02: ≥ 4,5:1).</summary>
public class ThemeContrastTests
{
    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static Dictionary<string, (double r, double g, double b)> Load(string theme)
    {
        var path = Path.Combine(SourceFiles.AppDir, "Themes", theme + ".xaml");
        return XDocument.Load(path).Root!.Elements().ToDictionary(
            e => (string)e.Attribute(X + "Key")!,
            e =>
            {
                var hex = ((string)e.Attribute("Color")!).TrimStart('#');
                int Channel(int i) => int.Parse(hex.Substring(hex.Length - 6 + i * 2, 2), NumberStyles.HexNumber);
                return (Channel(0) / 255.0, Channel(1) / 255.0, Channel(2) / 255.0);
            });
    }

    private static double Luminance((double r, double g, double b) c)
    {
        static double L(double v) => v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        return 0.2126 * L(c.r) + 0.7152 * L(c.g) + 0.0722 * L(c.b);
    }

    internal static double Ratio((double, double, double) a, (double, double, double) b)
    {
        double la = Luminance(a), lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    // (texto, fondo, mínimo): 4,5 para texto; 3 para bordes de controles e iconos que significan algo.
    private static readonly (string fg, string bg, double min)[] Pairs =
    {
        ("TextBrush", "AppBgBrush", 4.5), ("TextBrush", "SurfaceBrush", 4.5), ("TextBrush", "SoonBgBrush", 4.5),
        ("TextSecondaryBrush", "AppBgBrush", 4.5), ("TextSecondaryBrush", "SurfaceBrush", 4.5), ("TextSecondaryBrush", "SoonBgBrush", 4.5),
        ("AccentTextBrush", "SurfaceBrush", 4.5), ("AccentTextBrush", "AppBgBrush", 4.5),
        ("AccentTextBrush", "NavSelectedBgBrush", 4.5), ("AccentTextBrush", "IconBgBrush", 3.0),
        ("OnAccentBrush", "AccentBrush", 4.5), ("OnAccentBrush", "AccentHoverBrush", 4.5), ("OnAccentBrush", "AccentPressedBrush", 4.5),
        ("OkTextBrush", "SurfaceBrush", 4.5), ("ErrorTextBrush", "SurfaceBrush", 4.5),
        ("TextBrush", "HoverBrush", 4.5), ("TextBrush", "PressedBrush", 4.5), ("TextBrush", "NavHoverBgBrush", 4.5),
        ("ControlBorderBrush", "SurfaceBrush", 3.0), ("FocusBrush", "SurfaceBrush", 3.0), ("FocusBrush", "AppBgBrush", 3.0),
        ("SoonBorderBrush", "AppBgBrush", 3.0), ("OnCloseHoverBrush", "CloseHoverBrush", 4.5),
    };

    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void EveryTextPairMeetsItsMinimumContrast(string theme)
    {
        var colors = Load(theme);
        var failures = Pairs
            .Select(p => (p, ratio: Ratio(colors[p.fg], colors[p.bg])))
            .Where(x => x.ratio < x.p.min)
            .Select(x => $"{theme}: {x.p.fg} sobre {x.p.bg} = {x.ratio:F2} (mínimo {x.p.min})")
            .ToList();
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }

    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void EveryBrushUsedByTheViewsExistsInTheTheme(string theme)
    {
        var colors = Load(theme);
        var used = Directory.EnumerateFiles(SourceFiles.AppDir, "*.xaml", SearchOption.AllDirectories)
            .Where(f => !f.Contains("Themes") && !f.Contains(Path.Combine("Localization", "Strings")))
            .SelectMany(f => System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(f), @"DynamicResource\s+(\w+Brush)\b"))
            .Select(m => m.Groups[1].Value).Distinct();
        Assert.Empty(used.Where(k => !colors.ContainsKey(k)));
    }

    // El alto contraste usa colores del sistema (no se pueden medir aquí), pero no puede faltarle ninguna clave.
    [Fact]
    public void HighContrastDefinesTheSameKeysAsTheOtherThemes()
    {
        static string[] Keys(string theme) => XDocument.Load(Path.Combine(SourceFiles.AppDir, "Themes", theme + ".xaml"))
            .Root!.Elements().Select(e => (string)e.Attribute(X + "Key")!).OrderBy(k => k).ToArray();
        Assert.Equal(Keys("Light"), Keys("HighContrast"));
        Assert.Equal(Keys("Dark"), Keys("HighContrast"));
    }

    // Control negativo: la métrica reconoce un contraste conocido y detecta uno flojo.
    [Fact]
    public void TheMetricMatchesKnownValuesAndDetectsAWeakPair()
    {
        Assert.Equal(21.0, Ratio((0, 0, 0), (1, 1, 1)), 2);
        Assert.True(Ratio((0x77 / 255.0, 0x77 / 255.0, 0x77 / 255.0), (1, 1, 1)) < 4.5);
    }
}
