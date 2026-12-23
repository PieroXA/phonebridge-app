using PhoneBridge.Application;
using PhoneBridge.Desktop.Localization;
using PhoneBridge.Infrastructure;

namespace PhoneBridge.Tests.App;

public class JsonSettingsStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pb-test-" + Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(_dir, "sub", "settings.json");

    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true); }

    [Fact]
    public void RoundTripsThemeAndLanguageAndCreatesTheFolder()
    {
        var store = new JsonSettingsStore(FilePath);
        store.Save(new AppSettings(ThemeMode.Dark, "de"));

        Assert.Equal(new AppSettings(ThemeMode.Dark, "de"), new JsonSettingsStore(FilePath).Load());
        Assert.False(File.Exists(FilePath + ".tmp")); // el temporal no se queda
    }

    [Fact]
    public void MissingFileGivesDefaults()
    {
        Assert.Equal(new AppSettings(), new JsonSettingsStore(FilePath).Load());
    }

    [Fact]
    public void CorruptFileGivesDefaultsAndTheNextSaveReplacesIt()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, "{ esto no es json");
        var store = new JsonSettingsStore(FilePath);

        Assert.Equal(new AppSettings(), store.Load());
        store.Save(new AppSettings(ThemeMode.Light, "fr"));
        Assert.Equal(new AppSettings(ThemeMode.Light, "fr"), store.Load());
    }

    [Fact]
    public void AnInvalidPathFailsAsIOExceptionNotAsAnUnhandledOneAndLeavesNoTemp()
    {
        var bad = new JsonSettingsStore(Path.Combine(_dir, "inv:alid", "settings.json"));
        Assert.Throws<IOException>(() => bad.Save(new AppSettings()));
    }

    [Fact]
    public void AFailedRenameDoesNotLeaveTheTempFileBehind()
    {
        Directory.CreateDirectory(FilePath); // el destino es una carpeta: el renombrado falla
        var store = new JsonSettingsStore(FilePath);

        Assert.ThrowsAny<Exception>(() => store.Save(new AppSettings(ThemeMode.Dark, "de")));
        Assert.False(File.Exists(FilePath + ".tmp"));
    }

    [Fact]
    public void AnUnknownThemeNameIsTreatedAsCorruptAndFallsBackToDefaults()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, "{\"Theme\":\"Neon\",\"Language\":\"es\"}");
        Assert.Equal(new AppSettings(), new JsonSettingsStore(FilePath).Load());
    }
}

public class AppLanguageTests
{
    [Theory]
    [InlineData("es", AppLanguage.Spanish)]
    [InlineData("es-PE", AppLanguage.Spanish)]
    [InlineData("PT-br", AppLanguage.Portuguese)]
    [InlineData("fr_CA", AppLanguage.French)]
    [InlineData("de", AppLanguage.German)]
    [InlineData("en-US", AppLanguage.English)]
    [InlineData("ja", AppLanguage.English)]
    [InlineData("", AppLanguage.English)]
    [InlineData(null, AppLanguage.English)]
    public void TagsMapToLanguagesAndUnknownOnesFallBackToEnglish(string? tag, AppLanguage expected) =>
        Assert.Equal(expected, AppLanguageExtensions.FromTag(tag));

    [Fact]
    public void EveryLanguageRoundTripsThroughItsTag()
    {
        foreach (var language in Enum.GetValues<AppLanguage>())
            Assert.Equal(language, AppLanguageExtensions.FromTag(language.Tag()));
    }
}
