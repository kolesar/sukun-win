namespace Sukun.Core.Integrations;

/// <summary>Stable Microsoft sign-in failure kinds, mirroring the macOS <c>MicrosoftAuthError</c> cases.</summary>
public enum MicrosoftAuthErrorCode
{
    /// <summary>No Entra (Azure AD) application/client id is configured.</summary>
    MissingClientId,
    /// <summary>The Microsoft authorize or token endpoint could not be built.</summary>
    InvalidUrl,
    /// <summary>The user closed the sign-in window (or it timed out).</summary>
    UserCancelled,
    /// <summary>The CSRF state returned by Microsoft did not match the request.</summary>
    InvalidState,
    /// <summary>Microsoft did not return an authorization code.</summary>
    MissingAuthCode,
    /// <summary>The token endpoint rejected the code/refresh request.</summary>
    TokenExchangeFailed,
}

/// <summary>The Microsoft 365 sign-in failure surfaced by <see cref="MicrosoftGraphAuth"/>.</summary>
public sealed class MicrosoftAuthException : Exception
{
    /// <summary>Stable failure kind for UI branching.</summary>
    public MicrosoftAuthErrorCode Code { get; }

    public MicrosoftAuthException(MicrosoftAuthErrorCode code, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        Code = code;
    }

    /// <summary>Human-readable default text for a failure kind (matches the macOS wording).</summary>
    public static string DefaultMessage(MicrosoftAuthErrorCode code) => code switch
    {
        MicrosoftAuthErrorCode.MissingClientId =>
            "No Entra application (client) ID is configured. Add one in Advanced, or subscribe to a calendar with an ICS link.",
        MicrosoftAuthErrorCode.InvalidUrl => "Could not build the Microsoft sign-in URL.",
        MicrosoftAuthErrorCode.UserCancelled => "Microsoft sign-in was cancelled.",
        MicrosoftAuthErrorCode.InvalidState => "Microsoft OAuth state verification failed. Please try signing in again.",
        MicrosoftAuthErrorCode.MissingAuthCode => "No authorization code was returned by Microsoft.",
        MicrosoftAuthErrorCode.TokenExchangeFailed => "Microsoft token exchange failed.",
        _ => "Microsoft sign-in failed.",
    };

    /// <summary>Maps an <see cref="OAuth2Exception"/> onto the Microsoft-specific error surface.</summary>
    public static MicrosoftAuthException FromOAuth(OAuth2Exception error)
    {
        ArgumentNullException.ThrowIfNull(error);
        var code = error.Code switch
        {
            OAuth2ErrorCode.InvalidUrl => MicrosoftAuthErrorCode.InvalidUrl,
            OAuth2ErrorCode.UserCancelled or OAuth2ErrorCode.CallbackTimeout => MicrosoftAuthErrorCode.UserCancelled,
            OAuth2ErrorCode.InvalidState => MicrosoftAuthErrorCode.InvalidState,
            OAuth2ErrorCode.MissingAuthCode => MicrosoftAuthErrorCode.MissingAuthCode,
            _ => MicrosoftAuthErrorCode.TokenExchangeFailed,
        };

        if (error.Code == OAuth2ErrorCode.TokenExchangeFailed)
        {
            return new MicrosoftAuthException(
                MicrosoftAuthErrorCode.TokenExchangeFailed,
                $"Microsoft token exchange failed: {error.Message}",
                error);
        }

        return new MicrosoftAuthException(code, error.Message, error);
    }
}

/// <summary>
/// Microsoft 365 (Entra ID) interactive + refresh token flow on top of
/// <see cref="OAuth2PkceClient"/>. Uses the Entra v2.0 endpoints with the tenant segment from
/// configuration (<c>common</c> by default), the vault scope set and a loopback redirect so the
/// authorization code never touches a third-party app. Tokens are persisted through an
/// <see cref="ITokenStore"/> (DPAPI-encrypted by default).
/// <para>
/// The Entra app registration must include <c>http://localhost</c> as a "Mobile and desktop
/// applications" redirect URI; Entra ignores the port, so the ephemeral loopback port works for every
/// sign-in.
/// </para>
/// </summary>
public sealed class MicrosoftGraphAuth : IDisposable
{
    /// <summary>Entra v2.0 authorize endpoint template (<c>{0}</c> is the normalized tenant).</summary>
    public const string AuthorizeEndpointFormat = "https://login.microsoftonline.com/{0}/oauth2/v2.0/authorize";

