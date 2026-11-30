using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using Sukun.Core.Updates;

namespace Sukun.App.Services;

/// <summary>
/// Windows GitHub Releases updater. Downloads the self-contained setup executable and verifies
/// its SHA-256 before handing it to the existing per-user installer.
/// </summary>
public sealed class WindowsUpdateService
{
    private const string Owner = "kolesar";
    private const string Repository = "sukun-win";
    private readonly HttpClient _http;
    private readonly bool _ownsHttpClient;

    public WindowsUpdateService(HttpClient? httpClient = null)
    {
        _http = httpClient ?? new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        _ownsHttpClient = httpClient is null;
        if (_http.DefaultRequestHeaders.UserAgent.Count == 0)
        {
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("Sukun-Windows-Updater");
        }
    }

    public SemanticVersion CurrentVersion
    {
        get
        {
            var version = Assembly.GetEntryAssembly()?.GetName().Version;
            if (version is null) return new SemanticVersion(1, 0, 0);
            return new SemanticVersion(version.Major, version.Minor, Math.Max(0, version.Build));
        }
    }

    public string ReleasesPageUrl => $"https://github.com/{Owner}/{Repository}/releases";
    public string ManifestUrl => $"https://github.com/{Owner}/{Repository}/releases/latest/download/latest.json";

    public async Task<UpdateCheckResult> CheckAsync(CancellationToken cancellationToken = default)
    {
        var current = CurrentVersion;
        var manifest = await TryGetManifestAsync(cancellationToken).ConfigureAwait(false);
        if (manifest is not null)
        {
            var parsed = SemanticVersion.TryParse(manifest.Version);
            if (parsed is not null && parsed.IsNewerThan(current)
                && IsTrustedDownloadUrl(manifest.DownloadUrl))
            {
                return UpdateCheckResult.Available(current, new AvailableUpdate(
                    parsed,
                    manifest.Version.StartsWith('v') ? manifest.Version : $"v{parsed}",
                    manifest.ReleaseNotes,
                    string.IsNullOrWhiteSpace(manifest.ReleaseUrl)
                        ? $"{ReleasesPageUrl}/tag/v{parsed}"
                        : manifest.ReleaseUrl,
                    manifest.DownloadUrl,
                    NormalizeDigest(manifest.Sha256),
                    manifest.FileSizeBytes));
            }
            if (parsed is not null && !parsed.IsNewerThan(current)) return UpdateCheckResult.UpToDate(current);
        }

        return await TryGetReleaseApiAsync(current, cancellationToken).ConfigureAwait(false);
    }

