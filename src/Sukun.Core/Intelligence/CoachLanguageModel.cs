using System.Globalization;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace Sukun.Core;

/// <summary>Raised when a coach provider cannot complete a request (unreachable, HTTP error, bad payload).</summary>
public sealed class CoachModelException : Exception
{
    public CoachModelException(string message) : base(message) { }
    public CoachModelException(string message, Exception inner) : base(message, inner) { }
}

/// <summary>
/// Provider abstraction that replaces macOS <c>FoundationModels</c>. Implementations must never
/// block a UI thread, must honour <see cref="CancellationToken"/>, and may throw
/// <see cref="CoachModelException"/> when the model is unavailable; the service always degrades to
/// deterministic output instead of surfacing provider failures.
/// </summary>
public interface ICoachLanguageModel
{
    /// <summary>Stable provider id used for settings/telemetry (for example "deterministic").</summary>
    string ProviderId { get; }

    /// <summary>Human-readable provider label for the Insights panel.</summary>
    string DisplayName { get; }

    /// <summary>True when the provider needs HTTP access; deterministic providers return false.</summary>
    bool RequiresNetwork { get; }

    /// <summary>Cheap readiness probe (cached by network providers). Never throws.</summary>
    Task<CoachAvailabilityState> CheckAvailabilityAsync(CancellationToken cancellationToken = default);

    /// <summary>Streams incremental reply deltas for a multi-turn chat request.</summary>
    IAsyncEnumerable<string> StreamAsync(CoachRequest request, CancellationToken cancellationToken = default);

    /// <summary>Completes a single request and returns the full text.</summary>
    Task<string> CompleteAsync(CoachRequest request, CancellationToken cancellationToken = default);
}

/// <summary>
/// Creates the configured coach provider. Ids other than the deterministic aliases resolve to an
/// OpenAI-compatible HTTP provider that works with Ollama (<c>http://localhost:11434/v1</c>),
/// LM Studio, llama.cpp, vLLM, and hosted OpenAI-compatible endpoints.
/// </summary>
public static class CoachModelFactory
{
    /// <summary>Provider id for the offline rule-based coach.</summary>
    public const string DeterministicProviderId = "deterministic";

    /// <summary>Provider id that probes for a local OpenAI-compatible runtime at call time.</summary>
    public const string AutomaticProviderId = "auto";

    /// <summary>Aliases accepted for the deterministic provider.</summary>
    public static IReadOnlyList<string> DeterministicAliases { get; } = new[]
    {
        "deterministic", "none", "off", "rules", "local-rules",
    };

    /// <summary>True when the supplied provider id selects the deterministic coach.</summary>
    public static bool IsAutomatic(string? providerId) =>
        string.Equals((providerId ?? string.Empty).Trim(), AutomaticProviderId, StringComparison.OrdinalIgnoreCase)
        || string.Equals((providerId ?? string.Empty).Trim(), "automatic", StringComparison.OrdinalIgnoreCase);

    public static bool IsDeterministic(string? providerId)
    {
        if (string.IsNullOrWhiteSpace(providerId)) return true;
        var normalized = providerId.Trim().ToLowerInvariant();
        return DeterministicAliases.Contains(normalized);
    }

    /// <summary>Creates a provider from explicit options (defaults to deterministic).</summary>
    public static ICoachLanguageModel Create(CoachProviderOptions? options = null, HttpMessageHandler? handler = null)
    {
        options ??= new CoachProviderOptions();
        if (IsAutomatic(options.ProviderId)) return new DiscoveringCoachModel(options, handler);
        return IsDeterministic(options.ProviderId)
            ? new DeterministicCoachModel()
            : new OpenAiCompatibleCoachModel(options, handler);
    }

    /// <summary>Creates the provider described by the user's persisted preferences.</summary>
    public static ICoachLanguageModel Create(ErgonomicPreferences preferences, HttpMessageHandler? handler = null)
    {
        preferences ??= new ErgonomicPreferences();
        var options = CoachProviderOptions.FromPreferences(preferences);
        if (!preferences.UseOnDeviceCoach) options = options with { ProviderId = DeterministicProviderId };
        return Create(options, handler);
    }
}