    /// <summary>Entra v2.0 token endpoint template (<c>{0}</c> is the normalized tenant).</summary>
    public const string TokenEndpointFormat = "https://login.microsoftonline.com/{0}/oauth2/v2.0/token";

    /// <summary>Space-delimited scope string requested on authorize and refresh requests.</summary>
    public const string DefaultScopes = "User.Read Calendars.Read Presence.Read offline_access";

    /// <summary>Legacy custom callback scheme kept for parity with the macOS app; unused on Windows.</summary>
    public const string CallbackScheme = "sukun";

    /// <summary>Legacy custom redirect URI kept for parity with the macOS app; unused on Windows.</summary>
    public const string LegacyRedirectUri = "sukun://auth";

    /// <summary>Default tenant segment used when nothing else is configured.</summary>
    public const string CommonTenant = "common";

    private static readonly string[] ScopeValuesArray = { "User.Read", "Calendars.Read", "Presence.Read", "offline_access" };

    private readonly OAuth2PkceClient _client;
    private readonly ITokenStore _store;
    private readonly IOAuthBrowser _browser;
    private readonly SemaphoreSlim _interactiveGate = new(1, 1);
    private readonly SemaphoreSlim _refreshGate = new(1, 1);
    private bool _disposed;

    /// <summary>
    /// Creates the auth service.
    /// </summary>
    /// <param name="tokenStore">Token persistence; defaults to a DPAPI store under <c>%LOCALAPPDATA%\Sukun\tokens</c>.</param>
    /// <param name="httpClient">Optional HTTP client (tests); defaults to the shared Sukun client.</param>
    /// <param name="browser">Optional browser launcher (tests); defaults to the Windows shell.</param>
    public MicrosoftGraphAuth(ITokenStore? tokenStore = null, HttpClient? httpClient = null, IOAuthBrowser? browser = null)
    {
        _store = tokenStore ?? new DpapiTokenStore();
        _client = new OAuth2PkceClient(httpClient);
        _browser = browser ?? new SystemBrowserOAuthBrowser();
    }

    /// <summary>The individual scope values requested for Microsoft 365 integration.</summary>
    public static IReadOnlyList<string> Scopes => ScopeValuesArray;

    /// <summary>Scope string sent to Microsoft.</summary>
    public static string ScopeString => DefaultScopes;

    /// <summary>The token store used by this instance.</summary>
    public ITokenStore TokenStore => _store;

    /// <summary>True when a token bundle is present (the user may still need to re-authenticate).</summary>
    public bool IsConnected => _store.Contains(TokenSlots.Microsoft365);

    /// <summary>The currently stored bundle, or null when signed out.</summary>
    public OAuthTokenBundle? CurrentBundle => _store.Load(TokenSlots.Microsoft365);