    public async Task<string> DownloadAsync(AvailableUpdate update, IProgress<double>? progress, CancellationToken cancellationToken = default)
    {
        if (!IsTrustedDownloadUrl(update.DownloadUrl))
        {
            throw new InvalidOperationException("The update download is not hosted on GitHub.");
        }

        var directory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Sukun", "updates");
        Directory.CreateDirectory(directory);
        var target = Path.Combine(directory, $"SukunSetup-{update.Version}.exe");
        var temporary = target + ".download";

        using var response = await _http.GetAsync(update.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength ?? update.FileSizeBytes ?? 0;
        await using (var input = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
        await using (var output = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None, 128 * 1024, true))
        {
            var buffer = new byte[128 * 1024];
            long readTotal = 0;
            int read;
            while ((read = await input.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
            {
                await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                readTotal += read;
                if (total > 0) progress?.Report(Math.Clamp(readTotal / (double)total, 0, 1));
            }
        }

        var actualSize = new FileInfo(temporary).Length;
        if (update.FileSizeBytes is long expectedSize && actualSize != expectedSize)
        {
            File.Delete(temporary);
            throw new InvalidOperationException($"Update size mismatch: expected {expectedSize}, got {actualSize}.");
        }

        if (!string.IsNullOrWhiteSpace(update.Sha256))
        {
            var actual = await ComputeSha256Async(temporary, cancellationToken).ConfigureAwait(false);
            if (!string.Equals(actual, NormalizeDigest(update.Sha256), StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(temporary);
                throw new InvalidOperationException("The update failed SHA-256 verification.");
            }
        }

        File.Move(temporary, target, overwrite: true);
        return target;
    }

    public static Process LaunchInstaller(string path)
    {
        var start = new ProcessStartInfo
        {
            FileName = path,
            Arguments = "--silent --no-launch",
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(path) ?? string.Empty,
        };
        return Process.Start(start) ?? throw new InvalidOperationException("Could not start the Sukun installer.");
    }

    public static void OpenUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !IsTrustedHost(uri.Host))
        {
            throw new InvalidOperationException("Only trusted GitHub HTTPS links can be opened.");
        }
        Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
    }

    public void Dispose()
    {
        if (_ownsHttpClient) _http.Dispose();
    }

    private async Task<UpdateManifest?> TryGetManifestAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var response = await _http.GetAsync(ManifestUrl, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return null;
            var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return JsonSerializer.Deserialize<UpdateManifest>(json, JsonOptions);
        }
        catch (HttpRequestException)
        {
            return null;
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    private async Task<UpdateCheckResult> TryGetReleaseApiAsync(SemanticVersion current, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await _http.GetAsync(
                $"https://api.github.com/repos/{Owner}/{Repository}/releases/latest",
                cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return UpdateCheckResult.UpToDate(current);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
            var root = document.RootElement;
            var tag = root.TryGetProperty("tag_name", out var tagElement) ? tagElement.GetString() ?? string.Empty : string.Empty;
            var version = SemanticVersion.TryParse(tag);
            if (version is null || !version.IsNewerThan(current)) return UpdateCheckResult.UpToDate(current);

            var releaseUrl = root.TryGetProperty("html_url", out var urlElement)
                ? urlElement.GetString() ?? $"{ReleasesPageUrl}/tag/{tag}"
                : $"{ReleasesPageUrl}/tag/{tag}";
            var notes = root.TryGetProperty("body", out var bodyElement) ? bodyElement.GetString() ?? string.Empty : string.Empty;

            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    var name = asset.TryGetProperty("name", out var n) ? n.GetString() : null;
                    if (!string.Equals(name, "SukunSetup.exe", StringComparison.OrdinalIgnoreCase)) continue;
                    var downloadUrl = asset.TryGetProperty("browser_download_url", out var d) ? d.GetString() : null;
                    if (string.IsNullOrWhiteSpace(downloadUrl) || !IsTrustedDownloadUrl(downloadUrl)) continue;
                    var size = asset.TryGetProperty("size", out var s) && s.TryGetInt64(out var bytes) ? bytes : (long?)null;
                    var digest = asset.TryGetProperty("digest", out var dg) ? dg.GetString() : null;
                    return UpdateCheckResult.Available(current, new AvailableUpdate(
                        version,
                        tag,
                        notes,
                        releaseUrl,
                        downloadUrl,
                        NormalizeDigest(digest),
                        size));
                }
            }
        }
        catch (HttpRequestException)
        {
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
        }

        return UpdateCheckResult.UpToDate(current);
    }

    private static async Task<string> ComputeSha256Async(string path, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, true);
        using var hash = SHA256.Create();
        var digest = await hash.ComputeHashAsync(stream, cancellationToken).ConfigureAwait(false);
        return Convert.ToHexString(digest).ToLowerInvariant();
    }

    private static string? NormalizeDigest(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var value = raw.Trim();
        if (value.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) value = value[7..];
        value = value.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? value;
        return value.Length == 64 && value.All(Uri.IsHexDigit) ? value.ToLowerInvariant() : null;
    }

    private static bool IsTrustedDownloadUrl(string? raw)
    {
        return Uri.TryCreate(raw, UriKind.Absolute, out var uri)
               && uri.Scheme == Uri.UriSchemeHttps
               && IsTrustedHost(uri.Host);
    }

    private static bool IsTrustedHost(string host) =>
        host.Equals("github.com", StringComparison.OrdinalIgnoreCase)
        || host.Equals("objects.githubusercontent.com", StringComparison.OrdinalIgnoreCase)
        || host.Equals("release-assets.githubusercontent.com", StringComparison.OrdinalIgnoreCase)
        || host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };
}
