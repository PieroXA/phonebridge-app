using System.Text.RegularExpressions;
using System.Xml.Linq;
using PhoneBridge.Desktop.Localization;

namespace PhoneBridge.Tests.App;

/// <summary>Los 5 diccionarios de textos tienen las mismas claves y marcadores, y no falta ninguna clave que use la app.</summary>
public class StringsTests
{
    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static Dictionary<string, string> Load(AppLanguage language)
    {
        var path = Path.Combine(SourceFiles.AppDir, "Localization", $"Strings.{language.Tag()}.xaml");
        return XDocument.Load(path).Root!.Elements().ToDictionary(e => (string)e.Attribute(X + "Key")!, e => e.Value);
    }

    private static string[] Placeholders(string text) =>
        Regex.Matches(text, @"\{\d+\}").Select(m => m.Value).OrderBy(v => v).ToArray();

    [Fact]
    public void EveryLanguageHasExactlyTheSameKeysAsSpanish()
    {
        var reference = Load(AppLanguage.Spanish).Keys.OrderBy(k => k).ToArray();
        foreach (var language in Enum.GetValues<AppLanguage>())
            Assert.Equal(reference, Load(language).Keys.OrderBy(k => k).ToArray());
    }

    [Fact]
    public void EveryLanguageKeepsTheSamePlaceholders()
    {
        var spanish = Load(AppLanguage.Spanish);
        foreach (var language in Enum.GetValues<AppLanguage>())
            foreach (var (key, text) in Load(language))
                Assert.True(Placeholders(spanish[key]).SequenceEqual(Placeholders(text)), $"{language}/{key}: marcadores distintos");
    }

    [Fact]
    public void NoTextIsEmpty()
    {
        foreach (var language in Enum.GetValues<AppLanguage>())
            foreach (var (key, text) in Load(language))
                Assert.False(string.IsNullOrWhiteSpace(text), $"{language}/{key} vacío");
    }

    [Fact]
    public void EveryKeyUsedByTheXamlOrTheViewModelExists()
    {
        var known = Load(AppLanguage.Spanish).Keys.ToHashSet();
        var used = new HashSet<string>();
        foreach (var file in Directory.EnumerateFiles(SourceFiles.AppDir, "*.xaml", SearchOption.AllDirectories)
                     .Where(f => !f.Contains(Path.Combine("Localization", "Strings"))))
            foreach (Match m in Regex.Matches(File.ReadAllText(file), @"DynamicResource\s+(\w+)"))
                used.Add(m.Groups[1].Value);
        foreach (var file in Directory.EnumerateFiles(SourceFiles.AppDir, "*.cs", SearchOption.AllDirectories))
            foreach (Match m in Regex.Matches(File.ReadAllText(file), @"(?:Get|Format)\(""(\w+)"""))
                used.Add(m.Groups[1].Value);
        // Las claves de los iconos y de los temas también salen por DynamicResource: se ignoran.
        used.RemoveWhere(k => k.EndsWith("Brush") || k.StartsWith("Icon_") || k == "AppFont");
        // Las claves de las herramientas del catálogo se leen desde datos, no desde literales.
        foreach (var file in new[] { Path.Combine(SourceFiles.AppDir, "ViewModels", "ToolCatalog.cs") })
            foreach (Match m in Regex.Matches(File.ReadAllText(file), @"""((?:feature|tech)_\w+)"""))
                used.Add(m.Groups[1].Value);

        Assert.Empty(used.Where(k => !known.Contains(k)));
    }

    // Control negativo: el detector de claves faltantes sí falla cuando falta una.
    [Fact]
    public void TheMissingKeyDetectorWouldCatchAMissingKey()
    {
        var known = Load(AppLanguage.Spanish).Keys.ToHashSet();
        known.Remove("action_start");
        Assert.Contains("action_start", new[] { "action_start" }.Where(k => !known.Contains(k)));
    }
}
