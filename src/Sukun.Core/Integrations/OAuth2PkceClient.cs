using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sukun.Core.Integrations;

// MARK: - PKCE primitives

/// <summary>
/// An RFC 7636 proof key. The verifier is a 43-character base64url string built from 32 bytes of
/// cryptographic randomness; the challenge is <c>BASE64URL(SHA256(ASCII(verifier)))</c> (S256 only).
/// </summary>
public readonly record struct PkcePair(string CodeVerifier, string CodeChallenge)
{
    /// <summary>Creates a fresh verifier/challenge pair using a cryptographically secure RNG.</summary>
    public static PkcePair Generate()
    {
        Span<byte> verifierBytes = stackalloc byte[32];
        RandomNumberGenerator.Fill(verifierBytes);
        var verifier = Base64UrlEncode(verifierBytes);

        Span<byte> digest = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(Encoding.ASCII.GetBytes(verifier), digest);
        return new PkcePair(verifier, Base64UrlEncode(digest));
    }

    /// <summary>Encodes bytes as unpadded base64url, as required by RFC 7636 / RFC 4648 §5.</summary>
    public static string Base64UrlEncode(ReadOnlySpan<byte> data) =>
        Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>Encodes an ASCII string as unpadded base64url.</summary>
    public static string Base64UrlEncode(string value) => Base64UrlEncode(Encoding.ASCII.GetBytes(value));
}

// MARK: - OAuth2 errors

/// <summary>Stable OAuth2 failure kinds, mirroring the macOS <c>OAuth2Error</c> cases.</summary>
public enum OAuth2ErrorCode
{
    /// <summary>The authorize or token endpoint could not be built.</summary>
    InvalidUrl,
    /// <summary>The user dismissed the sign-in window (or the callback never arrived).</summary>
    UserCancelled,
    /// <summary>The CSRF <c>state</c> returned by the identity provider did not match.</summary>
    InvalidState,
    /// <summary>The callback did not carry an authorization code.</summary>
    MissingAuthCode,
    /// <summary>The token endpoint rejected the exchange/refresh request.</summary>
    TokenExchangeFailed,
    /// <summary>Windows-specific: the default browser could not be launched.</summary>
    BrowserUnavailable,
    /// <summary>Windows-specific: no loopback callback arrived before the timeout elapsed.</summary>
    CallbackTimeout,
}

/// <summary>The OAuth2 failure surfaced by <see cref="OAuth2PkceClient"/> and its helper types.</summary>
public sealed class OAuth2Exception : Exception
{
    /// <summary>Stable failure kind for UI branching.</summary>
    public OAuth2ErrorCode Code { get; }

    public OAuth2Exception(OAuth2ErrorCode code, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        Code = code;
    }

    /// <summary>Human-readable default text for a failure kind (matches the macOS wording).</summary>
    public static string DefaultMessage(OAuth2ErrorCode code) => code switch
    {
        OAuth2ErrorCode.InvalidUrl => "Could not construct OAuth endpoint URL.",
        OAuth2ErrorCode.UserCancelled => "Sign-in was cancelled.",
        OAuth2ErrorCode.InvalidState => "OAuth state verification failed. Please try signing in again.",
        OAuth2ErrorCode.MissingAuthCode => "No authorization code was returned by the identity provider.",
        OAuth2ErrorCode.TokenExchangeFailed => "Token exchange failed.",
        OAuth2ErrorCode.BrowserUnavailable => "Could not open the system browser to complete sign-in.",
        OAuth2ErrorCode.CallbackTimeout => "Sign-in timed out before the browser returned to Sukun.",
        _ => "OAuth sign-in failed.",
    };

    /// <summary>Creates the canonical "Token exchange failed: &lt;detail&gt;" error.</summary>
    public static OAuth2Exception TokenExchange(string detail) =>
        new(OAuth2ErrorCode.TokenExchangeFailed, $"Token exchange failed: {detail}");
}

// MARK: - Provider descriptor

/// <summary>
/// Everything that differs between OAuth2 providers: endpoints, redirect URI, scopes and any extra
/// authorize query items. Token-endpoint tenant handling is owned by the caller (see
/// <see cref="MicrosoftGraphAuth"/>).
/// </summary>
public sealed record OAuth2ProviderDescriptor
{
    /// <summary>Absolute authorize endpoint (for example the Entra <c>/oauth2/v2.0/authorize</c> URL).</summary>
    public required Uri AuthorizeUrl { get; init; }

    /// <summary>Absolute token endpoint (for example the Entra <c>/oauth2/v2.0/token</c> URL).</summary>
    public required Uri TokenUrl { get; init; }

    /// <summary>Legacy custom scheme kept for parity with the macOS descriptor; unused on Windows.</summary>
    public string CallbackScheme { get; init; } = "sukun";

    /// <summary>Exact redirect URI registered with the identity provider (must equal the listener's URI).</summary>
    public required string RedirectUri { get; init; }

    /// <summary>Space-delimited scope string sent on the authorize request.</summary>
    public required string Scopes { get; init; }

    /// <summary>Additional authorize query items (for example <c>response_mode=query</c>).</summary>
    public IReadOnlyList<KeyValuePair<string, string>> ExtraAuthorizeQueryItems { get; init; } =
        Array.Empty<KeyValuePair<string, string>>();

    /// <summary>When true the <c>scope</c> parameter is repeated on token requests (required by Entra).</summary>
    public bool IncludeScopeInTokenRequests { get; init; }
}

// MARK: - Browser / callback abstractions

