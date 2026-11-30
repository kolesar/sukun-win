using System.Globalization;
using System.Text.Json.Serialization;

namespace Sukun.Core.Updates;

/// <summary>Small semantic version parser for GitHub release tags. Prerelease suffixes are ignored for ordering.</summary>
public sealed class SemanticVersion : IComparable<SemanticVersion>
{
    public int Major { get; }
    public int Minor { get; }
    public int Patch { get; }

    public SemanticVersion(int major, int minor, int patch)
    {
        Major = Math.Max(0, major);
        Minor = Math.Max(0, minor);
        Patch = Math.Max(0, patch);
    }

    public static SemanticVersion? TryParse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        if (trimmed.StartsWith('v') || trimmed.StartsWith('V')) trimmed = trimmed[1..];
        var core = trimmed.Split('-', '+')[0];
        var parts = core.Split('.');
        if (parts.Length < 1) return null;
        if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var major)) return null;
        var minor = 0;
        var patch = 0;
        if (parts.Length > 1 && !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out minor)) return null;
        if (parts.Length > 2 && !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out patch)) return null;
        return new SemanticVersion(major, minor, patch);
    }

    public int CompareTo(SemanticVersion? other)
    {
        if (other is null) return 1;
        var major = Major.CompareTo(other.Major);
        if (major != 0) return major;
        var minor = Minor.CompareTo(other.Minor);
        return minor != 0 ? minor : Patch.CompareTo(other.Patch);
    }

    public bool IsNewerThan(SemanticVersion other) => CompareTo(other) > 0;
    public override string ToString() => $"{Major}.{Minor}.{Patch}";
}

/// <summary>Static manifest uploaded as a GitHub release asset (latest.json).</summary>
public sealed class UpdateManifest
{
    [JsonPropertyName("version")] public string Version { get; set; } = string.Empty;
    [JsonPropertyName("build")] public int? Build { get; set; }
    [JsonPropertyName("publishedAt")] public DateTimeOffset? PublishedAt { get; set; }
    [JsonPropertyName("releaseNotes")] public string ReleaseNotes { get; set; } = string.Empty;
    [JsonPropertyName("releaseURL")] public string ReleaseUrl { get; set; } = string.Empty;
    [JsonPropertyName("downloadURL")] public string DownloadUrl { get; set; } = string.Empty;
    [JsonPropertyName("sha256")] public string? Sha256 { get; set; }
    [JsonPropertyName("fileSizeBytes")] public long? FileSizeBytes { get; set; }
}

/// <summary>Normalized update information ready to present in About.</summary>
public sealed record AvailableUpdate(
    SemanticVersion Version,
    string TagName,
    string ReleaseNotes,
    string ReleaseUrl,
    string DownloadUrl,
    string? Sha256,
    long? FileSizeBytes)
{
    public string DisplayVersion => $"v{Version}";
}

public sealed record UpdateCheckResult(bool IsUpdateAvailable, SemanticVersion CurrentVersion, AvailableUpdate? Update)
{
    public static UpdateCheckResult UpToDate(SemanticVersion current) => new(false, current, null);
    public static UpdateCheckResult Available(SemanticVersion current, AvailableUpdate update) => new(true, current, update);
}
