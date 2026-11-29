using System.Security.Cryptography;
using System.Text;

namespace Sukun.Core.Integrations;

/// <summary>
/// A stored calendar subscription (the Windows replacement for macOS Internet Accounts). The
/// <see cref="ETag"/>/<see cref="LastModified"/> pair drives conditional GETs so a refresh of an
/// unchanged feed costs a single 304.
/// </summary>
public sealed class IcsSubscriptionPreference
{
    /// <summary>Stable per-subscription identifier; generated deterministically from the URL when absent.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>User-facing name (for example "Work calendar").</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary><c>webcal://</c>, <c>https://</c>, <c>http://</c>, <c>file://</c> or a local file path.</summary>
    public string Url { get; set; } = string.Empty;

    /// <summary>Whether this subscription participates in calendar aggregation.</summary>
    public bool IsEnabled { get; set; } = true;

    /// <summary>Last successful refresh (UTC), or null when never refreshed.</summary>
    public DateTime? LastFetchedUtc { get; set; }

    /// <summary>ETag returned by the last refresh (<c>If-None-Match</c> on the next request).</summary>
    public string? ETag { get; set; }

    /// <summary>Last-Modified returned by the last refresh (<c>If-Modified-Since</c> on the next request).</summary>
    public string? LastModified { get; set; }

    /// <summary>Last refresh error, cleared on success. Never contains credentials.</summary>
    public string? LastError { get; set; }

    /// <summary>True when the subscription is enabled and has a URL.</summary>
    public bool IsUsable => IsEnabled && !string.IsNullOrWhiteSpace(Url);