    /// <summary>
    /// Runs the interactive PKCE sign-in: loopback listener, system browser, CSRF state validation and
    /// code-to-token exchange. The returned bundle is persisted before it is returned.
    /// </summary>
    public async Task<OAuthTokenBundle> SignInAsync(
        string clientId,
        string tenantId,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        var trimmedClientId = (clientId ?? string.Empty).Trim();
        if (trimmedClientId.Length == 0)
        {
            throw new MicrosoftAuthException(
                MicrosoftAuthErrorCode.MissingClientId,
                MicrosoftAuthException.DefaultMessage(MicrosoftAuthErrorCode.MissingClientId));
        }

        var tenant = NormalizeTenant(tenantId);
        var authorizeUrl = BuildAuthorizeUrl(tenant);
        var tokenUrl = BuildTokenUrl(tenant);

        await _interactiveGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var callbackSource = LoopbackCallbackSource.Start();
            var descriptor = new OAuth2ProviderDescriptor
            {
                AuthorizeUrl = authorizeUrl,
                TokenUrl = tokenUrl,
                CallbackScheme = CallbackScheme,
                RedirectUri = callbackSource.RedirectUri,
                Scopes = DefaultScopes,
                ExtraAuthorizeQueryItems = new[] { new KeyValuePair<string, string>("response_mode", "query") },
                IncludeScopeInTokenRequests = true,
            };

            OAuthTokenBundle bundle;
            try
            {
                bundle = await _client
                    .SignInAsync(trimmedClientId, descriptor, callbackSource, _browser, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (OAuth2Exception error)
            {
                throw MicrosoftAuthException.FromOAuth(error);
            }

            if (!_store.SaveMicrosoft365(bundle))
            {
                throw new MicrosoftAuthException(
                    MicrosoftAuthErrorCode.TokenExchangeFailed,
                    "Microsoft sign-in succeeded but the token could not be stored securely. Check that Sukun can write to your local application data folder.");
            }

            return bundle;
        }
        finally
        {
            _interactiveGate.Release();
        }
    }

    /// <summary>
    /// Returns a valid access token, refreshing it when it is within the 4-minute expiry skid.
    /// Returns null when the user has never signed in. Refresh is serialized so concurrent callers
    /// cannot race on a rotating refresh token.
    /// </summary>
    public async Task<string?> ValidAccessTokenAsync(
        string clientId,
        string tenantId,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        var bundle = _store.LoadMicrosoft365();
        if (bundle is null) return null;
        if (!bundle.NeedsRefresh) return bundle.AccessToken;

        var trimmedClientId = (clientId ?? string.Empty).Trim();
        if (bundle.RefreshToken is null || trimmedClientId.Length == 0)
        {
            // No refresh material: hand back the (possibly stale) token and let Graph answer 401.
            return bundle.AccessToken;
        }

        var tokenUrl = BuildTokenUrl(NormalizeTenant(tenantId));

        await _refreshGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // Another caller may have refreshed while this one waited for the gate.
            bundle = _store.LoadMicrosoft365() ?? bundle;
            if (!bundle.NeedsRefresh) return bundle.AccessToken;

            OAuthTokenBundle refreshed;
            try
            {
                refreshed = await _client
                    .RefreshTokenAsync(bundle.RefreshToken!, trimmedClientId, tokenUrl, DefaultScopes, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (OAuth2Exception error)
            {
                throw MicrosoftAuthException.FromOAuth(error);
            }

            var next = bundle.WithRefreshed(refreshed.AccessToken, refreshed.RefreshToken, refreshed.ExpiresAt);
            _store.SaveMicrosoft365(next);
            return next.AccessToken;
        }
        finally
        {
            _refreshGate.Release();
        }
    }

    /// <summary>Clears the stored token bundle (signs the user out locally).</summary>
    public bool SignOut()
    {
        ThrowIfDisposed();
        return _store.ClearMicrosoft365();
    }

    /// <summary>
    /// Normalizes a tenant id/domain. Empty input becomes <see cref="CommonTenant"/>; everything else is
    /// trimmed. The tenant is validated before it is interpolated into an endpoint URL.
    /// </summary>
    public static string NormalizeTenant(string? tenantId)
    {
        var trimmed = (tenantId ?? string.Empty).Trim();
        return trimmed.Length == 0 ? CommonTenant : trimmed;
    }

    /// <summary>Builds the validated Entra v2.0 authorize endpoint for a tenant.</summary>
    public static Uri BuildAuthorizeUrl(string? tenantId) =>
        BuildEndpoint(AuthorizeEndpointFormat, NormalizeTenant(tenantId));

    /// <summary>Builds the validated Entra v2.0 token endpoint for a tenant.</summary>
    public static Uri BuildTokenUrl(string? tenantId) =>
        BuildEndpoint(TokenEndpointFormat, NormalizeTenant(tenantId));

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _interactiveGate.Dispose();
        _refreshGate.Dispose();
    }

    private static Uri BuildEndpoint(string format, string tenant)
    {
        foreach (var c in tenant)
        {
            if (char.IsLetterOrDigit(c) || c is '-' or '.' or '_' or '~')
            {
                continue;
            }

            throw new MicrosoftAuthException(
                MicrosoftAuthErrorCode.InvalidUrl,
                "The Microsoft tenant may only contain letters, digits, '-', '.' or '_' (for example 'common' or 'contoso.onmicrosoft.com').");
        }

        if (!Uri.TryCreate(string.Format(System.Globalization.CultureInfo.InvariantCulture, format, tenant), UriKind.Absolute, out var url))
        {
            throw new MicrosoftAuthException(
                MicrosoftAuthErrorCode.InvalidUrl,
                MicrosoftAuthException.DefaultMessage(MicrosoftAuthErrorCode.InvalidUrl));
        }

        return url;
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);
}

/// <summary>
/// Heuristic Windows SSO capability probe (the port of Swift's <c>SSOCapabilities</c>). Windows has no
/// EventKit-style system calendar bridge, so this only reports whether a managed Entra configuration or
/// the Web Account Manager broker is likely present; it never blocks the PKCE flow.
/// </summary>
/// <param name="HasCompanyPortal">True when the Intune Company Portal app appears to be installed.</param>
/// <param name="HasWebAccountManager">True when the Windows Web Account Manager broker components exist.</param>
/// <param name="HasManagedConfiguration">True when a client id is supplied by policy/environment.</param>
public sealed record MicrosoftSsoCapabilities(
    bool HasCompanyPortal,
    bool HasWebAccountManager,
    bool HasManagedConfiguration);

/// <summary>
/// Effective Microsoft 365 configuration resolution. Mirrors the macOS precedence: explicit user
/// override, then managed configuration, then the built-in default.
/// </summary>
public static class MicrosoftSsoConfiguration
{
    /// <summary>Environment variable that can supply a managed Entra application (client) id.</summary>
    public const string ClientIdEnvironmentVariable = "SUKUN_MS_CLIENT_ID";

