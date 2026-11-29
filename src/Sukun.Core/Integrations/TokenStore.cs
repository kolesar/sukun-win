using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Sukun.Core.Integrations;

/// <summary>
/// The persisted OAuth2 token bundle (the Windows port of Swift's Keychain-backed
/// <c>OAuthTokenBundle</c>). <see cref="ExpiresAt"/> is always an absolute UTC instant.
/// </summary>
public sealed record OAuthTokenBundle
{
    /// <summary>Bearer token used for Microsoft Graph calls.</summary>
    public string AccessToken { get; init; } = string.Empty;

    /// <summary>Refresh token, when the identity provider issued one (<c>offline_access</c>).</summary>
    public string? RefreshToken { get; init; }

    /// <summary>Absolute UTC expiry of <see cref="AccessToken"/>.</summary>
    public DateTime ExpiresAt { get; init; } = DateTime.UnixEpoch;

    /// <summary>Optional cached display name for the connected account.</summary>
    public string? AccountDisplayName { get; init; }

    /// <summary>Optional cached email for the connected account.</summary>
    public string? AccountEmail { get; init; }

    /// <summary>True when the access token expires within the 4-minute refresh skid.</summary>
    public bool NeedsRefresh => DateTime.UtcNow.AddSeconds(240) >= ExpiresAt;

    /// <summary>True when the access token has already expired.</summary>
    public bool IsExpired => DateTime.UtcNow >= ExpiresAt;

    /// <summary>True when the bundle carries a usable access token.</summary>
    public bool HasAccessToken => !string.IsNullOrWhiteSpace(AccessToken);

    /// <summary>
    /// Returns a copy with the refreshed token material while keeping the account metadata.
    /// </summary>
    public OAuthTokenBundle WithRefreshed(string accessToken, string? refreshToken, DateTime expiresAt) => this with
    {
        AccessToken = accessToken,
        RefreshToken = string.IsNullOrWhiteSpace(refreshToken) ? RefreshToken : refreshToken,
        ExpiresAt = expiresAt,
    };

    /// <summary>Forces <see cref="ExpiresAt"/> to be a UTC instant (schema-tolerant load helper).</summary>
    public OAuthTokenBundle NormalizeExpiry() => this with
    {
        ExpiresAt = ExpiresAt.Kind switch
        {
            DateTimeKind.Utc => ExpiresAt,
            DateTimeKind.Local => ExpiresAt.ToUniversalTime(),
            _ => DateTime.SpecifyKind(ExpiresAt, DateTimeKind.Utc),
        },
    };
}

/// <summary>Well-known token slot names. One slot per integration account.</summary>
public static class TokenSlots
{
    /// <summary>Microsoft 365 (Entra ID) OAuth token bundle.</summary>
    public const string Microsoft365 = "microsoft365";
}

/// <summary>
/// Storage abstraction for <see cref="OAuthTokenBundle"/> instances. Implementations must never throw
/// from <see cref="Load"/>, <see cref="Save"/> or <see cref="Clear"/>; disk/DPAPI failures degrade to
/// <c>null</c>/<c>false</c> so integrations can stay usable (the user is simply asked to sign in again).
/// </summary>
public interface ITokenStore
{
    /// <summary>Loads a bundle, or <c>null</c> when the slot is empty or unreadable.</summary>
    OAuthTokenBundle? Load(string slot);

    /// <summary>Persists a bundle, returning false when the write failed.</summary>
    bool Save(OAuthTokenBundle bundle, string slot);

    /// <summary>Deletes a bundle, returning false when the deletion failed (a missing slot is a success).</summary>
    bool Clear(string slot);

    /// <summary>True when a bundle is present for the slot.</summary>
    bool Contains(string slot);
}

/// <summary>Microsoft 365 conveniences over <see cref="ITokenStore"/>.</summary>
public static class TokenStoreExtensions
{
    /// <summary>Loads the Microsoft 365 token bundle.</summary>
    public static OAuthTokenBundle? LoadMicrosoft365(this ITokenStore store) =>
        (store ?? throw new ArgumentNullException(nameof(store))).Load(TokenSlots.Microsoft365);

    /// <summary>Persists the Microsoft 365 token bundle.</summary>
    public static bool SaveMicrosoft365(this ITokenStore store, OAuthTokenBundle bundle) =>
        (store ?? throw new ArgumentNullException(nameof(store))).Save(bundle, TokenSlots.Microsoft365);

    /// <summary>Deletes the Microsoft 365 token bundle.</summary>
    public static bool ClearMicrosoft365(this ITokenStore store) =>
        (store ?? throw new ArgumentNullException(nameof(store))).Clear(TokenSlots.Microsoft365);