/// <summary>Opens the authorization URL in a browser. Abstracted so sign-in flows are testable.</summary>
public interface IOAuthBrowser
{
    /// <summary>Launches <paramref name="authorizationUrl"/> and returns as soon as the hand-off happened.</summary>
    Task OpenAsync(Uri authorizationUrl, CancellationToken cancellationToken);
}

/// <summary>Default browser launcher using the Windows shell association.</summary>
public sealed class SystemBrowserOAuthBrowser : IOAuthBrowser
{
    /// <inheritdoc />
    public Task OpenAsync(Uri authorizationUrl, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(authorizationUrl);
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            using var process = Process.Start(new ProcessStartInfo(authorizationUrl.AbsoluteUri)
            {
                UseShellExecute = true,
            });
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException)
        {
            throw new OAuth2Exception(
                OAuth2ErrorCode.BrowserUnavailable,
                $"{OAuth2Exception.DefaultMessage(OAuth2ErrorCode.BrowserUnavailable)} ({ex.Message})",
                ex);
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// A one-shot source of the OAuth2 redirect callback. <see cref="RedirectUri"/> must be the exact URI
/// registered with the identity provider; the returned callback URI carries <c>code</c>/<c>state</c>.
/// </summary>
public interface IOAuthCallbackSource : IAsyncDisposable
{
    /// <summary>The exact redirect URI the identity provider will send the browser to.</summary>
    string RedirectUri { get; }

    /// <summary>
    /// Waits for the single browser redirect. The implementation stops listening afterwards.
    /// </summary>
    /// <param name="timeout">Maximum time to wait for the browser callback.</param>
    /// <param name="cancellationToken">Cancels the wait (the redirect listener is released).</param>
    Task<Uri> WaitForCallbackAsync(TimeSpan timeout, CancellationToken cancellationToken);
}

// MARK: - Loopback redirect listener

/// <summary>
/// Loopback (RFC 8252) redirect listener bound to <c>http://localhost:{port}/</c>. Uses
/// <see cref="HttpListener"/> when the HTTP.sys stack is available and transparently falls back to a
/// minimal dual-stack TCP listener (IPv4 + IPv6 loopback) otherwise, so sign-in also works for
/// restricted tokens and sandboxed processes. Only one callback is ever accepted.
/// </summary>
public sealed class LoopbackCallbackSource : IOAuthCallbackSource
{
    /// <summary>Host used for the redirect URI. Entra ID ignores the port for <c>http://localhost</c>.</summary>
    public const string DefaultHost = "localhost";

    /// <summary>Default redirect path. The root path matches the portal's <c>http://localhost</c> entry.</summary>
    public const string DefaultPath = "/";

    /// <summary>Default maximum wait for a browser callback (5 minutes).</summary>
    public static readonly TimeSpan DefaultCallbackTimeout = TimeSpan.FromMinutes(5);

    private readonly HttpListener? _httpListener;
    private readonly List<TcpListener> _tcpListeners = new();
    private readonly string _host;
    private readonly int _port;
    private readonly string _path;
    private int _accepted;
    private int _disposed;

    private LoopbackCallbackSource(
        string host,
        int port,
        string path,
        HttpListener? httpListener,
        List<TcpListener> tcpListeners)
    {
        _host = host;
        _port = port;
        _path = path;
        _httpListener = httpListener;
        _tcpListeners = tcpListeners;
    }

    /// <summary>The redirect URI to register with the identity provider and place on the authorize request.</summary>
    public string RedirectUri => $"http://{_host}:{_port}{_path}";

    /// <summary>TCP port that was reserved for the loopback redirect.</summary>
    public int Port => _port;

    /// <summary>True when the HTTP.sys listener could be started; false when the TCP fallback is in use.</summary>
    public bool UsesHttpListener => _httpListener is not null;

    /// <summary>
    /// Reserves an ephemeral loopback port and starts a listener on <c>http://localhost:{port}/</c>.
    /// </summary>
    public static LoopbackCallbackSource Start(string? host = null, string? path = null)
    {
        host = string.IsNullOrWhiteSpace(host) ? DefaultHost : host.Trim();
        path = NormalizePath(path);

        for (var attempt = 0; attempt < 8; attempt++)
        {
            var port = ReserveLoopbackPort();
            if (port == 0) continue;

            var prefix = $"http://{host}:{port}{path}";
            HttpListener? httpListener = null;
            try
            {
                httpListener = new HttpListener();
                httpListener.Prefixes.Add(prefix);
                httpListener.Start();
                return new LoopbackCallbackSource(host, port, path, httpListener, new List<TcpListener>());
            }
            catch (Exception ex) when (ex is HttpListenerException or PlatformNotSupportedException or InvalidOperationException or UnauthorizedAccessException)
            {
                // HTTP.sys unavailable (restricted token, sandbox, or URL ACL missing): use raw sockets.
                try { httpListener?.Close(); } catch { /* best effort */ }
            }

            // Bind both loopback stacks: "localhost" resolves to ::1 on modern Windows, while some
            // browsers still prefer 127.0.0.1. Only loopback addresses are ever bound.
            var tcpListeners = new List<TcpListener>();
            TryBindTcp(IPAddress.Loopback, port, tcpListeners);
            TryBindTcp(IPAddress.IPv6Loopback, port, tcpListeners);
            if (tcpListeners.Count == 0)
            {
                StopAll(tcpListeners);
                continue;
            }

            port = ((IPEndPoint)tcpListeners[0].LocalEndpoint).Port;
            return new LoopbackCallbackSource(host, port, path, null, tcpListeners);
        }

        throw new OAuth2Exception(
            OAuth2ErrorCode.InvalidUrl,
            "Could not open a loopback redirect listener for sign-in. Check that local network permissions allow Sukun to listen on localhost.");
    }

    /// <summary>
    /// Starts a listener that binds the exact host, port and path of an existing redirect URI
    /// (useful when the redirect URI must be fixed before sign-in begins).
    /// </summary>
    public static LoopbackCallbackSource StartForRedirectUri(string redirectUri)
    {
        if (!Uri.TryCreate(redirectUri, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttp)
        {
            throw new OAuth2Exception(
                OAuth2ErrorCode.InvalidUrl,
                "The redirect URI must be an absolute http:// loopback URI on Windows (TLS is not terminated on the loopback listener).");
        }

        var host = string.IsNullOrWhiteSpace(uri.Host) ? DefaultHost : uri.Host;
        if (!IPAddress.TryParse(host, out var address) && !string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase))
        {
            throw new OAuth2Exception(
                OAuth2ErrorCode.InvalidUrl,
                $"The redirect URI host '{host}' is not a loopback address. Use http://localhost with a dynamic port.");
        }

        var port = uri.Port > 0 ? uri.Port : ReserveLoopbackPort();
        var path = string.IsNullOrEmpty(uri.AbsolutePath) ? DefaultPath : uri.AbsolutePath;
        if (!path.EndsWith('/')) path += "/";

        HttpListener? httpListener = null;
        try
        {
            httpListener = new HttpListener();
            httpListener.Prefixes.Add($"http://{host}:{port}{path}");
            httpListener.Start();
            return new LoopbackCallbackSource(host, port, path, httpListener, new List<TcpListener>());
        }
        catch (Exception ex) when (ex is HttpListenerException or PlatformNotSupportedException or InvalidOperationException or UnauthorizedAccessException)
        {
            try { httpListener?.Close(); } catch { /* best effort */ }
        }

        var tcpListeners = new List<TcpListener>();
        if (!TryBindTcp(IPAddress.Loopback, port, tcpListeners))
        {
            StopAll(tcpListeners);
            throw new OAuth2Exception(
                OAuth2ErrorCode.InvalidUrl,
                $"The loopback port {port} is not available for the OAuth redirect.");
        }

        TryBindTcp(IPAddress.IPv6Loopback, port, tcpListeners);
        return new LoopbackCallbackSource(host, port, path, null, tcpListeners);
    }

    /// <inheritdoc />
    public async Task<Uri> WaitForCallbackAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref _accepted, 1) != 0)
        {
            throw new InvalidOperationException("This loopback callback source has already accepted a redirect.");
        }