/// <summary>
/// Resolves the best available local OpenAI-compatible runtime on first use (Ollama, Foundry Local,
/// LM Studio, llama.cpp, or a configured localhost endpoint). This is not a deterministic substitute:
/// when a model is present, every chat/recommendation/reflection call is delegated to it. Only when
/// no model is installed does the facade retain the guided fallback, and the availability label says so.
/// </summary>
public sealed class DiscoveringCoachModel : ICoachLanguageModel, IDisposable
{
    private readonly CoachProviderOptions _options;
    private readonly HttpMessageHandler? _handler;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private ICoachLanguageModel? _inner;
    private CoachDiscoveryResult? _discovery;
    private DateTime _checkedAt = DateTime.MinValue;
    private bool _disposed;

    public DiscoveringCoachModel(CoachProviderOptions options, HttpMessageHandler? handler = null)
    {
        _options = options ?? new CoachProviderOptions();
        _handler = handler;
    }

    public string ProviderId => CoachModelFactory.AutomaticProviderId;
    public string DisplayName => _discovery is null
        ? "Automatic local AI"
        : $"{_discovery.DisplayName} · {_discovery.Model}";
    public bool RequiresNetwork => true;

    public async Task<CoachAvailabilityState> CheckAvailabilityAsync(CancellationToken cancellationToken = default)
    {
        var model = await ResolveAsync(cancellationToken).ConfigureAwait(false);
        return model is null
            ? CoachAvailabilityState.Unavailable(
                "No local language model found. Install Ollama or Foundry Local, or choose the guided coach.")
            : CoachAvailabilityState.Available($"{DisplayName} ready");
    }

    public async Task<string> CompleteAsync(CoachRequest request, CancellationToken cancellationToken = default)
    {
        var model = await ResolveAsync(cancellationToken).ConfigureAwait(false)
                    ?? throw new CoachModelException(
                        "No local language model is available. Install Ollama or Foundry Local, then try again.");
        return await model.CompleteAsync(request, cancellationToken).ConfigureAwait(false);
    }

    public async IAsyncEnumerable<string> StreamAsync(
        CoachRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var model = await ResolveAsync(cancellationToken).ConfigureAwait(false)
                    ?? throw new CoachModelException(
                        "No local language model is available. Install Ollama or Foundry Local, then try again.");
        await foreach (var chunk in model.StreamAsync(request, cancellationToken).WithCancellation(cancellationToken)
                           .ConfigureAwait(false))
        {
            yield return chunk;
        }
    }

    private async Task<ICoachLanguageModel?> ResolveAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_inner is not null && DateTime.UtcNow - _checkedAt < TimeSpan.FromSeconds(30)) return _inner;
            if (_inner is null && _discovery is null && DateTime.UtcNow - _checkedAt < TimeSpan.FromSeconds(10))
            {
                return null;
            }

            _discovery = await CoachEndpointDiscovery
                .DiscoverAsync(_handler, _options.Endpoint, cancellationToken)
                .ConfigureAwait(false);
            _checkedAt = DateTime.UtcNow;
            if (_discovery is null)
            {
                (_inner as IDisposable)?.Dispose();
                _inner = null;
                return null;
            }

            var resolved = _options with
            {
                ProviderId = _discovery.ProviderId,
                Endpoint = _discovery.Endpoint,
                Model = _discovery.Model,
            };
            if (_inner is not null)
            {
                if (string.Equals(_inner.ProviderId, _discovery.ProviderId, StringComparison.Ordinal)
                    && _inner.DisplayName.Contains(_discovery.Model, StringComparison.Ordinal))
                {
                    return _inner;
                }
                (_inner as IDisposable)?.Dispose();
            }
            _inner = new OpenAiCompatibleCoachModel(resolved, _handler);
            return _inner;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        (_inner as IDisposable)?.Dispose();
        _gate.Dispose();
    }
}
/// <summary>
/// Offline, rule-based coach. It never performs network I/O and answers from the live local
/// snapshot and the six tool dispatchers, using the same intent ladder, body-region detection,
/// pause-duration parsing, and calm non-guilt tone as the macOS deterministic fallback.
/// </summary>
public sealed class DeterministicCoachModel : ICoachLanguageModel
{
    private static readonly TimeSpan NoDelay = TimeSpan.Zero;

    public string ProviderId => CoachModelFactory.DeterministicProviderId;
    public string DisplayName => "Deterministic coach (offline, rule-based)";
    public bool RequiresNetwork => false;

    /// <inheritdoc />
    public Task<CoachAvailabilityState> CheckAvailabilityAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(CoachAvailabilityState.Available("Deterministic coach ready"));

