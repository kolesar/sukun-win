using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace Sukun.Core;

/// <summary>Deterministic classification outcome for one calendar title.</summary>
public sealed record EventClassificationResult(
    EventClassification Classification,
    EventLoad Load,
    string Rationale,
    IReadOnlyList<string> MatchedKeywords)
{
    /// <summary>True when the event should be treated as a high cognitive load context.</summary>
    public bool IsHighCognitiveLoad => Load == EventLoad.HighFocus;
}

/// <summary>
/// Deterministic calendar heuristics ported from the macOS EventKit bridge plus the load scoring
/// the on-device classifier used to supply. Runs without any model, so classification is always
/// available: personal/away keywords become light load, focus keywords become focus blocks, and
/// meetings are scored from high-stakes wording, attendee count, and duration.
/// </summary>
public static class CalendarEventClassifier
{
    private static readonly string[] PersonalKeywords =
    {
        "lunch", "ooo", "out of office", "pto", "vacation", "commute", "dentist", "doctor",
        "break", "walk", "gym", "workout", "holiday", "appointment", "personal", "school run",
        "pick up", "pickup", "sleep", "sick",
    };

    private static readonly string[] FocusKeywords =
    {
        "focus", "deep work", "no meetings", "heads down", "coding block", "deep dive", "writing block",
    };

    private static readonly string[] HighFocusKeywords =
    {
        "review", "board", "interview", "presentation", "demo", "workshop", "planning", "retro",
        "retrospective", "quarterly", "qbr", "all hands", "all-hands", "kickoff", "launch",
        "strategy", "roadmap", "design review", "performance", "escalation", "incident",
    };

    private static readonly string[] LightKeywords =
    {
        "standup", "stand-up", "stand up", "sync", "check-in", "check in", "checkin", "status",
        "quick", "coffee", "chat", "catch up", "catch-up", "social", "huddle", "daily", "1:1",
        "1 1", "one on one", "informal",
    };

    /// <summary>Category-only heuristic (identical rules to the macOS <c>heuristicClassification</c>).</summary>
    public static EventClassification ClassifyTitle(string? title)
    {
        var normalized = Normalize(title);
        if (normalized.Length == 0) return EventClassification.Meeting;
        if (MatchPhrases(normalized, PersonalKeywords).Count > 0) return EventClassification.PersonalOrAway;
        if (MatchPhrases(normalized, FocusKeywords).Count > 0) return EventClassification.FocusBlock;
        return EventClassification.Meeting;
    }

    /// <summary>
    /// Classifies a title and estimates cognitive load. <paramref name="attendeeCount"/> and
    /// <paramref name="durationMinutes"/> refine meeting load when keywords are inconclusive.
    /// </summary>
    public static EventClassificationResult Classify(string? title, int attendeeCount = 0, int durationMinutes = 0)
    {
        var normalized = Normalize(title);
        var matched = new List<string>();

        if (normalized.Length == 0)
        {
            return new EventClassificationResult(
                EventClassification.Meeting,
                EventLoad.Standard,
                "No usable title, so the safe meeting/standard default is kept.",
                matched);
        }

        var personal = MatchPhrases(normalized, PersonalKeywords);
        if (personal.Count > 0)
        {
            matched.AddRange(personal);
            return new EventClassificationResult(
                EventClassification.PersonalOrAway,
                EventLoad.Light,
                $"Title mentions {QuoteList(personal)}, so this is personal or away time with no break scheduled over it.",
                matched);
        }

        var focus = MatchPhrases(normalized, FocusKeywords);
        if (focus.Count > 0)
        {
            matched.AddRange(focus);
            var focusLoad = durationMinutes >= 60
                            || focus.Any(phrase => phrase is "deep work" or "deep dive" or "no meetings")
                ? EventLoad.HighFocus
                : EventLoad.Standard;
            return new EventClassificationResult(
                EventClassification.FocusBlock,
                focusLoad,
                $"Title mentions {QuoteList(focus)}, so this is a focus block ({focusLoad.ToRaw()} load).",
                matched);
        }

        var high = MatchPhrases(normalized, HighFocusKeywords);
        var light = MatchPhrases(normalized, LightKeywords);

        EventLoad load;
        string rationale;
        if (high.Count > 0)
        {
            matched.AddRange(high);
            load = EventLoad.HighFocus;
            rationale = $"Meeting with high-stakes wording {QuoteList(high)} -> highFocus.";
        }
        else if (light.Count > 0)
        {
            matched.AddRange(light);
            load = EventLoad.Light;
            rationale = $"Meeting with low-stakes wording {QuoteList(light)} -> light.";
        }
        else if (attendeeCount >= 6)
        {
            load = EventLoad.HighFocus;
            rationale = $"{attendeeCount} attendees -> highFocus.";
        }
        else if (attendeeCount >= 3)
        {
            load = EventLoad.Standard;
            rationale = $"{attendeeCount} attendees -> standard.";
        }
        else if (durationMinutes >= 90)
        {
            load = EventLoad.HighFocus;
            rationale = $"{durationMinutes}m block -> highFocus.";
        }
        else if (durationMinutes is > 0 and <= 15)
        {
            load = EventLoad.Light;
            rationale = $"{durationMinutes}m block -> light.";
        }
        else
        {
            load = EventLoad.Standard;
            rationale = "No high-stakes wording, attendee count, or duration signal -> standard.";
        }

        return new EventClassificationResult(EventClassification.Meeting, load, rationale, matched);
    }