        var effectiveTimeout = timeout > TimeSpan.Zero ? timeout : DefaultCallbackTimeout;
        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(effectiveTimeout);

        try
        {
            return _httpListener is not null
                ? await AcceptHttpListenerAsync(timeoutSource.Token).ConfigureAwait(false)
                : await AcceptTcpAsync(timeoutSource.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new OAuth2Exception(
                OAuth2ErrorCode.CallbackTimeout,
                OAuth2Exception.DefaultMessage(OAuth2ErrorCode.CallbackTimeout));
        }
    }

    private async Task<Uri> AcceptHttpListenerAsync(CancellationToken cancellationToken)
    {
        using var registration = cancellationToken.Register(
            static listener => { try { ((HttpListener)listener!).Stop(); } catch { /* listener already closed */ } },
            _httpListener);

        HttpListenerContext context;
        try
        {
            context = await _httpListener!.GetContextAsync().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new OAuth2Exception(
                OAuth2ErrorCode.TokenExchangeFailed,
                $"The local sign-in listener stopped unexpectedly: {ex.Message}",
                ex);
        }

        var callbackUri = context.Request.Url ?? new Uri(RedirectUri);
        try
        {
            var body = BuildResultPage(callbackUri);
            var bytes = Encoding.UTF8.GetBytes(body);
            context.Response.StatusCode = 200;
            context.Response.ContentType = "text/html; charset=utf-8";
            context.Response.ContentLength64 = bytes.Length;
            context.Response.Headers["Cache-Control"] = "no-store";
            await context.Response.OutputStream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
            context.Response.OutputStream.Close();
        }
        catch (Exception ex) when (ex is IOException or HttpListenerException or ObjectDisposedException)
        {
            // The browser may have closed the connection; the callback URI is still valid.
        }
        finally
        {
            try { context.Response.Close(); } catch { /* best effort */ }
        }

        return callbackUri;
    }