    /// <summary>Name to show in the UI, falling back to the feed's host/file name.</summary>
    public string DisplayName
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(Name)) return Name.Trim();
            if (TryDescribeUrl(Url) is { Length: > 0 } described) return described;
            return "Calendar subscription";
        }
    }

    /// <summary>Sanitized, deterministic key used for cache file names and event ids.</summary>
    public string StableKey
    {
        get
        {
            var trimmedId = (Id ?? string.Empty).Trim();
            if (trimmedId.Length > 0) return Sanitize(trimmedId);
            return ShortHash(Url);
        }
    }

    /// <summary>Trims values and assigns a deterministic <see cref="Id"/> when one is missing.</summary>
    public void Normalize()
    {
        Name = (Name ?? string.Empty).Trim();
        Url = (Url ?? string.Empty).Trim();
        Id = (Id ?? string.Empty).Trim();
        if (Id.Length == 0) Id = ShortHash(Url);
        LastFetchedUtc = NormalizeUtc(LastFetchedUtc);
        ETag = string.IsNullOrWhiteSpace(ETag) ? null : ETag.Trim();
        LastModified = string.IsNullOrWhiteSpace(LastModified) ? null : LastModified.Trim();
        LastError = string.IsNullOrWhiteSpace(LastError) ? null : LastError.Trim();
    }

    /// <summary>Copies the subscription (safe to hand to a background refresh).</summary>
    public IcsSubscriptionPreference Clone() => new()
    {
        Id = Id,
        Name = Name,
        Url = Url,
        IsEnabled = IsEnabled,
        LastFetchedUtc = LastFetchedUtc,
        ETag = ETag,
        LastModified = LastModified,
        LastError = LastError,
    };

    /// <summary>Normalizes a stored timestamp to UTC (also used by callers restoring JSON state).</summary>
    public static DateTime? NormalizeUtc(DateTime? value) => value?.Kind switch
    {
        null => null,
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.Value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value.Value, DateTimeKind.Utc),
    };

    /// <summary>Short, stable hash of a value (16 hex chars) used for ids and cache file names.</summary>
    public static string ShortHash(string? value)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(value ?? string.Empty));
        return Convert.ToHexString(hash, 0, 8).ToLowerInvariant();
    }

    /// <summary>Keeps only characters that are safe inside a file name or an event id.</summary>
    public static string Sanitize(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var c in value)
        {
            builder.Append(char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_');
        }

        return builder.ToString();
    }

    private static string? TryDescribeUrl(string? url)
    {
        var trimmed = (url ?? string.Empty).Trim();
        if (trimmed.Length == 0) return null;

        if (Uri.TryCreate(trimmed.Replace("webcal://", "https://", StringComparison.OrdinalIgnoreCase), UriKind.Absolute, out var uri) &&
            !string.IsNullOrEmpty(uri.Host) &&
            uri.Host != "localhost")
        {
            return uri.Host;
        }

        try
        {
            var name = Path.GetFileNameWithoutExtension(trimmed);
            return string.IsNullOrWhiteSpace(name) ? null : name;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}

/// <summary>
/// Persisted Microsoft 365 connection metadata (never tokens — those live in the DPAPI token store).
/// </summary>
public sealed class MicrosoftGraphConnectionState
{
    /// <summary>True when a token bundle exists and the last refresh succeeded.</summary>
    public bool IsConnected { get; set; }

    /// <summary>Display name of the connected account, when known.</summary>
    public string? AccountDisplayName { get; set; }

    /// <summary>Email/UPN of the connected account, when known.</summary>
    public string? AccountEmail { get; set; }

    /// <summary>When the account was connected (UTC).</summary>
    public DateTime? ConnectedAtUtc { get; set; }

    /// <summary>Last successful Graph calendar sync (UTC).</summary>
    public DateTime? LastSyncedUtc { get; set; }

    /// <summary>Last sync error, cleared on success. Never contains tokens.</summary>
    public string? LastError { get; set; }

    /// <summary>Tenant used for the connection (<c>common</c> by default).</summary>
    public string TenantId { get; set; } = MicrosoftGraphAuth.CommonTenant;

    /// <summary>Client id used for the connection (public client, no secret).</summary>
    public string ClientId { get; set; } = string.Empty;

    /// <summary>Marks the connection as established for an account.</summary>
    public void MarkConnected(string? displayName, string? email, DateTime? connectedAtUtc = null)
    {
        IsConnected = true;
        AccountDisplayName = string.IsNullOrWhiteSpace(displayName) ? AccountDisplayName : displayName.Trim();
        AccountEmail = string.IsNullOrWhiteSpace(email) ? AccountEmail : email.Trim();
        ConnectedAtUtc = IcsSubscriptionPreference.NormalizeUtc(connectedAtUtc ?? DateTime.UtcNow);
        LastError = null;
    }

    /// <summary>Marks the connection as signed out and clears account metadata.</summary>
    public void MarkSignedOut()
    {
        IsConnected = false;
        AccountDisplayName = null;
        AccountEmail = null;
        ConnectedAtUtc = null;
        LastSyncedUtc = null;
        LastError = null;
    }

    /// <summary>Records a sync failure.</summary>
    public void MarkSyncFailed(string? message)
    {
        LastError = string.IsNullOrWhiteSpace(message) ? null : message.Trim();
    }

    /// <summary>Records a successful sync instant.</summary>
    public void MarkSynced(DateTime? syncedAtUtc = null)
    {
        LastSyncedUtc = IcsSubscriptionPreference.NormalizeUtc(syncedAtUtc ?? DateTime.UtcNow);
        LastError = null;
    }

    /// <summary>Trims and normalizes stored values.</summary>
    public void Normalize()
    {
        AccountDisplayName = string.IsNullOrWhiteSpace(AccountDisplayName) ? null : AccountDisplayName.Trim();
        AccountEmail = string.IsNullOrWhiteSpace(AccountEmail) ? null : AccountEmail.Trim();
        TenantId = MicrosoftGraphAuth.NormalizeTenant(TenantId);
        ClientId = (ClientId ?? string.Empty).Trim();
        ConnectedAtUtc = IcsSubscriptionPreference.NormalizeUtc(ConnectedAtUtc);
        LastSyncedUtc = IcsSubscriptionPreference.NormalizeUtc(LastSyncedUtc);
        LastError = string.IsNullOrWhiteSpace(LastError) ? null : LastError.Trim();
    }

    /// <summary>Copies the connection state.</summary>
    public MicrosoftGraphConnectionState Clone() => new()
    {
        IsConnected = IsConnected,
        AccountDisplayName = AccountDisplayName,
        AccountEmail = AccountEmail,
        ConnectedAtUtc = ConnectedAtUtc,
        LastSyncedUtc = LastSyncedUtc,
        LastError = LastError,
        TenantId = TenantId,
        ClientId = ClientId,
    };
}

/// <summary>
/// Persisted integration settings that are not part of <see cref="ErgonomicPreferences"/>: the ICS
/// subscription list (the Windows calendar bridge) and the Microsoft 365 connection metadata.
/// </summary>
public sealed class IntegrationPreferences
{
    /// <summary>Stored ICS/ICS-over-HTTP calendar subscriptions.</summary>
    public List<IcsSubscriptionPreference> IcsSubscriptions { get; set; } = new();

    /// <summary>Microsoft 365 connection metadata (tokens are stored separately, DPAPI-encrypted).</summary>
    public MicrosoftGraphConnectionState MicrosoftGraph { get; set; } = new();

    /// <summary>Minimum minutes between automatic ICS refreshes (default 30).</summary>
    public int IcsRefreshMinutes { get; set; } = 30;

    /// <summary>True when at least one usable subscription exists.</summary>
    public bool HasUsableSubscriptions => EnabledSubscriptions.Any();

    /// <summary>Subscriptions that are enabled, configured and therefore fetched.</summary>
    public IEnumerable<IcsSubscriptionPreference> EnabledSubscriptions =>
        IcsSubscriptions.Where(static subscription => subscription is { IsEnabled: true } &&
                                                      !string.IsNullOrWhiteSpace(subscription.Url));

    /// <summary>Finds a subscription by URL (case-insensitive, trimmed), or null.</summary>
    public IcsSubscriptionPreference? FindByUrl(string? url)
    {
        var trimmed = (url ?? string.Empty).Trim();
        if (trimmed.Length == 0) return null;
        return IcsSubscriptions.FirstOrDefault(subscription =>
            string.Equals((subscription.Url ?? string.Empty).Trim(), trimmed, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Adds a subscription; rejects duplicates by URL. Returns the stored instance, or null when the URL
    /// was empty or already present.
    /// </summary>
    public IcsSubscriptionPreference? AddSubscription(string name, string url, bool isEnabled = true)
    {
        var trimmedUrl = (url ?? string.Empty).Trim();
        if (trimmedUrl.Length == 0) return null;
        if (FindByUrl(trimmedUrl) is not null) return null;

        var subscription = new IcsSubscriptionPreference
        {
            Name = (name ?? string.Empty).Trim(),
            Url = trimmedUrl,
            IsEnabled = isEnabled,
        };
        subscription.Normalize();
        IcsSubscriptions.Add(subscription);
        return subscription;
    }

    /// <summary>Removes a subscription by <see cref="IcsSubscriptionPreference.Id"/>.</summary>
    public bool RemoveSubscription(string id)
    {
        var trimmed = (id ?? string.Empty).Trim();
        if (trimmed.Length == 0) return false;
        return IcsSubscriptions.RemoveAll(subscription =>
            string.Equals((subscription.Id ?? string.Empty).Trim(), trimmed, StringComparison.OrdinalIgnoreCase)) > 0;
    }

    /// <summary>Trims values, drops malformed entries and de-duplicates subscriptions by URL.</summary>
    public void Normalize()
    {
        IcsSubscriptions ??= new List<IcsSubscriptionPreference>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var deduped = new List<IcsSubscriptionPreference>(IcsSubscriptions.Count);

        foreach (var subscription in IcsSubscriptions)
        {
            if (subscription is null) continue;
            subscription.Normalize();
            if (subscription.Url.Length == 0) continue;
            if (!seen.Add(subscription.Url)) continue;
            deduped.Add(subscription);
        }

        IcsSubscriptions = deduped;
        MicrosoftGraph ??= new MicrosoftGraphConnectionState();
        MicrosoftGraph.Normalize();
        IcsRefreshMinutes = Math.Clamp(IcsRefreshMinutes, 5, 240);
    }
}