    /// <summary>Normalizes a title into lowercase alphanumeric tokens separated by single spaces.</summary>
    public static string Normalize(string? title)
    {
        if (string.IsNullOrWhiteSpace(title)) return string.Empty;
        var builder = new StringBuilder(title.Length);
        var pendingSpace = false;
        foreach (var c in title.Trim().ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(c))
            {
                if (pendingSpace && builder.Length > 0) builder.Append(' ');
                pendingSpace = false;
                builder.Append(c);
            }
            else
            {
                pendingSpace = true;
            }
        }
        return builder.ToString();
    }

    private static IReadOnlyList<string> MatchPhrases(string normalized, IReadOnlyList<string> phrases)
    {
        var padded = " " + normalized + " ";
        var matches = new List<string>();
        foreach (var phrase in phrases)
        {
            if (padded.Contains(" " + phrase + " ", StringComparison.Ordinal)) matches.Add(phrase);
        }
        return matches;
    }

    private static string QuoteList(IReadOnlyList<string> phrases) =>
        string.Join(", ", phrases.Select(phrase => $"\"{phrase}\""));
}

/// <summary>
/// Public coach facade. Ports the macOS <c>BreakCoachService</c>: multi-turn streaming chat with
/// the six local tools, deterministic break planning, daily reflection, and private calendar
/// event classification. The deterministic provider is always available, so no call requires a
/// network and no call throws when the model is unreachable.
/// </summary>
public sealed class BreakCoachService : IDisposable
{
    /// <summary>Turns retained before the chat transcript is reset (mirrors the macOS session reset).</summary>
    public const int MaxTurnsBeforeReset = 8;

    private const int MaxCachedEventClassifications = 200;
    private const int MaxEventsPerAiBatch = 12;
    private static readonly TimeSpan AvailabilityCacheDuration = TimeSpan.FromSeconds(30);

    private readonly DeterministicCoachModel _deterministicModel = new();
    private readonly SemaphoreSlim _chatGate = new(1, 1);
    private readonly object _transcriptLock = new();
    private readonly List<CoachChatMessage> _transcript = new();
    private readonly Dictionary<string, (EventClassification Classification, EventLoad Load)> _eventClassificationCache =
        new(StringComparer.Ordinal);
    private readonly object _modelLock = new();
    private readonly bool _ownsModel;

    private ICoachLanguageModel _model;
    private int _coachTurnCount;
    private CoachAvailabilityState? _cachedAvailability;
    private DateTime _availabilityCheckedAt = DateTime.MinValue;
    private bool _disposed;

    public BreakCoachService(ICoachLanguageModel? model = null)
    {
        _model = model ?? new DeterministicCoachModel();
        _ownsModel = model is null;
    }

    /// <summary>The active provider (deterministic when the app has no local model configured).</summary>
    public ICoachLanguageModel Model
    {
        get
        {
            lock (_modelLock) return _model;
        }
    }

    /// <summary>Stable provider id, for the Insights panel and settings diagnostics.</summary>
    public string ProviderId => Model.ProviderId;

    /// <summary>Snapshot of the retained multi-turn conversation.</summary>
    public IReadOnlyList<CoachChatMessage> Transcript
    {
        get
        {
            lock (_transcriptLock) return _transcript.ToList();
        }
    }