    private async Task<Uri> AcceptTcpAsync(CancellationToken cancellationToken)
    {
        var accepts = _tcpListeners.Select(listener => listener.AcceptTcpClientAsync(cancellationToken).AsTask()).ToList();
        TcpClient client;
        try
        {
            var completed = await Task.WhenAny(accepts).ConfigureAwait(false);
            client = await ((Task<TcpClient>)completed).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new OAuth2Exception(
                OAuth2ErrorCode.TokenExchangeFailed,
                $"The local sign-in listener stopped unexpectedly: {ex.Message}",
                ex);
        }

        using (client)
        {
            var callbackUri = new Uri(RedirectUri);
            try
            {
                using var stream = client.GetStream();
                using var readTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                readTimeout.CancelAfter(TimeSpan.FromSeconds(15));

                var requestText = await ReadHttpRequestHeadAsync(stream, readTimeout.Token).ConfigureAwait(false);
                var target = ExtractRequestTarget(requestText);
                if (!string.IsNullOrEmpty(target) &&
                    Uri.TryCreate($"http://{_host}:{_port}{target}", UriKind.Absolute, out var parsed))
                {
                    callbackUri = parsed;
                }

                var body = BuildResultPage(callbackUri);
                var bodyBytes = Encoding.UTF8.GetBytes(body);
                var head = "HTTP/1.1 200 OK\r\n" +
                           "Content-Type: text/html; charset=utf-8\r\n" +
                           $"Content-Length: {bodyBytes.Length}\r\n" +
                           "Cache-Control: no-store\r\n" +
                           "Connection: close\r\n\r\n";
                var headBytes = Encoding.ASCII.GetBytes(head);
                var payload = new byte[headBytes.Length + bodyBytes.Length];
                Buffer.BlockCopy(headBytes, 0, payload, 0, headBytes.Length);
                Buffer.BlockCopy(bodyBytes, 0, payload, headBytes.Length, bodyBytes.Length);
                await stream.WriteAsync(payload, readTimeout.Token).ConfigureAwait(false);
                await stream.FlushAsync(readTimeout.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException)
            {
                if (cancellationToken.IsCancellationRequested) throw;
                // The callback still counts even if we could not render the landing page.
            }

            return callbackUri;
        }
    }

    private static async Task<string> ReadHttpRequestHeadAsync(NetworkStream stream, CancellationToken cancellationToken)
    {
        var buffer = new byte[4096];
        var total = 0;
        while (total < 32 * 1024)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(total, buffer.Length - total), cancellationToken).ConfigureAwait(false);
            if (read <= 0) break;
            total += read;
            var text = Encoding.ASCII.GetString(buffer, 0, total);
            if (text.Contains("\r\n\r\n", StringComparison.Ordinal) || text.Contains("\n\n", StringComparison.Ordinal)) return text;
            if (total == buffer.Length) break;
        }

        return Encoding.ASCII.GetString(buffer, 0, total);
    }

    private static string? ExtractRequestTarget(string requestText)
    {
        if (string.IsNullOrEmpty(requestText)) return null;
        var lineEnd = requestText.IndexOf('\n');
        var requestLine = (lineEnd >= 0 ? requestText[..lineEnd] : requestText).Trim();
        var parts = requestLine.Split(' ');
        return parts.Length >= 2 ? parts[1] : null;
    }

    private static string BuildResultPage(Uri callbackUri)
    {
        var parameters = OAuth2PkceClient.ParseQueryString(callbackUri.Query);
        var failed = parameters.ContainsKey("error");
        var title = failed ? "Sign-in not completed" : "Signed in to Microsoft 365";
        var message = failed
            ? "Sukun could not finish signing in. You can close this window and try again."
            : "You can close this window and return to Sukun.";
        return "<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\">" +
               "<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">" +
               $"<title>{title}</title></head>" +
               "<body style=\"margin:0;min-height:100vh;display:flex;align-items:center;justify-content:center;" +
               "background:#0e1116;color:#e7eaf0;font-family:'Segoe UI',system-ui,sans-serif\">" +
               "<main style=\"max-width:32rem;padding:2rem;text-align:center\">" +
               $"<h1 style=\"font-size:1.35rem;font-weight:600;margin:0 0 .75rem\">{title}</h1>" +
               $"<p style=\"margin:0;color:#a8b0bf;line-height:1.5\">{message}</p>" +
               "</main></body></html>";
    }

    private static void TryBindTcpInto(IPAddress address, int port, List<TcpListener> listeners)
    {
        try
        {
            var listener = new TcpListener(address, port);
            listener.Start();
            listeners.Add(listener);
        }
        catch (SocketException)
        {
            // Address family not available on this machine; the other stack still covers the redirect.
        }
    }

    private static bool TryBindTcp(IPAddress address, int port, List<TcpListener> listeners)
    {
        var before = listeners.Count;
        TryBindTcpInto(address, port, listeners);
        return listeners.Count > before;
    }

    private static int ReserveLoopbackPort()
    {
        try
        {
            using var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            var port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            return port;
        }
        catch (SocketException)
        {
            return 0;
        }
    }

    private static string NormalizePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return DefaultPath;
        var trimmed = path.Trim();
        if (!trimmed.StartsWith('/')) trimmed = "/" + trimmed;
        if (!trimmed.EndsWith('/')) trimmed += "/";
        return trimmed;
    }

    private static void StopAll(IEnumerable<TcpListener> listeners)
    {
        foreach (var listener in listeners)
        {
            try { listener.Stop(); } catch { /* best effort */ }
        }
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return ValueTask.CompletedTask;

        try { _httpListener?.Stop(); } catch { /* best effort */ }
        try { _httpListener?.Close(); } catch { /* best effort */ }
        foreach (var listener in _tcpListeners)
        {
            try { listener.Stop(); } catch { /* best effort */ }
        }

        return ValueTask.CompletedTask;
    }
}

// MARK: - OAuth2 + PKCE client

/// <summary>
/// Authorization-code + PKCE (S256) client with strict CSRF <c>state</c> validation. The Windows
/// equivalent of the macOS <c>ASWebAuthenticationSession</c> flow is a loopback redirect listener
/// (<see cref="LoopbackCallbackSource"/>), so the authorization code never leaves the machine and no
/// client secret is required or supported.
/// </summary>
public sealed class OAuth2PkceClient
{
    /// <summary>Default callback wait when the caller does not pass a timeout.</summary>
    public static readonly TimeSpan DefaultCallbackTimeout = LoopbackCallbackSource.DefaultCallbackTimeout;

    private readonly HttpClient _httpClient;

    /// <summary>Creates a client. Pass a custom <see cref="HttpClient"/> only for tests.</summary>
    public OAuth2PkceClient(HttpClient? httpClient = null)
    {
        _httpClient = httpClient ?? IntegrationsHttpClient.Shared;
    }