    /// <inheritdoc />
    public async Task<string> CompleteAsync(CoachRequest request, CancellationToken cancellationToken = default)
    {
        var answer = await ComposeAsync(request, cancellationToken).ConfigureAwait(false);
        return answer;
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<string> StreamAsync(
        CoachRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var answer = await ComposeAsync(request, cancellationToken).ConfigureAwait(false);
        foreach (var chunk in Chunk(answer))
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return chunk;
            await Task.Delay(NoDelay, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<string> ComposeAsync(CoachRequest request, CancellationToken cancellationToken)
    {
        var question = LastUserText(request);
        if (question.Length == 0) return CoachPrompts.EmptyQuestionReply;

        var lower = question.ToLowerInvariant();
        var live = request.LiveContext;

        // 1. Prayer First queries.
        if (ContainsAny(lower, CoachPhrases.PrayerKeywords))
        {
            var tool = await CallToolAsync(
                request, CoachToolCatalog.InspectPrayerScheduleName,
                new Dictionary<string, object?> { ["detail"] = "next prayer and today's times" }, cancellationToken)
                .ConfigureAwait(false);
            return tool ?? ComposePrayerAnswer(live);
        }

        // 2. Pause / busy commands.
        if (lower.Contains("pause", StringComparison.Ordinal)
            || lower.Contains("busy", StringComparison.Ordinal)
            || lower.Contains("deep focus", StringComparison.Ordinal)
            || lower.Contains("mute", StringComparison.Ordinal))
        {
            var minutes = CoachPhrases.ExtractMinutes(lower) ?? 60;
            var tool = await CallToolAsync(
                request, CoachToolCatalog.PauseBreaksName,
                new Dictionary<string, object?> { ["minutes"] = minutes }, cancellationToken)
                .ConfigureAwait(false);
            return tool ?? CoachSummaries.Pause(minutes);
        }

        // 3. Direct stretch / eye relief launch.
        var wantsActionNow = lower.Contains("stretch", StringComparison.Ordinal)
                             || lower.Contains("relief", StringComparison.Ordinal)
                             || lower.Contains("start", StringComparison.Ordinal)
                             || lower.Contains("reset", StringComparison.Ordinal)
                             || lower.Contains("now", StringComparison.Ordinal);
        if (wantsActionNow && CoachPhrases.DetectBodyRegion(lower) is BodyRegion region)
        {
            var tool = await CallToolAsync(
                request, CoachToolCatalog.StartStretchForRegionName,
                new Dictionary<string, object?> { ["region"] = region.ToRaw() }, cancellationToken)
                .ConfigureAwait(false);
            if (tool is not null) return tool;
            var exercise = CoachExercisePlanner.SelectForRegion(region);
            var builder = new StringBuilder();
            AppendSentence(builder, CoachSummaries.StretchRequest(region, exercise));
            AppendSentence(builder, ComposeSuggestion(live));
            return builder.ToString();
        }

        // 4. Calendar / schedule queries.
        if (lower.Contains("schedule", StringComparison.Ordinal)
            || lower.Contains("calendar", StringComparison.Ordinal)
            || lower.Contains("meeting", StringComparison.Ordinal)
            || lower.Contains("afternoon", StringComparison.Ordinal)
            || lower.Contains("gap", StringComparison.Ordinal))
        {
            var tool = await CallToolAsync(
                request, CoachToolCatalog.InspectScheduleName,
                new Dictionary<string, object?> { ["purpose"] = "find the best break window" }, cancellationToken)
                .ConfigureAwait(false);
            return tool ?? ComposeScheduleAnswer(live);
        }

        // 5. Stats / rhythm queries.
        if (lower.Contains("stat", StringComparison.Ordinal)
            || lower.Contains("today", StringComparison.Ordinal)
            || lower.Contains("progress", StringComparison.Ordinal)
            || lower.Contains("habit", StringComparison.Ordinal)
            || lower.Contains("rhythm", StringComparison.Ordinal))
        {
            var tool = await CallToolAsync(
                request, CoachToolCatalog.InspectErgonomicStatsName,
                new Dictionary<string, object?> { ["detail"] = "today's movement rhythm" }, cancellationToken)
                .ConfigureAwait(false);
            return tool ?? ComposeStatsAnswer(live);
        }

        // 6. Focus / discomfort note update.
        if (ContainsAny(lower, CoachPhrases.BodyKeywords))
        {
            var tool = await CallToolAsync(
                request, CoachToolCatalog.UpdateFocusNoteName,
                new Dictionary<string, object?> { ["note"] = question }, cancellationToken)
                .ConfigureAwait(false);
            var acknowledgement = tool ?? CoachSummaries.FocusNoteApplied(question);
            if (live is null) return acknowledgement;
            var noteBuilder = new StringBuilder();
            AppendSentence(noteBuilder, acknowledgement);
            AppendSentence(noteBuilder, ComposeSuggestion(live));
            return noteBuilder.ToString();
        }

        // 7. General grounded coaching (the macOS catch-all, made specific).
        return await ComposeGeneralAsync(request, live, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<string> ComposeGeneralAsync(
        CoachRequest request,
        CoachLiveContext? live,
        CancellationToken cancellationToken)
    {
        var statsText = await CallToolAsync(
            request, CoachToolCatalog.InspectErgonomicStatsName,
            new Dictionary<string, object?> { ["detail"] = "today's movement rhythm" }, cancellationToken)
            .ConfigureAwait(false);
        var scheduleText = await CallToolAsync(
            request, CoachToolCatalog.InspectScheduleName,
            new Dictionary<string, object?> { ["purpose"] = "find the best break window" }, cancellationToken)
            .ConfigureAwait(false);

        if (statsText is null && scheduleText is null && live is null) return CoachPrompts.GeneralFallbackReply;

        var builder = new StringBuilder();
        if (statsText is not null)
        {
            AppendSentence(builder, statsText);
        }
        else if (live is not null)
        {
            AppendSentence(builder, ComposeStatusLine(live));
            AppendSentence(builder, ComposeStatsAnswer(live));
        }

        var scheduleLine = scheduleText ?? (live is not null ? ComposeScheduleLine(live) : null);
        AppendSentence(builder, scheduleLine);

        if (live is not null)
        {
            if (!string.IsNullOrWhiteSpace(live.UserNote))
            {
                AppendSentence(builder, $"I'll keep \"{live.UserNote.Trim()}\" in mind.");
            }
            AppendSentence(builder, ComposeSuggestion(live));
        }

        var text = builder.ToString().Trim();
        return text.Length == 0 ? CoachPrompts.GeneralFallbackReply : text;
    }

    /// <summary>Appends a sentence with normalized spacing and a closing period when missing.</summary>
    private static void AppendSentence(StringBuilder builder, string? sentence)
    {
        var trimmed = (sentence ?? string.Empty).Trim();
        if (trimmed.Length == 0) return;
        if (builder.Length > 0) builder.Append(' ');
        builder.Append(trimmed);
        var last = trimmed[^1];
        if (last is not ('.' or '!' or '?' or ':' or ';' or '…')) builder.Append('.');
    }

    private static async Task<string?> CallToolAsync(
        CoachRequest request,
        string toolName,
        Dictionary<string, object?> arguments,
        CancellationToken cancellationToken)
    {
        var dispatcher = request.ToolDispatcher;
        if (dispatcher is null) return null;
        try
        {
            var call = CoachToolCall.FromArguments(toolName, arguments);
            var result = await dispatcher.InvokeAsync(call, cancellationToken).ConfigureAwait(false);
            if (result.IsError || string.IsNullOrWhiteSpace(result.Output)) return null;
            return result.Output.Trim();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string ComposePrayerAnswer(CoachLiveContext? live)
    {
        if (live?.Prayer is null && live?.PrayerSchedule is null)
        {
            return "Prayer First isn't configured yet, so I don't have prayer times to plan around.";
        }
        return CoachSummaries.Prayer(live!.Prayer, live.PrayerSchedule);
    }

    private static string ComposeScheduleAnswer(CoachLiveContext? live) =>
        live is null ? CoachPrompts.NoScheduleContextReply : CoachSummaries.Schedule(live.Schedule, live.Now);

    private static string ComposeStatsAnswer(CoachLiveContext? live)
    {
        if (live is null) return "I don't have today's ergonomic numbers yet.";
        return CoachSummaries.Stats(live.Stats, live.History, live.Adaptation, live.Now, live.WorkCategory,
            (live.Schedule ?? ScheduleInsight.Empty).ActiveMeetingLoad ?? (live.Schedule ?? ScheduleInsight.Empty).UpcomingMaxLoad);
    }

    private static string ComposeStatusLine(CoachLiveContext live)
    {
        var category = live.WorkCategory.DisplayName().ToLowerInvariant();
        var app = string.IsNullOrWhiteSpace(live.FrontmostAppName) ? string.Empty : $" ({live.FrontmostAppName})";
        return $"You're {live.Mode.StatusTitle.ToLowerInvariant()} {PeriodPhrase(live.Now)}, mostly on {category}{app}.";
    }

    private static string ComposeScheduleLine(CoachLiveContext live)
    {
        var schedule = live.Schedule ?? ScheduleInsight.Empty;

        if (schedule.NextMeetingTitle is { Length: > 0 } title && schedule.MinutesUntilNextMeeting is int minutes)
        {
            var text = new StringBuilder($"\"{title}\" starts in {minutes}m.");
            if (schedule.IsMeetingMarathonImminent)
            {
                text.Append($" That opens {schedule.UpcomingMarathonMinutes}m of back-to-back meetings, so a reset before it is the easiest win.");
            }
            else if (schedule.AvailableGapMinutes is int gap)
            {
                text.Append(gap switch
                {
                    >= 15 => $" The {gap}m gap fits a short walk or a full stretch.",
                    >= 7 => $" The {gap}m gap fits one quick seated stretch.",
                    _ => " Only a single seated reset fits before it.",
                });
            }
            return text.ToString();
        }

        if (!string.IsNullOrWhiteSpace(schedule.SummaryBanner))
        {
            return schedule.SummaryBanner!.Trim().TrimEnd('.') + ".";
        }

        return "Your calendar is clear for the next few hours, so you can choose when to move.";
    }

    private static string ComposeSuggestion(CoachLiveContext? live)
    {
        if (live is null) return string.Empty;
        var context = CoachExercisePlanner.FromLive(live, BreakKind.MicroStretch, "A calm reset between tasks.");
        var exercise = CoachExercisePlanner.Select(context);
        var schedule = live.Schedule ?? ScheduleInsight.Empty;

        string rationale;
        if (schedule.IsHighCognitiveLoadContext)
        {
            rationale = "decompress high-focus work";
        }
        else if (live.Stats.ContinuousSittingSeconds >= 5400)
        {
            rationale = "break up a long sitting streak";
        }
        else
        {
            var recent = (live.Stats.RecentRegions ?? new List<BodyRegion>())
                .Select(r => r.DisplayName().ToLowerInvariant())
                .Distinct()
                .Take(3)
                .ToList();
            rationale = recent.Count > 0
                ? $"balance the {string.Join(" and ", recent)} work you've been doing"
                : "reset posture between tasks";
        }

        return exercise.BreakKind == BreakKind.WalkingBreak
            ? $"A short circulation walk ({(exercise.DurationSeconds + 59) / 60}m) would help {rationale}."
            : $"A calm {exercise.DurationSeconds}s {exercise.Name} would help {rationale}.";
    }

    private static string PeriodPhrase(DateTime now) => CoachPrompts.TimeOfDayLabel(now) switch
    {
        "Morning" => "this morning",
        "Afternoon" => "this afternoon",
        "Evening" => "this evening",
        _ => "tonight",
    };

    private static string LastUserText(CoachRequest request)
    {
        var messages = request.Messages;
        for (var index = messages.Count - 1; index >= 0; index--)
        {
            if (messages[index].Role == CoachMessageRole.User)
            {
                return (messages[index].Content ?? string.Empty).Trim();
            }
        }
        return string.Empty;
    }

    private static bool ContainsAny(string text, IReadOnlyList<string> keywords)
    {
        foreach (var keyword in keywords)
        {
            if (text.Contains(keyword, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    private static IEnumerable<string> Chunk(string text)
    {
        // Slice at character boundaries so concatenating the deltas reproduces the reply exactly.
        const int preferredChunk = 28;
        var index = 0;
        while (index < text.Length)
        {
            var length = Math.Min(preferredChunk, text.Length - index);
            if (index + length < text.Length)
            {
                var nextSpace = text.IndexOf(' ', index + length);
                if (nextSpace > 0 && nextSpace - index < preferredChunk * 3) length = nextSpace - index + 1;
            }
            yield return text.Substring(index, length);
            index += length;
        }
    }
}

/// <summary>
/// OpenAI-compatible chat provider (Ollama at <c>http://localhost:11434/v1</c>, LM Studio,
/// llama.cpp, vLLM, or any hosted compatible API). Streams SSE deltas, optionally performs the
/// JSON tool-call round trip through an <see cref="ICoachToolDispatcher"/>, and never throws for
/// availability checks.
/// </summary>
public sealed class OpenAiCompatibleCoachModel : ICoachLanguageModel, IDisposable
{
    private const int MaxToolRounds = 3;
    private static readonly TimeSpan AvailabilityCacheDuration = TimeSpan.FromSeconds(30);

    private readonly CoachProviderOptions _options;
    private readonly HttpClient _httpClient;
    private readonly bool _ownsHttpClient;
    private readonly SemaphoreSlim _availabilityGate = new(1, 1);
    private CoachAvailabilityState? _cachedAvailability;
    private DateTime _availabilityCheckedAt = DateTime.MinValue;
    private bool _disposed;

    public OpenAiCompatibleCoachModel(CoachProviderOptions options, HttpMessageHandler? handler = null)
    {
        _options = options ?? new CoachProviderOptions();
        _ownsHttpClient = handler is null;
        _httpClient = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        _httpClient.Timeout = Timeout.InfiniteTimeSpan;
        ChatCompletionsUrl = BuildChatCompletionsUrl(_options.Endpoint);
        ModelsUrl = BuildModelsUrl(_options.Endpoint);
    }

    public string ProviderId => "openaiCompatible";
    public string DisplayName => $"{_options.Model} @ {_options.Endpoint}";
    public bool RequiresNetwork => true;

    /// <summary>Resolved <c>/chat/completions</c> URL (useful for diagnostics).</summary>
    public string ChatCompletionsUrl { get; }

    /// <summary>Resolved <c>/models</c> URL used by the readiness probe.</summary>
    public string ModelsUrl { get; }

    /// <inheritdoc />
    public async Task<CoachAvailabilityState> CheckAvailabilityAsync(CancellationToken cancellationToken = default)
    {
        if (_cachedAvailability is not null
            && DateTime.UtcNow - _availabilityCheckedAt < AvailabilityCacheDuration)
        {
            return _cachedAvailability;
        }

        await _availabilityGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_cachedAvailability is not null
                && DateTime.UtcNow - _availabilityCheckedAt < AvailabilityCacheDuration)
            {
                return _cachedAvailability;
            }

            var state = await ProbeAsync(cancellationToken).ConfigureAwait(false);
            _cachedAvailability = state;
            _availabilityCheckedAt = DateTime.UtcNow;
            return state;
        }
        finally
        {
            _availabilityGate.Release();
        }
    }

    private async Task<CoachAvailabilityState> ProbeAsync(CancellationToken cancellationToken)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(_options.HealthCheckTimeout);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, ModelsUrl);
            ApplyAuthorization(request);
            using var response = await _httpClient
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                .ConfigureAwait(false);

            if (response.IsSuccessStatusCode)
            {
                return CoachAvailabilityState.Available($"Coach ready ({_options.Model})");
            }
            var status = (int)response.StatusCode;
            if (status is 401 or 403)
            {
                return CoachAvailabilityState.Unavailable("Coach endpoint rejected the API key");
            }
            if (status is 404 or 405)
            {
                // Endpoint may be chat-only; let the first real request decide.
                return CoachAvailabilityState.Available($"Coach endpoint reachable ({_options.Model})");
            }
            return CoachAvailabilityState.Unavailable($"Coach endpoint returned HTTP {status}");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return CoachAvailabilityState.Unavailable($"Coach endpoint timed out at {_options.Endpoint}");
        }
        catch (HttpRequestException)
        {
            return CoachAvailabilityState.Unavailable($"Coach endpoint unreachable at {_options.Endpoint}");
        }
        catch (Exception ex)
        {
            return CoachAvailabilityState.Unavailable($"Coach unavailable: {ex.Message}");
        }
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<string> StreamAsync(
        CoachRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(_options.RequestTimeout);
        var token = timeoutCts.Token;

        var conversation = new List<CoachMessage>();
        if (!string.IsNullOrWhiteSpace(request.SystemPrompt))
        {
            conversation.Add(CoachMessage.System(request.SystemPrompt!));
        }
        conversation.AddRange(request.Messages);

        var emittedAny = false;
        for (var round = 0; round < MaxToolRounds; round++)
        {
            var gate = new ToolCallStreamGate();
            var reply = new StringBuilder();
            var roundFailed = false;
            var enumerator = SendRoundAsync(conversation, request, token).GetAsyncEnumerator(token);
            try
            {
                while (true)
                {
                    bool moved;
                    try
                    {
                        moved = await enumerator.MoveNextAsync().ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (token.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception)
                    {
                        roundFailed = true;
                        break;
                    }

                    if (!moved) break;
                    var delta = enumerator.Current;
                    if (string.IsNullOrEmpty(delta)) continue;
                    reply.Append(delta);
                    var emit = gate.Push(delta);
                    if (!string.IsNullOrEmpty(emit))
                    {
                        emittedAny = true;
                        yield return emit;
                    }
                }
            }
            finally
            {
                await enumerator.DisposeAsync().ConfigureAwait(false);
            }

            if (roundFailed)
            {
                if (!emittedAny) throw new CoachModelException("Coach stream failed before producing any text.");
                yield break;
            }

            var text = reply.ToString();
            if (!request.AllowToolCalls || request.ToolDispatcher is null) yield break;

            var calls = CoachToolCallParser.Parse(text);
            if (calls.Count == 0) yield break;

            var results = await ExecuteToolsAsync(calls, request.ToolDispatcher, token).ConfigureAwait(false);
            conversation.Add(CoachMessage.Assistant(text));
            conversation.Add(CoachMessage.User(BuildToolResultsMessage(results)));

            // Suppressed tool-call JSON is never shown to the user; only the final answer streams.
        }

        if (!emittedAny)
        {
            throw new CoachModelException("Coach model kept requesting tools without producing a final answer.");
        }
    }

    /// <inheritdoc />
    public async Task<string> CompleteAsync(CoachRequest request, CancellationToken cancellationToken = default)
    {
        var builder = new StringBuilder();
        await foreach (var delta in StreamAsync(request, cancellationToken).ConfigureAwait(false))
        {
            builder.Append(delta);
        }
        return builder.ToString();
    }

    private async IAsyncEnumerable<string> SendRoundAsync(
        IReadOnlyList<CoachMessage> conversation,
        CoachRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, ChatCompletionsUrl);
        httpRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        ApplyAuthorization(httpRequest);
        httpRequest.Content = new StringContent(
            BuildPayloadJson(conversation, request),
            Encoding.UTF8,
            "application/json");

        using var response = await _httpClient
            .SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            var body = await SafeReadAsync(response, cancellationToken).ConfigureAwait(false);
            throw new CoachModelException(
                $"Coach endpoint returned HTTP {(int)response.StatusCode} ({response.ReasonPhrase}). {Truncate(body, 400)}");
        }

        var mediaType = response.Content.Headers.ContentType?.MediaType;
        if (mediaType is not null && mediaType.Contains("event-stream", StringComparison.OrdinalIgnoreCase))
        {
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            while (true)
            {
                var line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                if (line is null) break;
                if (line.Length == 0) continue;
                if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;

                var data = line[5..].Trim();
                if (data.Length == 0) continue;
                if (string.Equals(data, "[DONE]", StringComparison.Ordinal)) break;

                var delta = TryExtractContent(data);
                if (!string.IsNullOrEmpty(delta)) yield return delta;
            }
        }
        else
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            var text = TryExtractContent(body);
            if (!string.IsNullOrEmpty(text)) yield return text;
        }
    }

    private string BuildPayloadJson(IReadOnlyList<CoachMessage> conversation, CoachRequest request)
    {
        var messages = new List<Dictionary<string, object?>>(conversation.Count);
        foreach (var message in conversation)
        {
            messages.Add(new Dictionary<string, object?>
            {
                ["role"] = RoleName(message.Role),
                ["content"] = message.Content ?? string.Empty,
            });
        }

        var payload = new Dictionary<string, object?>
        {
            ["model"] = _options.Model,
            ["messages"] = messages,
            ["temperature"] = request.Temperature,
            ["stream"] = true,
        };
        if (request.MaxOutputTokens is int maxTokens && maxTokens > 0)
        {
            payload["max_tokens"] = maxTokens;
        }
        return JsonSerializer.Serialize(payload, SukunJson.Options);
    }

    private static async Task<IReadOnlyList<CoachToolResult>> ExecuteToolsAsync(
        IReadOnlyList<CoachToolCall> calls,
        ICoachToolDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        var results = new List<CoachToolResult>(calls.Count);
        foreach (var call in calls)
        {
            try
            {
                results.Add(await dispatcher.InvokeAsync(call, cancellationToken).ConfigureAwait(false));
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                results.Add(CoachToolResult.Error(call.Name, ex.Message));
            }
        }
        return results;
    }

    private static string BuildToolResultsMessage(IReadOnlyList<CoachToolResult> results)
    {
        var builder = new StringBuilder();
        builder.AppendLine("Tool results (local, private):");
        foreach (var result in results)
        {
            builder.AppendLine($"{result.Name}{(result.IsError ? " (error)" : string.Empty)}:");
            builder.AppendLine(result.Output);
        }
        builder.Append("Reply to the user now in 1-2 calm, anti-guilt sentences under 45 words. Do not repeat the JSON protocol.");
        return builder.ToString();
    }

    private static string RoleName(CoachMessageRole role) => role switch
    {
        CoachMessageRole.System => "system",
        CoachMessageRole.User => "user",
        _ => "assistant",
    };

    private void ApplyAuthorization(HttpRequestMessage request)
    {
        if (!string.IsNullOrWhiteSpace(_options.ApiKey))
        {
            request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + _options.ApiKey.Trim());
        }
    }

    private static string? TryExtractContent(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        var payload = json.Trim();
        if (payload.StartsWith("data:", StringComparison.Ordinal)) payload = payload[5..].Trim();
        if (payload.Length == 0 || payload == "[DONE]") return null;

        try
        {
            using var document = JsonDocument.Parse(payload);
            var root = document.RootElement;

            if (root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("choices", out var choices)
                && choices.ValueKind == JsonValueKind.Array
                && choices.GetArrayLength() > 0)
            {
                var choice = choices[0];
                if (choice.TryGetProperty("delta", out var delta)
                    && delta.ValueKind == JsonValueKind.Object
                    && delta.TryGetProperty("content", out var deltaContent)
                    && deltaContent.ValueKind == JsonValueKind.String)
                {
                    return deltaContent.GetString();
                }
                if (choice.TryGetProperty("text", out var text)
                    && text.ValueKind == JsonValueKind.String)
                {
                    return text.GetString();
                }
                if (choice.TryGetProperty("message", out var message)
                    && message.ValueKind == JsonValueKind.Object
                    && message.TryGetProperty("content", out var messageContent)
                    && messageContent.ValueKind == JsonValueKind.String)
                {
                    return messageContent.GetString();
                }
            }

            // Ollama's native (non-/v1) stream shape.
            if (root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("message", out var ollamaMessage)
                && ollamaMessage.ValueKind == JsonValueKind.Object
                && ollamaMessage.TryGetProperty("content", out var ollamaContent)
                && ollamaContent.ValueKind == JsonValueKind.String)
            {
                return ollamaContent.GetString();
            }
        }
        catch (JsonException)
        {
            return null;
        }
        return null;
    }

    private static async Task<string> SafeReadAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            return await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    private static string Truncate(string? value, int maxLength)
    {
        var text = (value ?? string.Empty).Trim();
        return text.Length <= maxLength ? text : text[..maxLength] + "…";
    }

    private static string BuildChatCompletionsUrl(string? endpoint)
    {
        var normalized = NormalizeBaseUrl(endpoint);
        return normalized + "/chat/completions";
    }

    private static string BuildModelsUrl(string? endpoint)
    {
        var normalized = NormalizeBaseUrl(endpoint);
        return normalized + "/models";
    }

    private static string NormalizeBaseUrl(string? endpoint)
    {
        var value = string.IsNullOrWhiteSpace(endpoint)
            ? "http://localhost:11434/v1"
            : endpoint.Trim().TrimEnd('/');

        if (value.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
        {
            value = value[..^"/chat/completions".Length].TrimEnd('/');
        }

        if (Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && (uri.AbsolutePath.Length == 0 || uri.AbsolutePath == "/"))
        {
            value = value.TrimEnd('/') + "/v1";
        }
        return value;
    }

    /// <summary>True when the configured endpoint is the conventional local Ollama port.</summary>
    public bool LooksLikeLocalOllama =>
        Uri.TryCreate(_options.Endpoint, UriKind.Absolute, out var uri)
        && (uri.Host is "localhost" or "127.0.0.1" or "::1")
        && uri.Port == 11434;

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _availabilityGate.Dispose();
        if (_ownsHttpClient) _httpClient.Dispose();
    }
}

/// <summary>
/// Holds back streamed text while it could still be a JSON tool call, so users never see protocol
/// JSON. Prose is released as soon as the first non-JSON character arrives.
/// </summary>
internal sealed class ToolCallStreamGate
{
    private readonly StringBuilder _buffer = new();
    private bool _decidedToStream;
    private bool _suppressed;

    /// <summary>Returns text that is safe to show, or null while the reply may still be a tool call.</summary>
    public string? Push(string chunk)
    {
        if (_suppressed) return null;
        _buffer.Append(chunk);

        if (_decidedToStream) return chunk;

        var trimmed = _buffer.ToString().TrimStart();
        if (trimmed.Length == 0) return null;

        switch (trimmed[0])
        {
            case '{':
            case '[':
            case '`':
            case '<':
                _suppressed = true;
                return null;
            default:
                _decidedToStream = true;
                return _buffer.ToString();
        }
    }
}