    /// <summary>Completed coach turns in the retained conversation.</summary>
    public int CoachTurnCount => _coachTurnCount;

    /// <summary>Swaps the provider at runtime (for example after the user changes settings).</summary>
    public void SetModel(ICoachLanguageModel? model)
    {
        lock (_modelLock)
        {
            _model = model ?? _deterministicModel;
        }
        _cachedAvailability = null;
        _availabilityCheckedAt = DateTime.MinValue;
    }

    /// <summary>Clears the retained transcript, matching the macOS "new conversation" reset.</summary>
    public void ResetCoachConversation()
    {
        lock (_transcriptLock)
        {
            _transcript.Clear();
            _coachTurnCount = 0;
        }
    }

    /// <summary>
    /// Reports coach readiness. Deterministic providers are always ready; network providers may
    /// report an unreachable endpoint or a rejected API key. Never throws for provider failures.
    /// </summary>
    public async Task<CoachAvailabilityState> GetAvailabilityAsync(CancellationToken cancellationToken = default)
    {
        var model = Model;
        if (model is DeterministicCoachModel)
        {
            return CoachAvailabilityState.Available("Deterministic coach ready");
        }

        if (_cachedAvailability is not null
            && DateTime.UtcNow - _availabilityCheckedAt < AvailabilityCacheDuration)
        {
            return _cachedAvailability;
        }

        CoachAvailabilityState state;
        try
        {
            state = await model.CheckAvailabilityAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            state = CoachAvailabilityState.Unavailable($"Coach unavailable: {ex.Message}");
        }

        _cachedAvailability = state;
        _availabilityCheckedAt = DateTime.UtcNow;
        return state;
    }

    /// <summary>
    /// Warms the provider before a chat opens. On Windows this is a readiness probe only; the macOS
    /// KV-cache prewarm has no equivalent in the OpenAI-compatible protocol.
    /// </summary>
    public async Task PrewarmAsync(CancellationToken cancellationToken = default)
    {
        await GetAvailabilityAsync(cancellationToken).ConfigureAwait(false);
    }

    // MARK: - Break recommendations

    /// <summary>Deterministic recommendation for a break kind (no model, never throws).</summary>
    public BreakRecommendation InstantRecommendation(
        BreakKind kind,
        string reason,
        DailyErgonomicStats stats,
        string? excludingExerciseId = null) =>
        InstantRecommendation(
            new BreakCoachContext { Kind = kind, Reason = reason ?? string.Empty, Stats = stats ?? new DailyErgonomicStats() },
            excludingExerciseId);

    /// <summary>Deterministic recommendation for a full context (no model, never throws).</summary>
    public BreakRecommendation InstantRecommendation(BreakCoachContext context, string? excludingExerciseId = null)
    {
        context ??= new BreakCoachContext();
        var exercise = CoachExercisePlanner.Select(context, excludingExerciseId);
        return new BreakRecommendation
        {
            Exercise = exercise,
            Fact = HealthFactLibrary.For(exercise.BodyRegion),
            CoachingNote = CoachExercisePlanner.BuildCoachingNote(context, exercise),
            FocusCue = exercise.SafetyCue,
            GeneratedByAi = false,
        };
    }

    /// <summary>Deterministic alternative after a swap, preserving the macOS rotation behaviour.</summary>
    public BreakRecommendation AlternativeRecommendation(
        string afterExerciseId,
        IReadOnlySet<string> excludingIds,
        string reason = "Alternative movement")
    {
        var exercise = ExerciseLibrary.SelectAlternative(
            afterExerciseId ?? string.Empty,
            excludingIds ?? new HashSet<string>(StringComparer.Ordinal));
        return new BreakRecommendation
        {
            Exercise = exercise,
            Fact = HealthFactLibrary.For(exercise.BodyRegion),
            CoachingNote = reason ?? string.Empty,
            FocusCue = exercise.SafetyCue,
            GeneratedByAi = false,
        };
    }