    /// <summary>
    /// Runs the full interactive flow: generates PKCE + state, opens the browser, waits for the loopback
    /// callback, validates the CSRF state and exchanges the authorization code for tokens.
    /// The <paramref name="callbackSource"/> is disposed by this method.
    /// </summary>
    public async Task<OAuthTokenBundle> SignInAsync(
        string clientId,
        OAuth2ProviderDescriptor descriptor,
        IOAuthCallbackSource callbackSource,
        IOAuthBrowser? browser = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clientId);
        ArgumentNullException.ThrowIfNull(descriptor);
        ArgumentNullException.ThrowIfNull(callbackSource);

        if (!RedirectUrisMatch(descriptor.RedirectUri, callbackSource.RedirectUri))
        {
            throw new OAuth2Exception(
                OAuth2ErrorCode.InvalidUrl,
                $"The authorize request redirect URI '{descriptor.RedirectUri}' does not match the callback listener '{callbackSource.RedirectUri}'.");
        }

        var pkce = PkcePair.Generate();
        var state = CreateState();
        var authorizeUri = BuildAuthorizeUri(clientId, descriptor, pkce, state);

        var callbackTask = callbackSource.WaitForCallbackAsync(DefaultCallbackTimeout, cancellationToken);
        try
        {
            await (browser ?? new SystemBrowserOAuthBrowser()).OpenAsync(authorizeUri, cancellationToken)
                .ConfigureAwait(false);

            var callbackUri = await callbackTask.ConfigureAwait(false);
            var code = ExtractValidatedAuthCode(callbackUri, state);

            var parameters = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["client_id"] = clientId,
                ["code"] = code,
                ["redirect_uri"] = descriptor.RedirectUri,
                ["grant_type"] = "authorization_code",
                ["code_verifier"] = pkce.CodeVerifier,
            };
            if (descriptor.IncludeScopeInTokenRequests)
            {
                parameters["scope"] = descriptor.Scopes;
            }

            return await RequestTokenAsync(descriptor.TokenUrl, parameters, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await callbackSource.DisposeAsync().ConfigureAwait(false);
            if (!callbackTask.IsCompleted)
            {
                _ = callbackTask.ContinueWith(
                    static task => _ = task.Exception,
                    CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
            }
        }
    }

