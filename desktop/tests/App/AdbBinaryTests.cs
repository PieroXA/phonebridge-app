using System.Security.Cryptography;

namespace PhoneBridge.Tests.App;

/// <summary>El adb de Google que se incluye en la app es un binario de terceros: su origen y huella deben estar documentados.</summary>
public class AdbBinaryTests
{
    private static readonly string Desktop = Path.GetFullPath(Path.Combine(SourceFiles.AppDir, "..", ".."));
    private static readonly string AdbDir = Path.Combine(Desktop, "third_party", "adb");
    private static readonly string LicenseDoc = Path.GetFullPath(Path.Combine(Desktop, "..", "docs", "licenses", "adb-platform-tools.md"));

    public static IEnumerable<object[]> Files() => new[]
    {
        new object[] { "adb.exe", "BAE5CE98846B19CAA74A34900850CAA8B21D01976932B2AD83BAEB5DE5651AEE" },
        new object[] { "AdbWinApi.dll", "ED20ABFB8B423029A2278D3947C1A1235774AFD1B0E0E08405591E6F1D237A49" },
        new object[] { "AdbWinUsbApi.dll", "AC658211AC7991CE581F4F2EFFF86358ABDCA8EB1BC0F38D7686CBF4215F7C1F" },
    };

    [Theory]
    [MemberData(nameof(Files))]
    public void TheBundledFileMatchesTheDocumentedHash(string name, string sha256)
    {
        var path = Path.Combine(AdbDir, name);
        Assert.True(File.Exists(path), "Falta " + path);
        Assert.Equal(sha256, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))));
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void TheLicenseDocListsTheSameHash(string name, string sha256)
    {
        var doc = File.ReadAllText(LicenseDoc);
        Assert.Contains(name, doc);
        Assert.Contains(sha256, doc, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheNoticeFileTravelsWithTheBinary()
    {
        Assert.True(File.Exists(Path.Combine(AdbDir, "NOTICE.txt")));
    }

    [Fact]
    public void TheAppProjectCopiesTheAdbFolderNextToTheExecutable()
    {
        var csproj = File.ReadAllText(Path.Combine(SourceFiles.AppDir, "PhoneBridge.Desktop.csproj"));
        Assert.Contains(@"third_party\adb\*", csproj);
        Assert.Contains(@"adb\%(Filename)%(Extension)", csproj);
    }
}