    /// <summary>Convenience overload of <see cref="RecommendBreakAsync(BreakCoachContext,bool,CancellationToken)"/>.</summary>
    public Task<BreakRecommendation> RecommendBreakAsync(
        BreakKind kind,
        string reason,
        DailyErgonomicStats stats,
        string userNote,
        bool useAi,
        CancellationToken cancellationToken = default) =>
        RecommendBreakAsync(
            new BreakCoachContext
            {
                Kind = kind,
                Reason = reason ?? string.Empty,
                Stats = stats ?? new DailyErgonomicStats(),
                UserNote = userNote ?? string.Empty,
            },
            useAi,
            cancellationToken);

    /// <summary>
    /// Recommends a break, using the language model for the note/cue when available and otherwise
    /// the deterministic planner. Provider failures and invalid model picks fall back silently.
    /// </summary>
    public async Task<BreakRecommendation> RecommendBreakAsync(
        BreakCoachContext context,
        bool useAi,
        CancellationToken cancellationToken = default)
    {
        context ??= new BreakCoachContext();
        var fallback = InstantRecommendation(context);
        if (!useAi || context.Kind == BreakKind.EyeReset2020) return fallback;

        var model = Model;
        if (model is DeterministicCoachModel) return fallback;

        var availability = await GetAvailabilityAsync(cancellationToken).ConfigureAwait(false);
        if (!availability.IsAvailable) return fallback;

        var stats = context.Stats ?? new DailyErgonomicStats();
        var schedule = context.Schedule ?? ScheduleInsight.Empty;
        var sittingMinutes = (int)(stats.ContinuousSittingSeconds / 60);
        var preferSeated = schedule.ShouldPreferShortSeatedBreak;

        var candidates = ExerciseLibrary.Exercises.Where(exercise =>
        {
            if (preferSeated && (exercise.RequiresStanding || exercise.DurationSeconds > 35)) return false;
            if (context.Kind == BreakKind.MicroStretch
                && exercise.BreakKind == BreakKind.WalkingBreak
                && sittingMinutes < 90)
            {
                return false;
            }
            return true;
        }).ToList();
        var candidateIds = (candidates.Count > 0 ? candidates : ExerciseLibrary.Exercises.ToList())
            .Select(exercise => exercise.Id)
            .ToHashSet(StringComparer.Ordinal);

        var request = new CoachRequest
        {
            SystemPrompt = CoachPrompts.RecommendationInstructions,
            Messages = new[]
            {
                CoachMessage.User(CoachPrompts.BuildRecommendationPrompt(context, preferSeated, sittingMinutes)),
            },
            Temperature = 0.4,
            MaxOutputTokens = 320,
            AllowToolCalls = false,
            Tools = Array.Empty<CoachToolDefinition>(),
        };

        try
        {
            var text = await model.CompleteAsync(request, cancellationToken).ConfigureAwait(false);
            var prescription = CoachJson.ParseBreakPrescription(text);
            if (prescription is null) return fallback;

            var picked = prescription.ExerciseId is { Length: > 0 } id
                         && candidateIds.Contains(id)
                         && ExerciseLibrary.WithId(id) is { } valid
                ? valid
                : fallback.Exercise;
            var note = string.IsNullOrWhiteSpace(prescription.CoachingNote)
                ? fallback.CoachingNote
                : prescription.CoachingNote!.Trim();
            var cue = string.IsNullOrWhiteSpace(prescription.FocusCue)
                ? fallback.FocusCue
                : prescription.FocusCue!.Trim();

            return new BreakRecommendation
            {
                Exercise = picked,
                Fact = HealthFactLibrary.For(picked.BodyRegion),
                CoachingNote = note,
                FocusCue = cue,
                GeneratedByAi = true,
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return fallback;
        }
    }

    // MARK: - Multi-turn streaming chat

    /// <summary>
    /// Streams one coach turn as incremental deltas. History is retained across turns (up to
    /// <see cref="MaxTurnsBeforeReset"/> turns), cancellation is honoured, and when the provider is
    /// unavailable the deterministic coach answers instead of throwing.
    /// </summary>
    public async IAsyncEnumerable<string> StreamCoachAsync(
        string question,
        bool useAi,
        CoachActionHandlers? handlers = null,
        CoachLiveContext? liveContext = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var trimmed = (question ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            yield return CoachPrompts.EmptyQuestionReply;
            yield break;
        }

        await _chatGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        var answer = new StringBuilder();
        var recordTurn = false;
        try
        {
            if (_coachTurnCount >= MaxTurnsBeforeReset) ResetCoachConversation();

            var tools = new BreakCoachTools(handlers ?? CoachActionHandlers.Empty);
            var availability = useAi
                ? await GetAvailabilityAsync(cancellationToken).ConfigureAwait(false)
                : CoachAvailabilityState.Unavailable("Coach AI disabled in settings");
            var effectiveModel = useAi && availability.IsAvailable
                ? Model
                : (ICoachLanguageModel)_deterministicModel;

            var request = BuildChatRequest(trimmed, liveContext, tools);
            var enumerator = effectiveModel.StreamAsync(request, cancellationToken).GetAsyncEnumerator(cancellationToken);
            try
            {
                while (true)
                {
                    bool moved;
                    try
                    {
                        moved = await enumerator.MoveNextAsync().ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception)
                    {
                        break;
                    }

                    if (!moved) break;
                    var delta = enumerator.Current;
                    if (string.IsNullOrEmpty(delta)) continue;
                    answer.Append(delta);
                    yield return delta;
                }
            }
            finally
            {
                await enumerator.DisposeAsync().ConfigureAwait(false);
            }

            if (answer.Length == 0)
            {
                var fallback = effectiveModel is DeterministicCoachModel
                    ? CoachPrompts.CoachUnavailableReply
                    : await ComposeDeterministicFallbackAsync(trimmed, liveContext, handlers, cancellationToken)
                        .ConfigureAwait(false);
                if (fallback.Length == 0) fallback = CoachPrompts.CoachUnavailableReply;
                answer.Append(fallback);
                yield return fallback;
            }

            recordTurn = answer.Length > 0;
        }
        finally
        {
            _chatGate.Release();
        }

        if (!recordTurn) yield break;

        lock (_transcriptLock)
        {
            _transcript.Add(CoachChatMessage.FromUser(trimmed));
            _transcript.Add(CoachChatMessage.FromCoach(answer.ToString()));
            _coachTurnCount += 1;
        }
    }

    /// <summary>Non-streaming convenience wrapper around <see cref="StreamCoachAsync"/>.</summary>
    public async Task<string> AskCoachAsync(
        string question,
        bool useAi,
        CoachActionHandlers? handlers = null,
        CoachLiveContext? liveContext = null,
        CancellationToken cancellationToken = default)
    {
        var builder = new StringBuilder();
        await foreach (var delta in StreamCoachAsync(question, useAi, handlers, liveContext, cancellationToken)
                           .ConfigureAwait(false))
        {
            builder.Append(delta);
        }
        return builder.ToString();
    }

    /// <summary>
    /// Streaming wrapper that mirrors the macOS <c>askCoachStreaming</c> callback shape. The
    /// callback resumes on the caller's synchronization context, so UI callers can update directly.
    /// </summary>
    public async Task<string> AskCoachStreamingAsync(
        string question,
        bool useAi,
        CoachActionHandlers? handlers = null,
        Action<string>? onPartialReply = null,
        CoachLiveContext? liveContext = null,
        CancellationToken cancellationToken = default)
    {
        var builder = new StringBuilder();
        await foreach (var delta in StreamCoachAsync(question, useAi, handlers, liveContext, cancellationToken))
        {
            builder.Append(delta);
            onPartialReply?.Invoke(delta);
        }
        return builder.ToString();
    }

    private CoachRequest BuildChatRequest(string question, CoachLiveContext? liveContext, BreakCoachTools tools)
    {
        var messages = new List<CoachMessage>();
        lock (_transcriptLock)
        {
            foreach (var message in _transcript)
            {
                messages.Add(message.Role == CoachChatRole.User
                    ? CoachMessage.User(message.Text)
                    : CoachMessage.Assistant(message.Text));
            }
        }
        messages.Add(CoachMessage.User(question));

        return new CoachRequest
        {
            SystemPrompt = CoachPrompts.BuildChatSystemPrompt(liveContext, CoachToolCatalog.All),
            Messages = messages,
            Temperature = 0.3,
            Tools = CoachToolCatalog.All,
            ToolDispatcher = tools,
            AllowToolCalls = true,
            LiveContext = liveContext,
        };
    }

    private async Task<string> ComposeDeterministicFallbackAsync(
        string question,
        CoachLiveContext? liveContext,
        CoachActionHandlers? handlers,
        CancellationToken cancellationToken)
    {
        try
        {
            var request = new CoachRequest
            {
                SystemPrompt = CoachPrompts.BuildChatSystemPrompt(liveContext, CoachToolCatalog.All),
                Messages = new[] { CoachMessage.User(question) },
                Temperature = 0.2,
                Tools = CoachToolCatalog.All,
                ToolDispatcher = new BreakCoachTools(handlers ?? CoachActionHandlers.Empty),
                AllowToolCalls = true,
                LiveContext = liveContext,
            };
            var text = await _deterministicModel.CompleteAsync(request, cancellationToken).ConfigureAwait(false);
            return string.IsNullOrWhiteSpace(text) ? CoachPrompts.CoachUnavailableReply : text;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return CoachPrompts.CoachUnavailableReply;
        }
    }

    // MARK: - Daily reflection

    /// <summary>
    /// Anti-guilt daily and 7-day reflection grounded strictly in local ergonomic history. Falls
    /// back to the deterministic summary whenever AI is off, unavailable, or returns nothing.
    /// </summary>
    public async Task<string> SummarizeDayAsync(
        DailyErgonomicStats stats,
        AdaptationProfile? adaptation = null,
        ErgonomicHistory? history = null,
        bool useAi = true,
        CancellationToken cancellationToken = default)
    {
        var fallback = BuildReflectionFallback(stats, history);
        if (!useAi) return fallback;

        var model = Model;
        if (model is DeterministicCoachModel) return fallback;

        var availability = await GetAvailabilityAsync(cancellationToken).ConfigureAwait(false);
        if (!availability.IsAvailable) return fallback;

        var request = new CoachRequest
        {
            SystemPrompt = CoachPrompts.ReflectionInstructions,
            Messages = new[] { CoachMessage.User(CoachPrompts.BuildReflectionPrompt(stats, adaptation, history)) },
            Temperature = 0.5,
            MaxOutputTokens = 120,
            AllowToolCalls = false,
            Tools = Array.Empty<CoachToolDefinition>(),
        };

        try
        {
            var text = (await model.CompleteAsync(request, cancellationToken).ConfigureAwait(false)).Trim();
            return text.Length == 0 ? fallback : text;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return fallback;
        }
    }

    /// <summary>Deterministic daily reflection copy (exactly the macOS fallback wording).</summary>
    public static string BuildReflectionFallback(DailyErgonomicStats stats, ErgonomicHistory? history = null)
    {
        stats ??= new DailyErgonomicStats();
        var activeHours = (stats.ActiveDeskSecondsToday / 3600.0).ToString("0.0", CultureInfo.InvariantCulture);
        var activeDays7 = history?.ActiveMovementDays(7);

        var under60 = 0;
        var over60 = 0;
        if (history is not null)
        {
            var totals = history.SittingBoutTotals(7);
            under60 = totals.GetValueOrDefault(SittingBoutBucket.Under30m)
                      + totals.GetValueOrDefault(SittingBoutBucket.Between30And60m);
            over60 = totals.GetValueOrDefault(SittingBoutBucket.Over60m);
        }

        if (activeDays7 is int days && days > 0)
        {
            var boutNote = under60 + over60 > 0
                ? $" ({under60} shorter bouts vs {over60} 60m+ bouts)"
                : string.Empty;
            return $"Today: {stats.StretchesCompleted} stretches, {stats.EyeResetsCompleted} eye resets, and " +
                   $"{stats.NaturalBreaksCredited} away breaks across {activeHours}h. " +
                   $"You moved on {days} of the last 7 days{boutNote}.";
        }

        return $"{stats.StretchesCompleted} stretches, {stats.EyeResetsCompleted} eye resets, and " +
               $"{stats.NaturalBreaksCredited} natural away breaks across {activeHours}h of active desk time.";
    }

    // MARK: - Calendar event classification

    /// <summary>
    /// Classifies one calendar title deterministically and returns the rationale. This never uses
    /// a model, so it is safe on the UI thread and available offline. Free (transparent) events
    /// become personal time with light load; all-day events keep their category but cap load.
    /// </summary>
    public EventClassificationResult ClassifyEvent(
        string title,
        int attendeeCount = 0,
        int durationMinutes = 0,
        bool isAllDay = false,
        bool isBusy = true)
    {
        var result = CalendarEventClassifier.Classify(title, attendeeCount, durationMinutes);
        if (!isBusy)
        {
            return new EventClassificationResult(
                EventClassification.PersonalOrAway,
                EventLoad.Light,
                "Event is marked free/transparent, so it is treated as personal time with light load.",
                result.MatchedKeywords);
        }
        if (isAllDay)
        {
            return new EventClassificationResult(
                result.Classification,
                EventLoad.Light,
                result.Rationale + " All-day event, so load is capped at light.",
                result.MatchedKeywords);
        }
        return result;
    }

    /// <summary>
    /// Classifies events deterministically, then (when AI is enabled and reachable) refines up to
    /// 12 uncached titles in a single batched model call. Cached AI results are reused by
    /// <c>id|title</c>; model failures keep the deterministic classification.
    /// </summary>
    public async Task<IReadOnlyList<CalendarEventSummary>> ClassifyEventsAsync(
        IReadOnlyList<CalendarEventSummary> events,
        bool useAi,
        CancellationToken cancellationToken = default)
    {
        if (events is null || events.Count == 0) return events ?? Array.Empty<CalendarEventSummary>();

        var updated = new List<CalendarEventSummary>(events.Count);
        var uncachedIndices = new List<int>();
        for (var index = 0; index < events.Count; index++)
        {
            var calendarEvent = events[index];
            var durationMinutes = (int)Math.Max(0, Math.Round((calendarEvent.EndDate - calendarEvent.StartDate).TotalMinutes));
            var key = $"{calendarEvent.Id}|{calendarEvent.Title}";

            if (_eventClassificationCache.TryGetValue(key, out var cached))
            {
                updated.Add(calendarEvent with { Classification = cached.Classification, Load = cached.Load });
                continue;
            }

            var deterministic = ClassifyEvent(calendarEvent.Title, 0, durationMinutes, calendarEvent.IsAllDay, calendarEvent.IsBusy);
            updated.Add(calendarEvent with { Classification = deterministic.Classification, Load = deterministic.Load });
            if (!string.IsNullOrWhiteSpace(calendarEvent.Title)) uncachedIndices.Add(index);
        }

        if (!useAi || uncachedIndices.Count == 0) return updated;

        var model = Model;
        if (model is DeterministicCoachModel) return updated;

        var availability = await GetAvailabilityAsync(cancellationToken).ConfigureAwait(false);
        if (!availability.IsAvailable) return updated;

        var batch = uncachedIndices.Take(MaxEventsPerAiBatch).ToList();
        var numbered = string.Join("\n", batch.Select(
            (eventIndex, offset) => $"{offset}: \"{updated[eventIndex].Title.Trim()}\""));

        var request = new CoachRequest
        {
            SystemPrompt = CoachPrompts.EventClassificationInstructions,
            Messages = new[] { CoachMessage.User(CoachPrompts.BuildEventClassificationPrompt(numbered)) },
            Temperature = 0.2,
            MaxOutputTokens = 400,
            AllowToolCalls = false,
            Tools = Array.Empty<CoachToolDefinition>(),
        };

        try
        {
            var text = await model.CompleteAsync(request, cancellationToken).ConfigureAwait(false);
            foreach (var (itemIndex, category, load) in CoachJson.ParseEventBatch(text))
            {
                if (itemIndex < 0 || itemIndex >= batch.Count) continue;
                var targetIndex = batch[itemIndex];
                var calendarEvent = updated[targetIndex];

                var classification = RawEnum.TryParseRaw<EventClassification>(category ?? string.Empty, out var parsedCategory)
                    ? parsedCategory
                    : calendarEvent.Classification;
                var eventLoad = RawEnum.TryParseRaw<EventLoad>(load ?? string.Empty, out var parsedLoad)
                    ? parsedLoad
                    : calendarEvent.Load;

                updated[targetIndex] = calendarEvent with { Classification = classification, Load = eventLoad };
                var cacheKey = $"{calendarEvent.Id}|{calendarEvent.Title}";
                _eventClassificationCache[cacheKey] = (classification, eventLoad);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            // Keep the deterministic heuristic classification when the model fails.
        }

        if (_eventClassificationCache.Count > MaxCachedEventClassifications)
        {
            _eventClassificationCache.Clear();
        }

        return updated;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _chatGate.Dispose();
        ICoachLanguageModel model;
        lock (_modelLock)
        {
            model = _model;
        }
        if (_ownsModel && model is IDisposable disposable) disposable.Dispose();
    }
}