    /// <summary>
    /// Convenience overload that starts a loopback listener for the descriptor's redirect URI.
    /// The redirect URI must be a loopback <c>http://localhost:{port}/</c> style URI.
    /// </summary>
    public async Task<OAuthTokenBundle> SignInWithLoopbackAsync(
        string clientId,
        OAuth2ProviderDescriptor descriptor,
        IOAuthBrowser? browser = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        var source = LoopbackCallbackSource.StartForRedirectUri(descriptor.RedirectUri);
        return await SignInAsync(clientId, descriptor, source, browser, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Exchanges a refresh token for a new access token. The refresh token may itself be rotated by the
    /// identity provider; callers must persist the returned bundle.
    /// </summary>
    public async Task<OAuthTokenBundle> RefreshTokenAsync(
        string refreshToken,
        string clientId,
        Uri tokenUrl,
        string? scopes = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(refreshToken);
        ArgumentException.ThrowIfNullOrWhiteSpace(clientId);
        ArgumentNullException.ThrowIfNull(tokenUrl);

        var parameters = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["client_id"] = clientId,
            ["refresh_token"] = refreshToken,
            ["grant_type"] = "refresh_token",
        };
        if (!string.IsNullOrWhiteSpace(scopes))
        {
            parameters["scope"] = scopes;
        }

        return await RequestTokenAsync(tokenUrl, parameters, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Validates the OAuth2 callback query: provider <c>error</c> parameters first, then the CSRF
    /// <c>state</c> (constant-time compare, exact match), then the presence of a non-empty <c>code</c>.
    /// </summary>
    /// <exception cref="OAuth2Exception">Whenever validation fails.</exception>
    public static string ExtractValidatedAuthCode(Uri callbackUri, string expectedState)
    {
        ArgumentNullException.ThrowIfNull(callbackUri);
        ArgumentException.ThrowIfNullOrWhiteSpace(expectedState);

        var parameters = ParseQueryString(callbackUri.Query);
        if (parameters.Count == 0 && !string.IsNullOrEmpty(callbackUri.Fragment))
        {
            // response_mode=fragment puts the parameters after '#'. Uri.Fragment includes the '#'.
            parameters = ParseQueryString(callbackUri.Fragment);
        }

        if (parameters.TryGetValue("error_description", out var errorDescription) && !string.IsNullOrEmpty(errorDescription))
        {
            throw OAuth2Exception.TokenExchange(errorDescription);
        }

        if (parameters.TryGetValue("error", out var error) && !string.IsNullOrEmpty(error))
        {
            throw OAuth2Exception.TokenExchange(error);
        }

        if (!parameters.TryGetValue("state", out var returnedState) ||
            !FixedTimeEquals(returnedState, expectedState))
        {
            throw new OAuth2Exception(OAuth2ErrorCode.InvalidState, OAuth2Exception.DefaultMessage(OAuth2ErrorCode.InvalidState));
        }

        if (!parameters.TryGetValue("code", out var code) || string.IsNullOrEmpty(code))
        {
            throw new OAuth2Exception(OAuth2ErrorCode.MissingAuthCode, OAuth2Exception.DefaultMessage(OAuth2ErrorCode.MissingAuthCode));
        }

        return code;
    }

    /// <summary>String overload of <see cref="ExtractValidatedAuthCode(Uri, string)"/>.</summary>
    public static string ExtractValidatedAuthCode(string callbackUrl, string expectedState)
    {
        if (!Uri.TryCreate(callbackUrl, UriKind.Absolute, out var uri))
        {
            throw new OAuth2Exception(OAuth2ErrorCode.InvalidUrl, OAuth2Exception.DefaultMessage(OAuth2ErrorCode.InvalidUrl));
        }

        return ExtractValidatedAuthCode(uri, expectedState);
    }

    /// <summary>
    /// Builds the authorize URL with PKCE (S256), CSRF state and the descriptor's extra query items.
    /// </summary>
    public static Uri BuildAuthorizeUri(string clientId, OAuth2ProviderDescriptor descriptor, PkcePair pkce, string state)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clientId);
        ArgumentNullException.ThrowIfNull(descriptor);
        ArgumentException.ThrowIfNullOrWhiteSpace(state);

        if (!descriptor.AuthorizeUrl.IsAbsoluteUri ||
            (descriptor.AuthorizeUrl.Scheme != Uri.UriSchemeHttps && descriptor.AuthorizeUrl.Scheme != Uri.UriSchemeHttp))
        {
            throw new OAuth2Exception(OAuth2ErrorCode.InvalidUrl, OAuth2Exception.DefaultMessage(OAuth2ErrorCode.InvalidUrl));
        }

        var query = new List<KeyValuePair<string, string>>
        {
            new("client_id", clientId),
            new("redirect_uri", descriptor.RedirectUri),
            new("response_type", "code"),
            new("scope", descriptor.Scopes),
            new("state", state),
            new("code_challenge", pkce.CodeChallenge),
            new("code_challenge_method", "S256"),
        };
        query.AddRange(descriptor.ExtraAuthorizeQueryItems);

        var baseUrl = descriptor.AuthorizeUrl.ToString();
        var separator = baseUrl.Contains('?', StringComparison.Ordinal) ? "&" : "?";
        return new Uri(baseUrl + separator + FormUrlEncodedBody(query));
    }

    /// <summary>
    /// Encodes form parameters per <c>application/x-www-form-urlencoded</c> with a stable (ordinal key)
    /// ordering. Unreserved characters are kept as-is; everything else is percent-encoded as UTF-8, so
    /// a literal <c>+</c> always becomes <c>%2B</c> and never a space.
    /// </summary>
    public static string FormUrlEncodedBody(IEnumerable<KeyValuePair<string, string>> formParams)
    {
        ArgumentNullException.ThrowIfNull(formParams);
        var builder = new StringBuilder();
        foreach (var pair in formParams.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            if (builder.Length > 0) builder.Append('&');
            builder.Append(PercentEncode(pair.Key)).Append('=').Append(PercentEncode(pair.Value));
        }

        return builder.ToString();
    }

    /// <summary>Dictionary overload of <see cref="FormUrlEncodedBody(IEnumerable{KeyValuePair{string, string}})"/>.</summary>
    public static string FormUrlEncodedBody(IReadOnlyDictionary<string, string> formParams) =>
        FormUrlEncodedBody(formParams.AsEnumerable());

    /// <summary>Reads the first byte-safe UTF-8 string with a stable and readable percent-encoding.</summary>
    public static string PercentEncode(string value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        var builder = new StringBuilder(value.Length + 8);
        foreach (var b in Encoding.UTF8.GetBytes(value))
        {
            if ((b >= (byte)'a' && b <= (byte)'z') ||
                (b >= (byte)'A' && b <= (byte)'Z') ||
                (b >= (byte)'0' && b <= (byte)'9') ||
                b == (byte)'-' || b == (byte)'.' || b == (byte)'_' || b == (byte)'~')
            {
                builder.Append((char)b);
            }
            else
            {
                builder.Append('%').Append(b.ToString("X2", CultureInfo.InvariantCulture));
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// Parses a query string (with or without leading '?'/'#') into a case-insensitive dictionary.
    /// Duplicate keys keep the first value, mirroring the macOS `first(where:)` lookups.
    /// </summary>
    public static IReadOnlyDictionary<string, string> ParseQueryString(string? query)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(query)) return result;

        var trimmed = query.Trim();
        if (trimmed.StartsWith('?') || trimmed.StartsWith('#')) trimmed = trimmed[1..];

        foreach (var pair in trimmed.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = pair.IndexOf('=');
            var rawName = separator < 0 ? pair : pair[..separator];
            var rawValue = separator < 0 ? string.Empty : pair[(separator + 1)..];
            var name = SafeUnescape(rawName);
            if (name.Length == 0) continue;
            result.TryAdd(name, SafeUnescape(rawValue));
        }

        return result;
    }

    /// <summary>Creates an unguessable, URL-safe CSRF state value (32 random bytes, base64url).</summary>
    public static string CreateState() =>
        PkcePair.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));

    private async Task<OAuthTokenBundle> RequestTokenAsync(
        Uri tokenUrl,
        IReadOnlyDictionary<string, string> formParameters,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, tokenUrl)
        {
            Content = new StringContent(FormUrlEncodedBody(formParameters), Encoding.UTF8, "application/x-www-form-urlencoded"),
        };

        string body;
        int statusCode;
        try
        {
            using var response = await _httpClient
                .SendAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken)
                .ConfigureAwait(false);
            statusCode = (int)response.StatusCode;
            body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when ((ex is HttpRequestException or TaskCanceledException) && !cancellationToken.IsCancellationRequested)
        {
            throw OAuth2Exception.TokenExchange($"the token endpoint could not be reached ({ex.Message})");
        }