    /// <summary>True when a Microsoft 365 token bundle exists.</summary>
    public static bool HasMicrosoft365(this ITokenStore store) =>
        (store ?? throw new ArgumentNullException(nameof(store))).Contains(TokenSlots.Microsoft365);
}

/// <summary>
/// DPAPI-backed token store: the bundle is JSON-serialised and encrypted with
/// <c>CryptProtectData</c> (current user scope, app-specific entropy, UI forbidden), then written
/// atomically to <c>%LOCALAPPDATA%\Sukun\tokens\{slot}.token</c>. Tokens are therefore unreadable by
/// other Windows users and by anyone copying the file to another machine.
/// </summary>
public sealed class DpapiTokenStore : ITokenStore
{
    private const string FileExtension = ".token";
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Sukun.OAuthTokenBundle.v1");

    private readonly string _directory;

    /// <summary>Creates a store rooted at <c>%LOCALAPPDATA%\Sukun\tokens</c> (or a custom directory for tests).</summary>
    public DpapiTokenStore(string? directory = null)
    {
        _directory = directory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Sukun",
            "tokens");
        TryCreateDirectory();
    }

    /// <summary>Absolute directory holding the encrypted bundles.</summary>
    public string DirectoryPath => _directory;

    /// <summary>True when DPAPI is available (always true on Windows).</summary>
    public static bool IsSupported => DpapiProtector.IsSupported;

    /// <summary>Absolute path of the encrypted file for a slot.</summary>
    public string FilePathFor(string slot) => Path.Combine(_directory, SanitizeSlot(slot) + FileExtension);

    /// <inheritdoc />
    public OAuthTokenBundle? Load(string slot)
    {
        if (!DpapiProtector.IsSupported) return null;

        var path = FilePathFor(slot);
        try
        {
            if (!File.Exists(path)) return null;
            var ciphertext = File.ReadAllBytes(path);
            if (ciphertext.Length == 0) return null;

            var plaintext = DpapiProtector.Unprotect(ciphertext, Entropy);
            if (plaintext is null || plaintext.Length == 0)
            {
                QuarantineUnreadableFile(path);
                return null;
            }

            var json = Encoding.UTF8.GetString(plaintext);
            var bundle = JsonSerializer.Deserialize<OAuthTokenBundle>(json, SukunJson.Options);
            if (bundle is null || string.IsNullOrWhiteSpace(bundle.AccessToken)) return null;
            return bundle.NormalizeExpiry();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException or JsonException or CryptographicException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public bool Save(OAuthTokenBundle bundle, string slot)
    {
        ArgumentNullException.ThrowIfNull(bundle);
        if (!DpapiProtector.IsSupported || string.IsNullOrWhiteSpace(bundle.AccessToken)) return false;

        try
        {
            TryCreateDirectory();
            var json = JsonSerializer.Serialize(bundle.NormalizeExpiry(), SukunJson.Options);
            var plaintext = Encoding.UTF8.GetBytes(json);
            var ciphertext = DpapiProtector.Protect(plaintext, Entropy);
            if (ciphertext is null || ciphertext.Length == 0) return false;

            var path = FilePathFor(slot);
            var tempPath = path + ".tmp";
            File.WriteAllBytes(tempPath, ciphertext);
            File.Move(tempPath, path, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException or CryptographicException or JsonException)
        {
            return false;
        }
    }

    /// <inheritdoc />
    public bool Clear(string slot)
    {
        try
        {
            var path = FilePathFor(slot);
            if (File.Exists(path)) File.Delete(path);
            var tempPath = path + ".tmp";
            if (File.Exists(tempPath)) File.Delete(tempPath);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            return false;
        }
    }

    /// <inheritdoc />
    public bool Contains(string slot)
    {
        try
        {
            return File.Exists(FilePathFor(slot));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            return false;
        }
    }

    private void TryCreateDirectory()
    {
        try
        {
            Directory.CreateDirectory(_directory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            // Created lazily on the next write attempt.
        }
    }

    private static void QuarantineUnreadableFile(string path)
    {
        try
        {
            var quarantine = path + ".unreadable-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss");
            File.Move(path, quarantine, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            // Best effort only: an unreadable bundle is treated as signed-out either way.
        }
    }

    private static string SanitizeSlot(string slot)
    {
        if (string.IsNullOrWhiteSpace(slot)) throw new ArgumentException("A token slot name is required.", nameof(slot));
        var builder = new StringBuilder(slot.Length);
        foreach (var c in slot.Trim())
        {
            builder.Append(char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_');
        }

        return builder.ToString();
    }
}

/// <summary>
/// Process-memory token store used by tests and by "do not persist" scenarios. Thread-safe; all
/// values are copied on the way in and out of the underlying dictionary.
/// </summary>
public sealed class InMemoryTokenStore : ITokenStore
{
    private readonly ConcurrentDictionary<string, OAuthTokenBundle> _bundles =
        new(StringComparer.OrdinalIgnoreCase);

    /// <inheritdoc />
    public OAuthTokenBundle? Load(string slot) =>
        _bundles.TryGetValue(slot ?? string.Empty, out var bundle) ? bundle : null;

    /// <inheritdoc />
    public bool Save(OAuthTokenBundle bundle, string slot)
    {
        ArgumentNullException.ThrowIfNull(bundle);
        if (string.IsNullOrWhiteSpace(slot)) return false;
        _bundles[slot] = bundle.NormalizeExpiry();
        return true;
    }

    /// <inheritdoc />
    public bool Clear(string slot) => _bundles.TryRemove(slot ?? string.Empty, out _);

    /// <inheritdoc />
    public bool Contains(string slot) => _bundles.ContainsKey(slot ?? string.Empty);
}

/// <summary>
/// Thin P/Invoke wrapper over Windows DPAPI (<c>CryptProtectData</c>/<c>CryptUnprotectData</c>).
/// <c>System.Security.Cryptography.ProtectedData</c> lives in a NuGet package, so Sukun calls crypt32
/// directly to stay dependency-free.
/// </summary>
internal static class DpapiProtector
{
    private const int CryptProtectUiForbidden = 0x1;
    private const string Description = "Sukun OAuth token bundle";

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int Size;
        public IntPtr Data;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(
        ref DataBlob dataIn,
        string? description,
        ref DataBlob optionalEntropy,
        IntPtr reserved,
        IntPtr promptStruct,
        int flags,
        out DataBlob dataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(
        ref DataBlob dataIn,
        IntPtr description,
        ref DataBlob optionalEntropy,
        IntPtr reserved,
        IntPtr promptStruct,
        int flags,
        out DataBlob dataOut);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LocalFree(IntPtr memory);

    internal static bool IsSupported => OperatingSystem.IsWindows();

    internal static byte[]? Protect(byte[] plaintext, byte[]? entropy)
    {
        if (!IsSupported || plaintext.Length == 0) return null;

        var input = CreateBlob(plaintext);
        var entropyBlob = entropy is { Length: > 0 } ? CreateBlob(entropy) : default;
        try
        {
            if (!CryptProtectData(
                    ref input,
                    Description,
                    ref entropyBlob,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    CryptProtectUiForbidden,
                    out var output))
            {
                return null;
            }

            try
            {
                return ReadBlob(output);
            }
            finally
            {
                if (output.Data != IntPtr.Zero) LocalFree(output.Data);
            }
        }
        finally
        {
            FreeBlob(ref input);
            FreeBlob(ref entropyBlob);
        }
    }

    internal static byte[]? Unprotect(byte[] ciphertext, byte[]? entropy)
    {
        if (!IsSupported || ciphertext.Length == 0) return null;

        var input = CreateBlob(ciphertext);
        var entropyBlob = entropy is { Length: > 0 } ? CreateBlob(entropy) : default;
        try
        {
            if (!CryptUnprotectData(
                    ref input,
                    IntPtr.Zero,
                    ref entropyBlob,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    CryptProtectUiForbidden,
                    out var output))
            {
                return null;
            }

            try
            {
                return ReadBlob(output);
            }
            finally
            {
                if (output.Data != IntPtr.Zero) LocalFree(output.Data);
            }
        }
        finally
        {
            FreeBlob(ref input);
            FreeBlob(ref entropyBlob);
        }
    }

    private static DataBlob CreateBlob(byte[] bytes)
    {
        var buffer = Marshal.AllocHGlobal(bytes.Length);
        Marshal.Copy(bytes, 0, buffer, bytes.Length);
        return new DataBlob { Size = bytes.Length, Data = buffer };
    }

    private static byte[] ReadBlob(DataBlob blob)
    {
        if (blob.Data == IntPtr.Zero || blob.Size <= 0) return Array.Empty<byte>();
        var bytes = new byte[blob.Size];
        Marshal.Copy(blob.Data, bytes, 0, blob.Size);
        return bytes;
    }

    private static void FreeBlob(ref DataBlob blob)
    {
        if (blob.Data == IntPtr.Zero) return;
        Marshal.FreeHGlobal(blob.Data);
        blob.Data = IntPtr.Zero;
        blob.Size = 0;
    }
}
