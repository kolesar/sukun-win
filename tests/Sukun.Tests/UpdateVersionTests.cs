using System.Text.Json;
using Sukun.Core.Updates;

namespace Sukun.Tests;

public static class UpdateVersionTests
{
    [Test]
    public static void Semantic_Versions_Parse_And_Compare()
    {
        var current = SemanticVersion.TryParse("1.1.0");
        var newer = SemanticVersion.TryParse("v1.2.0");
        Assert.NotNull(current);
        Assert.NotNull(newer);
        Assert.True(newer!.IsNewerThan(current!));
        Assert.False(current!.IsNewerThan(newer));
        Assert.Equal("1.2.0", newer.ToString());
    }

    [Test]
    public static void Prerelease_Suffix_Does_Not_Hide_The_Release()
    {
        var version = SemanticVersion.TryParse("v1.3.0-beta.2");
        Assert.NotNull(version);
        Assert.Equal(1, version!.Major);
        Assert.Equal(3, version.Minor);
        Assert.Equal(0, version.Patch);
    }

    [Test]
    public static void Latest_Manifest_Deserializes()
    {
        const string json = """
        {
          "version": "1.1.0",
          "releaseNotes": "Work rhythm",
          "releaseURL": "https://github.com/kolesar/sukun-win/releases/tag/v1.1.0",
          "downloadURL": "https://github.com/kolesar/sukun-win/releases/download/v1.1.0/SukunSetup.exe",
          "sha256": "2a370d2af4fc1be188d9f0327d97a6ff1f15eabadd9da8050b5b672955983c95",
          "fileSizeBytes": 72008192
        }
        """;
        var manifest = JsonSerializer.Deserialize<UpdateManifest>(json);
        Assert.NotNull(manifest);
        Assert.Equal("1.1.0", manifest!.Version);
        Assert.Equal(72008192, manifest.FileSizeBytes!.Value);
        Assert.Contains(manifest.DownloadUrl, "SukunSetup.exe");
    }
}