        if (statusCode is < 200 or >= 300)
        {
            throw OAuth2Exception.TokenExchange(string.IsNullOrWhiteSpace(body) ? $"HTTP {statusCode}" : body);
        }

        TokenEndpointResponse? decoded;
        try
        {
            decoded = JsonSerializer.Deserialize<TokenEndpointResponse>(body, SukunJson.Options);
        }
        catch (JsonException)
        {
            throw OAuth2Exception.TokenExchange("the token endpoint returned a malformed JSON response");
        }

        if (decoded is null || string.IsNullOrWhiteSpace(decoded.AccessToken))
        {
            throw OAuth2Exception.TokenExchange("the token endpoint response did not include an access token");
        }

        var lifetime = decoded.ExpiresIn is > 0 ? decoded.ExpiresIn.Value : 3600;
        return new OAuthTokenBundle
        {
            AccessToken = decoded.AccessToken,
            RefreshToken = string.IsNullOrWhiteSpace(decoded.RefreshToken) ? null : decoded.RefreshToken,
            ExpiresAt = DateTime.UtcNow.AddSeconds(lifetime),
        };
    }

    private static bool RedirectUrisMatch(string expected, string actual)
    {
        if (string.Equals(expected.TrimEnd('/'), actual.TrimEnd('/'), StringComparison.OrdinalIgnoreCase)) return true;
        return Uri.TryCreate(expected, UriKind.Absolute, out var expectedUri) &&
               Uri.TryCreate(actual, UriKind.Absolute, out var actualUri) &&
               Uri.Compare(
                   expectedUri,
                   actualUri,
                   UriComponents.Scheme | UriComponents.Host | UriComponents.Port | UriComponents.Path,
                   UriFormat.UriEscaped,
                   StringComparison.OrdinalIgnoreCase) == 0;
    }

    private static bool FixedTimeEquals(string left, string right)
    {
        if (left.Length != right.Length) return false;
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(left),
            Encoding.UTF8.GetBytes(right));
    }

    private static string SafeUnescape(string value)
    {
        if (value.Length == 0) return string.Empty;
        try
        {
            return Uri.UnescapeDataString(value.Replace('+', ' '));
        }
        catch (UriFormatException)
        {
            return value;
        }
    }

    private sealed class TokenEndpointResponse
    {
        [JsonPropertyName("access_token")]
        public string AccessToken { get; init; } = string.Empty;

        [JsonPropertyName("refresh_token")]
        public string? RefreshToken { get; init; }

        [JsonPropertyName("expires_in")]
        public int? ExpiresIn { get; init; }

        [JsonPropertyName("token_type")]
        public string? TokenType { get; init; }
    }
}

// MARK: - Shared authorized HTTP client

/// <summary>Result of an authorized GET, including the conditional-request metadata used for caching.</summary>
public sealed record AuthorizedHttpResult(
    string Body,
    int StatusCode,
    string? ETag,
    DateTimeOffset? LastModified,
    TimeSpan? RetryAfter)
{
    /// <summary>True for 2xx responses.</summary>
    public bool IsSuccess => StatusCode is >= 200 and < 300;

    /// <summary>True when a conditional GET was answered with <c>304 Not Modified</c>.</summary>
    public bool IsNotModified => StatusCode == 304;
}

/// <summary>An authorized HTTP failure carrying the status code and raw response body.</summary>
public sealed class AuthorizedHttpException : Exception
{
    /// <summary>Logical domain of the call (for example <c>MicrosoftGraphService</c>).</summary>
    public string ErrorDomain { get; }

    /// <summary>HTTP status code, or -1 when no response was received.</summary>
    public int StatusCode { get; }

    /// <summary>Raw response body (never contains the bearer token).</summary>
    public string ResponseBody { get; }

    public AuthorizedHttpException(string errorDomain, int statusCode, string responseBody)
        : base($"{errorDomain} API error ({statusCode}): {responseBody}")
    {
        ErrorDomain = errorDomain;
        StatusCode = statusCode;
        ResponseBody = responseBody;
    }
}

/// <summary>
/// Shared bearer-token GET helper (the Windows port of Swift's <c>AuthorizedHTTPClient</c>).
/// Requests are always asynchronous and every call accepts a <see cref="CancellationToken"/>.
/// </summary>
public static class AuthorizedHttpClient
{
    /// <summary>Default error domain used when the caller does not supply one.</summary>
    public const string DefaultErrorDomain = "Sukun";