    /// <summary>Environment variable that can supply a managed Entra tenant id.</summary>
    public const string TenantIdEnvironmentVariable = "SUKUN_MS_TENANT_ID";

    /// <summary>Resolves the client id: trimmed user override, then managed environment value, else empty.</summary>
    public static string EffectiveClientId(string? userOverride) =>
        FirstNonEmpty(userOverride, Environment.GetEnvironmentVariable(ClientIdEnvironmentVariable)) ?? string.Empty;

    /// <summary>
    /// Resolves the tenant id: an explicit override wins unless it is empty or <c>common</c>, then the
    /// managed environment value, then the override, then <c>common</c>.
    /// </summary>
    public static string EffectiveTenantId(string? userOverride)
    {
        var trimmedOverride = (userOverride ?? string.Empty).Trim();
        var overrideIsConcrete = trimmedOverride.Length > 0 &&
                                 !string.Equals(trimmedOverride, MicrosoftGraphAuth.CommonTenant, StringComparison.OrdinalIgnoreCase);

        return FirstNonEmpty(
                   overrideIsConcrete ? trimmedOverride : null,
                   Environment.GetEnvironmentVariable(TenantIdEnvironmentVariable),
                   trimmedOverride) ?? MicrosoftGraphAuth.CommonTenant;
    }

    /// <summary>True when a managed client id is present in the environment.</summary>
    public static bool HasManagedClientId =>
        FirstNonEmpty(Environment.GetEnvironmentVariable(ClientIdEnvironmentVariable)) is not null;

    /// <summary>
    /// Best-effort detection of Windows SSO components. All checks are wrapped: a probe failure simply
    /// reports false and never blocks the PKCE flow.
    /// </summary>
    public static MicrosoftSsoCapabilities DetectCapabilities()
    {
        var hasCompanyPortal = false;
        try
        {
            var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            hasCompanyPortal = Directory.Exists(Path.Combine(programFiles, "Company Portal"));

            if (!hasCompanyPortal)
            {
                var packages = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Packages");
                if (Directory.Exists(packages))
                {
                    hasCompanyPortal = Directory.EnumerateDirectories(packages, "Microsoft.CompanyPortal_*").Any();
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            hasCompanyPortal = false;
        }

        var hasWebAccountManager = false;
        try
        {
            var system32 = Environment.GetFolderPath(Environment.SpecialFolder.System);
            hasWebAccountManager = File.Exists(Path.Combine(system32, "TokenBroker.dll"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            hasWebAccountManager = false;
        }

        return new MicrosoftSsoCapabilities(hasCompanyPortal, hasWebAccountManager, HasManagedClientId);
    }

    private static string? FirstNonEmpty(params string?[] candidates)
    {
        foreach (var candidate in candidates)
        {
            var trimmed = candidate?.Trim();
            if (!string.IsNullOrEmpty(trimmed)) return trimmed;
        }

        return null;
    }
}
