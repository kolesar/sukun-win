using Sukun.Core;
using Sukun.Core.Integrations;

namespace Sukun.App.Services;

/// <summary>
/// Connects the app shell to the Core integration layer: ICS subscriptions, Microsoft 365 (Graph)
/// sign-in, Teams presence, and the merged calendar snapshot the context engine consumes.
/// </summary>
public sealed class IntegrationBridge : IIntegrationBridge, IDisposable
{
    private readonly PersistenceStore _store;
    private readonly AppHost _host;
    private readonly MicrosoftGraphAuth _auth;
    private readonly MicrosoftGraphService _graph;
    private readonly IcsCalendarProvider _ics;
    private readonly CalendarAggregator _aggregator;
    private readonly CalendarSourceAdapter _source;

    public IntegrationBridge(PersistenceStore store, AppHost host)
    {
        _store = store;
        _host = host;

        _auth = new MicrosoftGraphAuth(new DpapiTokenStore(Path.Combine(store.DirectoryPath, "tokens")));
        _graph = new MicrosoftGraphService();
        _ics = new IcsCalendarProvider(cacheDirectory: Path.Combine(store.DirectoryPath, "ics-cache"));
        _aggregator = new CalendarAggregator(_ics, _graph, _auth);
        _source = new CalendarSourceAdapter(this);

        if (!_auth.IsConnected)
        {
            store.State.Integrations.MicrosoftGraph.MarkSignedOut();
        }
    }

    private IntegrationPreferences Preferences => _store.State.Integrations;

    public bool IsMicrosoftConnected =>
        Preferences.MicrosoftGraph.IsConnected && _auth.IsConnected;

    public IReadOnlyList<(string Name, string Url)> Subscriptions =>
        Preferences.IcsSubscriptions
            .Select(s => (s.Name, s.Url))
            .ToList();

    public ICalendarSource? CalendarSource => _source;

    public async Task<bool> ConnectMicrosoftAsync()
    {
        var clientId = _host.Preferences.MsClientId;
        var tenant = _host.Preferences.MsTenantId;
        if (string.IsNullOrWhiteSpace(clientId)) return false;

        try
        {
            var bundle = await _auth.SignInAsync(clientId, tenant).ConfigureAwait(false);
            string? displayName = null;
            string? email = null;
            try
            {
                var profile = await _graph.FetchProfileAsync(bundle.AccessToken).ConfigureAwait(false);
                displayName = profile.DisplayName;
                email = profile.Mail ?? profile.UserPrincipalName;
            }
            catch
            {
                // Profile is a nicety; the tokens are what matter.
            }

            Preferences.MicrosoftGraph.ClientId = clientId;
            Preferences.MicrosoftGraph.TenantId = tenant;
            Preferences.MicrosoftGraph.MarkConnected(displayName, email);
            _host.Preferences.UseMicrosoft365 = true;
            _store.MarkDirty();
            _host.Save();
            return true;
        }
        catch (Exception)
        {
            Preferences.MicrosoftGraph.MarkSyncFailed("Sign-in did not complete.");
            _store.MarkDirty();
            return false;
        }
    }

    public void AddSubscription(string name, string url)
    {
        Preferences.AddSubscription(name, url);
        _store.MarkDirty();
        _host.Save();
    }

    public async Task<IReadOnlyList<CalendarEventSummary>> FetchEventsAsync(
        DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken)
    {
        var aggregate = await _aggregator.RefreshAsync(
            Preferences, _host.Preferences, DateTime.UtcNow, cancellationToken).ConfigureAwait(false);
        _store.MarkDirty();
        return aggregate.All;
    }

    public async Task<TeamsPresenceSnapshot?> GetPresenceAsync(CancellationToken cancellationToken)
    {
        if (!IsMicrosoftConnected) return null;
        var token = await _auth.ValidAccessTokenAsync(
            _host.Preferences.MsClientId, _host.Preferences.MsTenantId, cancellationToken).ConfigureAwait(false);
        if (token is null) return null;
        try
        {
            return await _graph.FetchTeamsPresenceAsync(token, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            return null;
        }
    }

    public void Dispose()
    {
        _aggregator.Dispose();
        _ics.Dispose();
        _auth.Dispose();
    }

    private sealed class CalendarSourceAdapter : ICalendarSource
    {
        private readonly IntegrationBridge _bridge;
        public CalendarSourceAdapter(IntegrationBridge bridge) => _bridge = bridge;
        public string Name => "Windows calendar bridge";
        public Task<IReadOnlyList<CalendarEventSummary>> GetEventsAsync(
            DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken) =>
            _bridge.FetchEventsAsync(fromUtc, toUtc, cancellationToken);
    }
}