    /// <summary>
    /// Sends an authorized GET and returns the raw result without throwing on HTTP error statuses.
    /// The caller owns the returned result; the response is fully buffered before returning.
    /// </summary>
    public static async Task<AuthorizedHttpResult> GetRawAsync(
        Uri url,
        string bearerToken,
        IReadOnlyDictionary<string, string>? extraHeaders = null,
        HttpClient? httpClient = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(url);
        ArgumentException.ThrowIfNullOrWhiteSpace(bearerToken);

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        var hasAccept = extraHeaders is not null &&
                        extraHeaders.Keys.Any(static key => string.Equals(key, "Accept", StringComparison.OrdinalIgnoreCase));
        if (!hasAccept) request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (extraHeaders is not null)
        {
            foreach (var header in extraHeaders)
            {
                request.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }
        }

        return await SendRawAsync(request, bearerToken, httpClient, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Sends a prepared request with a bearer token and buffers the response. Never throws for HTTP
    /// status codes; network failures surface as <see cref="HttpRequestException"/>.
    /// </summary>
    public static async Task<AuthorizedHttpResult> SendRawAsync(
        HttpRequestMessage request,
        string bearerToken,
        HttpClient? httpClient = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(bearerToken);

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
        using var response = await (httpClient ?? IntegrationsHttpClient.Shared)
            .SendAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken)
            .ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        return new AuthorizedHttpResult(
            body,
            (int)response.StatusCode,
            response.Headers.ETag?.Tag,
            response.Content.Headers.LastModified,
            ReadRetryAfter(response));
    }

    /// <summary>
    /// Authorized GET that throws <see cref="AuthorizedHttpException"/> on non-success statuses.
    /// Pass <paramref name="allowNotModified"/> for conditional requests that expect a 304.
    /// </summary>
    public static async Task<AuthorizedHttpResult> GetAsync(
        Uri url,
        string bearerToken,
        IReadOnlyDictionary<string, string>? extraHeaders = null,
        string errorDomain = DefaultErrorDomain,
        HttpClient? httpClient = null,
        bool allowNotModified = false,
        CancellationToken cancellationToken = default)
    {
        var result = await GetRawAsync(url, bearerToken, extraHeaders, httpClient, cancellationToken).ConfigureAwait(false);
        if (!result.IsSuccess && !(allowNotModified && result.IsNotModified))
        {
            throw new AuthorizedHttpException(errorDomain, result.StatusCode, result.Body);
        }

        return result;
    }

    private static TimeSpan? ReadRetryAfter(HttpResponseMessage response)
    {
        var retryAfter = response.Headers.RetryAfter;
        if (retryAfter?.Delta is { } delta) return delta;
        if (retryAfter?.Date is { } date)
        {
            var wait = date - DateTimeOffset.UtcNow;
            return wait > TimeSpan.Zero ? wait : TimeSpan.Zero;
        }

        return null;
    }
}

/// <summary>
/// Process-wide shared <see cref="HttpClient"/> for every Sukun integration call. A single instance keeps
/// the connection pool warm and the user-agent consistent; callers must never dispose it.
/// </summary>
public static class IntegrationsHttpClient
{
    /// <summary>User agent sent on every outbound integration request.</summary>
    public const string UserAgent = "Sukun/1.0 (Windows; calendar+presence integration)";

    private static readonly Lazy<HttpClient> SharedClient =
        new(static () => Create(), LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>The shared client. Do not dispose.</summary>
    public static HttpClient Shared => SharedClient.Value;

    /// <summary>Creates a configured client (for tests or isolated scopes).</summary>
    public static HttpClient Create(TimeSpan? timeout = null)
    {
        var handler = new SocketsHttpHandler
        {
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            AutomaticDecompression = DecompressionMethods.All,
            ConnectTimeout = TimeSpan.FromSeconds(10),
            AllowAutoRedirect = true,
            MaxAutomaticRedirections = 5,
        };

        var client = new HttpClient(handler, disposeHandler: true)
        {
            Timeout = timeout ?? TimeSpan.FromSeconds(30),
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return client;
    }
}

// MARK: - Shared ISO-8601 parsing

/// <summary>
/// Thread-safe shared ISO-8601 / Microsoft Graph timestamp parser (port of Swift's
/// <c>SharedISO8601Parser</c>). Every returned value is an absolute <see cref="DateTimeKind.Utc"/> instant.
/// </summary>
public sealed class SharedIso8601Parser
{
    /// <summary>Process-wide shared instance.</summary>
    public static SharedIso8601Parser Shared { get; } = new();

    private SharedIso8601Parser()
    {
    }

    /// <summary>
    /// Formats an instant as Graph's `startDateTime`/`endDateTime` value. Local times are converted to UTC;
    /// a <see cref="DateTimeKind.Unspecified"/> value is treated as already being UTC.
    /// </summary>
    public string FormatInternetDateTime(DateTime value)
    {
        var utc = value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
        };
        return utc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Parses Graph/ISO-8601 timestamps, including 7-digit fractional seconds and a trailing <c>Z</c>.
    /// When the string omits a zone, it is read as UTC only if <paramref name="assumeUtcWhenZoneOmitted"/>
    /// is true (matching the macOS behaviour).
    /// </summary>
    public bool TryParseFlexibleTimestamp(string? raw, bool assumeUtcWhenZoneOmitted, out DateTime utc)
    {
        utc = default;
        if (string.IsNullOrWhiteSpace(raw)) return false;

        var text = raw.Trim();
        if (!assumeUtcWhenZoneOmitted && !HasExplicitOffset(text)) return false;

        if (DateTimeOffset.TryParse(
                text,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out var parsed))
        {
            utc = DateTime.SpecifyKind(parsed.UtcDateTime, DateTimeKind.Utc);
            return true;
        }

        return false;
    }

    /// <summary>Nullable convenience wrapper around <see cref="TryParseFlexibleTimestamp"/>.</summary>
    public DateTime? ParseFlexibleTimestamp(string? raw, bool assumeUtcWhenZoneOmitted = false) =>
        TryParseFlexibleTimestamp(raw, assumeUtcWhenZoneOmitted, out var utc) ? utc : null;

    private static bool HasExplicitOffset(string text)
    {
        var timeIndex = text.IndexOf('T');
        if (timeIndex < 0) return false;

        var timePart = text[(timeIndex + 1)..].TrimEnd();
        if (timePart.EndsWith('Z') || timePart.EndsWith('z')) return true;

        // Look for +hh:mm / -hhmm after the time component (never the date's hyphens).
        for (var i = 1; i < timePart.Length; i++)
        {
            if (timePart[i] is '+' or '-' &&
                (timePart[i - 1] == ':' || timePart[i - 1] == '.' || char.IsDigit(timePart[i - 1])))
            {
                return true;
            }
        }

        return false;
    }
}
