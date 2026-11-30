using System.Globalization;
using System.Text;
using System.Text.Json;
using Sukun.Core.Prayer;

namespace Sukun.Core;

// MARK: - Chat transcript models

/// <summary>Who authored a coach chat turn.</summary>
public enum CoachChatRole
{
    [RawValue("user")] User,
    [RawValue("coach")] Coach,
}

/// <summary>
/// One retained multi-turn coach conversation message, mirroring the macOS
/// <c>CoachChatMessage</c> value type (identity, author, text, timestamp).
/// </summary>
public sealed record CoachChatMessage
{
    /// <summary>Stable identity for list rendering.</summary>
    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>Author of this turn.</summary>
    public CoachChatRole Role { get; init; }

    /// <summary>Full message text (deltas are accumulated into this by the service).</summary>
    public string Text { get; init; } = string.Empty;

    /// <summary>Local timestamp of the turn.</summary>
    public DateTime Timestamp { get; init; } = DateTime.Now;

    /// <summary>Creates a user turn.</summary>
    public static CoachChatMessage FromUser(string text, DateTime? timestamp = null) => new()
    {
        Role = CoachChatRole.User,
        Text = text ?? string.Empty,
        Timestamp = timestamp ?? DateTime.Now,
    };

    public static CoachChatMessage FromCoach(string text, DateTime? timestamp = null) => new()
    {
        Role = CoachChatRole.Coach,
        Text = text ?? string.Empty,
        Timestamp = timestamp ?? DateTime.Now,
    };
}

// MARK: - Break recommendation models

/// <summary>A recommended break: the selected exercise, its supporting fact, and coach copy.</summary>
public sealed record BreakRecommendation
{
    /// <summary>The selected exercise from the verified catalog.</summary>
    public Exercise Exercise { get; init; } = ExerciseLibrary.EyeReset;

    /// <summary>Evidence-based health fact matching the exercise's body region.</summary>
    public HealthFact Fact { get; init; } = HealthFactLibrary.Facts[0];

    /// <summary>One calm, grounded sentence explaining why this break fits right now.</summary>
    public string CoachingNote { get; init; } = string.Empty;

    /// <summary>Short breath or posture cue shown in the break HUD.</summary>
    public string FocusCue { get; init; } = string.Empty;

    /// <summary>True when a language model produced the note/cue; false for deterministic output.</summary>
    public bool GeneratedByAi { get; init; }
}

/// <summary>
/// Everything the coach needs to recommend a break for the current moment. Mirrors the macOS
/// <c>BreakCoachContext</c> (sitting stats, work mode, schedule pressure, learned preferences).
/// </summary>
public sealed record BreakCoachContext
{
    /// <summary>Kind of break being planned (eye reset, micro-stretch, or walking break).</summary>
    public BreakKind Kind { get; init; } = BreakKind.MicroStretch;

    /// <summary>Human-readable trigger, for example "Micro-break due after 30m".</summary>
    public string Reason { get; init; } = string.Empty;

    /// <summary>Today's ergonomic counters and sitting streak.</summary>
    public DailyErgonomicStats Stats { get; init; } = new();

    /// <summary>The user's free-text ergonomic note, if any.</summary>
    public string UserNote { get; init; } = string.Empty;

    /// <summary>Foreground work mode, used for posture-specific coaching.</summary>
    public WorkAppCategory WorkCategory { get; init; } = WorkAppCategory.Other;

    /// <summary>Foreground application name, when available.</summary>
    public string? FrontmostAppName { get; init; }

    /// <summary>Upcoming-meeting pressure and cognitive load insight.</summary>
    public ScheduleInsight Schedule { get; init; } = ScheduleInsight.Empty;

    /// <summary>Learned pacing and body-region preferences (contextual bandit).</summary>
    public AdaptationProfile Adaptation { get; init; } = new();

    /// <summary>Adaptive policy guidance for this moment, when evaluated by the host.</summary>
    public AdaptiveBreakGuidance? Guidance { get; init; }

    /// <summary>Rolling work-rhythm summary used for peak-focus and meeting-aware coaching.</summary>
    public WorkRhythmSummary? Rhythm { get; init; }

    /// <summary>Local time the recommendation is being made for.</summary>
    public DateTime Now { get; init; } = DateTime.Now;
}

/// <summary>
/// Live, local-only app snapshot used to ground coach chat, daily reflection, and the
/// deterministic fallback. This replaces the closures the macOS app injected into
/// <c>CoachActionHandlers</c>, and doubles as prompt context for networked models.
/// </summary>
public sealed record CoachLiveContext
{
    /// <summary>Local time of the snapshot.</summary>
    public DateTime Now { get; init; } = DateTime.Now;

    /// <summary>Current deterministic activity mode (working, away, in meeting, paused, ...).</summary>
    public ActivityMode Mode { get; init; } = ActivityMode.OffDutyFor(OffDutyReason.WaitingForFirstActivity);

    /// <summary>Foreground work mode.</summary>
    public WorkAppCategory WorkCategory { get; init; } = WorkAppCategory.Other;

    /// <summary>Foreground application name, when available.</summary>
    public string? FrontmostAppName { get; init; }

    /// <summary>Schedule insight (next meeting, gap, marathon risk, cognitive load).</summary>
    public ScheduleInsight Schedule { get; init; } = ScheduleInsight.Empty;

    /// <summary>Today's ergonomic counters.</summary>
    public DailyErgonomicStats Stats { get; init; } = new();

    /// <summary>Adaptive policy guidance for this moment.</summary>
    public AdaptiveBreakGuidance? Guidance { get; init; }

    /// <summary>Rolling work-rhythm summary.</summary>
    public WorkRhythmSummary? Rhythm { get; init; }

    /// <summary>Rolling 7/30-day history for anti-guilt consistency statements.</summary>
    public ErgonomicHistory? History { get; init; }

    /// <summary>Learned pacing and region preferences.</summary>
    public AdaptationProfile? Adaptation { get; init; }

    /// <summary>Live prayer window and next-prayer countdown, when Prayer First is enabled.</summary>
    public PrayerStatusSnapshot? Prayer { get; init; }

    /// <summary>Today's full resolved prayer schedule, used for the times list.</summary>
    public DailyPrayerSchedule? PrayerSchedule { get; init; }

    /// <summary>The user's free-text ergonomic note, if any.</summary>
    public string UserNote { get; init; } = string.Empty;

    /// <summary>Projects this snapshot onto the break-recommendation context type.</summary>
    public BreakCoachContext ToBreakCoachContext(BreakKind kind, string reason) => new()
    {
        Kind = kind,
        Reason = reason ?? string.Empty,
        Stats = Stats,
        UserNote = UserNote ?? string.Empty,
        WorkCategory = WorkCategory,
        FrontmostAppName = FrontmostAppName,
        Schedule = Schedule,
        Adaptation = Adaptation ?? new AdaptationProfile(),
        Guidance = Guidance,
        Rhythm = Rhythm,
        Now = Now,
    };
}

/// <summary>
/// The six live coach tool handlers, ported from the macOS <c>CoachActionHandlers</c> closure
/// bundle. Every handler is optional; when one is omitted the deterministic tool layer still
/// answers from the supplied <see cref="CoachLiveContext"/> or with a calm fallback line.
/// </summary>
public sealed class CoachActionHandlers
{
    /// <summary>Answers <c>inspectSchedule</c>: upcoming meetings, focus blocks, and free gaps.</summary>
    public Func<CancellationToken, Task<string>> ScheduleSummary { get; init; } =
        _ => Task.FromResult("Schedule unavailable.");

    /// <summary>Answers <c>inspectErgonomicStats</c>: active time, breaks, sitting bout, 7-day rhythm.</summary>
    public Func<CancellationToken, Task<string>> StatsSummary { get; init; } =
        _ => Task.FromResult("Stats unavailable.");

    /// <summary>Performs <c>updateFocusNote</c>: persists the ergonomic focus/discomfort note.</summary>
    public Func<string, CancellationToken, Task<string>> UpdateFocusNote { get; init; } =
        (_, _) => Task.FromResult("Unable to save note.");

    /// <summary>Performs <c>pauseBreaks</c>: pauses reminders for the requested minutes.</summary>
    public Func<int, CancellationToken, Task<string>> PauseMinutes { get; init; } =
        (_, _) => Task.FromResult("Unable to pause reminders.");

    /// <summary>Answers <c>inspectPrayerSchedule</c>: today's times, next prayer, completions.</summary>
    public Func<CancellationToken, Task<string>> PrayerSummary { get; init; } =
        _ => Task.FromResult("Prayer schedule unavailable.");

    /// <summary>Performs <c>startStretchForRegion</c>: launches the guided stretch or eye reset.</summary>
    public Func<BodyRegion, CancellationToken, Task<string>> StartStretchForRegion { get; init; } =
        (region, _) => Task.FromResult($"Ready to stretch your {region.DisplayName().ToLowerInvariant()}.");

    /// <summary>Handlers that answer every tool deterministically with "unavailable" copy.</summary>
    public static CoachActionHandlers Empty { get; } = new();

    /// <summary>
    /// Builds fully grounded handlers from a live snapshot, so the deterministic coach and the
    /// six tools produce specific answers without the app wiring each closure. When
    /// <paramref name="sink"/> is supplied, side-effecting tools (focus note, pause, stretch)
    /// are forwarded to the app; otherwise they report what was recorded locally.
    /// </summary>
    public static CoachActionHandlers FromContext(CoachLiveContext context, ICoachActionSink? sink = null)
    {
        context ??= new CoachLiveContext();
        var schedule = context.Schedule ?? ScheduleInsight.Empty;
        var stats = context.Stats ?? new DailyErgonomicStats();
        var activeLoad = schedule.ActiveMeetingLoad ?? schedule.UpcomingMaxLoad;

        return new CoachActionHandlers
        {
            ScheduleSummary = _ => Task.FromResult(CoachSummaries.Schedule(schedule, context.Now)),
            StatsSummary = _ => Task.FromResult(
                CoachSummaries.Status(context) + " " +
                CoachSummaries.Stats(stats, context.History, context.Adaptation, context.Now, context.WorkCategory, activeLoad)),
            UpdateFocusNote = (note, ct) => sink is not null
                ? sink.UpdateFocusNoteAsync(note, ct)
                : Task.FromResult(CoachSummaries.FocusNoteApplied(note)),
            PauseMinutes = (minutes, ct) => sink is not null
                ? sink.PauseBreaksAsync(minutes, ct)
                : Task.FromResult(CoachSummaries.Pause(minutes)),
            PrayerSummary = _ => Task.FromResult(CoachSummaries.Prayer(context.Prayer, context.PrayerSchedule)),
            StartStretchForRegion = (region, ct) => sink is not null
                ? sink.StartStretchAsync(region, ct)
                : Task.FromResult(CoachSummaries.StretchRequest(region, CoachExercisePlanner.SelectForRegion(region))),
        };
    }
}

/// <summary>
/// App-side effects a coach tool can request locally. Supplied by the WPF shell so the tools
/// pause reminders, persist the ergonomic focus note, and launch a stretch on the UI thread
/// without the core library knowing about the UI.
/// </summary>
public interface ICoachActionSink
{
    Task<string> UpdateFocusNoteAsync(string note, CancellationToken cancellationToken = default);
    Task<string> PauseBreaksAsync(int minutes, CancellationToken cancellationToken = default);
    Task<string> StartStretchAsync(BodyRegion region, CancellationToken cancellationToken = default);
}

// MARK: - Availability

/// <summary>
/// Coach readiness. Replaces macOS <c>SystemLanguageModel.availability</c>: the deterministic
/// provider is always ready, while OpenAI-compatible providers report reachability/key issues.
/// </summary>
public sealed record CoachAvailabilityState
{
    public bool IsAvailable { get; init; }
    public string Label { get; init; } = string.Empty;

    /// <summary>Null when available; otherwise the concrete reason coaching is degraded.</summary>
    public string? Reason { get; init; }

    public static CoachAvailabilityState Available(string label = "Coach ready") =>
        new() { IsAvailable = true, Label = label };

    public static CoachAvailabilityState Unavailable(string reason) =>
        new() { IsAvailable = false, Label = reason ?? "Coach unavailable", Reason = reason };

    public override string ToString() => Label;
}

// MARK: - Tool protocol models

/// <summary>One JSON-function-call tool the coach model may request, with an OpenAI-style schema.</summary>
public sealed record CoachToolDefinition(string Name, string Description, string ParametersSchemaJson);

/// <summary>
/// A parsed tool request. <see cref="Arguments"/> is always an object element (possibly empty),
/// cloned so it stays valid after the source JSON document is disposed.
/// </summary>
public sealed class CoachToolCall
{
    public string Name { get; init; } = string.Empty;
    public JsonElement Arguments { get; init; }
    public string RawArguments { get; init; } = "{}";

    public static CoachToolCall FromArguments(string name, IReadOnlyDictionary<string, object?>? arguments = null)
    {
        var payload = arguments ?? new Dictionary<string, object?>();
        var element = JsonSerializer.SerializeToElement(payload, SukunJson.Options);
        return new CoachToolCall
        {
            Name = name ?? string.Empty,
            Arguments = element,
            RawArguments = element.GetRawText(),
        };
    }

    public string? GetString(string argumentName)
    {
        if (Arguments.ValueKind != JsonValueKind.Object || !Arguments.TryGetProperty(argumentName, out var property))
        {
            return null;
        }
        return property.ValueKind switch
        {
            JsonValueKind.String => property.GetString(),
            JsonValueKind.Number => property.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => null,
        };
    }

    public int? GetInt32(string argumentName)
    {
        if (Arguments.ValueKind != JsonValueKind.Object || !Arguments.TryGetProperty(argumentName, out var property))
        {
            return null;
        }
        if (property.ValueKind == JsonValueKind.Number && property.TryGetInt32(out var value)) return value;
        if (property.ValueKind == JsonValueKind.String
            && int.TryParse(property.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }
        return null;
    }
}

/// <summary>Deterministic local execution result for one tool call.</summary>
public sealed record CoachToolResult(string Name, string Output, bool IsError = false)
{
    public static CoachToolResult Success(string name, string output) => new(name, output ?? string.Empty, false);
    public static CoachToolResult Error(string name, string message) => new(name, message ?? string.Empty, true);
}

/// <summary>Executes coach tool calls locally. Implemented by <see cref="BreakCoachTools"/>.</summary>
public interface ICoachToolDispatcher
{
    Task<CoachToolResult> InvokeAsync(CoachToolCall call, CancellationToken cancellationToken = default);
}

/// <summary>
/// The six coach tools, preserved by name and parameter from the macOS FoundationModels
/// <c>Tool</c> definitions. Schemas are plain JSON Schema objects so any OpenAI-compatible model
/// can request them through the JSON function-call protocol.
/// </summary>
public static class CoachToolCatalog
{
    public const string InspectScheduleName = "inspectSchedule";
    public const string InspectErgonomicStatsName = "inspectErgonomicStats";
    public const string UpdateFocusNoteName = "updateFocusNote";
    public const string PauseBreaksName = "pauseBreaks";
    public const string InspectPrayerScheduleName = "inspectPrayerSchedule";
    public const string StartStretchForRegionName = "startStretchForRegion";

    /// <summary>Lower bound for <c>pauseBreaks</c>, matching the macOS <c>.range(5...240)</c> guide.</summary>
    public const int MinimumPauseMinutes = 5;

    /// <summary>Upper bound for <c>pauseBreaks</c>, matching the macOS <c>.range(5...240)</c> guide.</summary>
    public const int MaximumPauseMinutes = 240;

    /// <summary>All six tool definitions in the same order as the macOS session.</summary>
    public static IReadOnlyList<CoachToolDefinition> All { get; } = new List<CoachToolDefinition>
    {
        new(
            InspectScheduleName,
            "Reads today's upcoming calendar meetings, focus blocks, and free gaps so you can plan breaks.",
            """
            {"type":"object","properties":{"purpose":{"type":"string","description":"Reason for inspecting the schedule (brief phrase)."}},"required":["purpose"]}
            """),
        new(
            InspectErgonomicStatsName,
            "Reads today's active desk time, completed stretches, sitting bout, 7-day movement rhythm, and learned preferences.",
            """
            {"type":"object","properties":{"detail":{"type":"string","description":"What metric to check."}},"required":["detail"]}
            """),
        new(
            UpdateFocusNoteName,
            "Saves a short ergonomic focus or discomfort preference (for example 'sore lower back', 'wrist fatigue', or 'prefer seated stretches') so future recommendations adapt.",
            """
            {"type":"object","properties":{"note":{"type":"string","description":"Concise note describing the area to focus on or constraint."}},"required":["note"]}
            """),
        new(
            PauseBreaksName,
            "Temporarily pauses stretch reminders for a specified number of minutes when the user says they are busy or in deep focus.",
            """
            {"type":"object","properties":{"minutes":{"type":"integer","minimum":5,"maximum":240,"description":"Duration to pause reminders in minutes."}},"required":["minutes"]}
            """),
        new(
            InspectPrayerScheduleName,
            "Reads today's Islamic prayer times (Fajr, Dhuhr, Asr, Maghrib, Isha), next prayer countdown, and completed prayers.",
            """
            {"type":"object","properties":{"detail":{"type":"string","description":"What prayer timing info to check."}},"required":["detail"]}
            """),
        new(
            StartStretchForRegionName,
            "Immediately launches a guided stretch or eye reset targeting a specific body region when the user asks to stretch right now.",
            """
            {"type":"object","properties":{"region":{"type":"string","enum":["neck","shoulders","chest","wrists","spine","hips","calves","legs","eyes"],"description":"Target body region to stretch immediately."}},"required":["region"]}
            """),
    };

    /// <summary>Looks up a tool definition by name (case-insensitive, like tolerant model output).</summary>
    public static CoachToolDefinition? WithName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var trimmed = name.Trim();
        foreach (var definition in All)
        {
            if (string.Equals(definition.Name, trimmed, StringComparison.OrdinalIgnoreCase)) return definition;
        }
        return null;
    }
}

// MARK: - Language model request/response models

/// <summary>Wire-level chat roles understood by every coach provider.</summary>
public enum CoachMessageRole
{
    [RawValue("system")] System,
    [RawValue("user")] User,
    [RawValue("assistant")] Assistant,
}

/// <summary>A single provider-agnostic chat message.</summary>
public sealed record CoachMessage(CoachMessageRole Role, string Content)
{
    public static CoachMessage System(string content) => new(CoachMessageRole.System, content ?? string.Empty);
    public static CoachMessage User(string content) => new(CoachMessageRole.User, content ?? string.Empty);
    public static CoachMessage Assistant(string content) => new(CoachMessageRole.Assistant, content ?? string.Empty);
}

/// <summary>
/// One coach inference request. <see cref="LiveContext"/> and <see cref="ToolDispatcher"/> let
/// the deterministic provider answer with real local data when no network model is available.
/// </summary>
public sealed class CoachRequest
{
    /// <summary>Conversation turns, oldest first. The last user turn is the current question.</summary>
    public IReadOnlyList<CoachMessage> Messages { get; init; } = Array.Empty<CoachMessage>();

    /// <summary>Persona and instructions prepended as a system message.</summary>
    public string? SystemPrompt { get; init; }

    /// <summary>Sampling temperature (0.2 for tagging, 0.3-0.5 for prose).</summary>
    public double Temperature { get; init; } = 0.3;

    /// <summary>Optional output token cap.</summary>
    public int? MaxOutputTokens { get; init; }

    /// <summary>Tool definitions the model may request.</summary>
    public IReadOnlyList<CoachToolDefinition> Tools { get; init; } = Array.Empty<CoachToolDefinition>();

    /// <summary>Executes requested tool calls locally.</summary>
    public ICoachToolDispatcher? ToolDispatcher { get; init; }

    /// <summary>When false, the model is asked for a single one-shot answer with no tools.</summary>
    public bool AllowToolCalls { get; init; } = true;

    /// <summary>Live local snapshot for the deterministic provider and prompt grounding.</summary>
    public CoachLiveContext? LiveContext { get; init; }
}

// MARK: - Provider options

/// <summary>
/// Provider configuration. Defaults match the local Ollama OpenAI-compatible endpoint
/// (<c>http://localhost:11434/v1</c>) so the app works with zero configuration once Ollama runs.
/// </summary>
public sealed record CoachProviderOptions
{
    public string ProviderId { get; init; } = "auto";
    public string Endpoint { get; init; } = "http://127.0.0.1:11434/v1";
    public string Model { get; init; } = "llama3.2";
    public string ApiKey { get; init; } = string.Empty;
    public TimeSpan RequestTimeout { get; init; } = TimeSpan.FromSeconds(60);
    public TimeSpan HealthCheckTimeout { get; init; } = TimeSpan.FromSeconds(2);

    public static CoachProviderOptions FromPreferences(ErgonomicPreferences preferences)
    {
        preferences ??= new ErgonomicPreferences();
        return new CoachProviderOptions
        {
            ProviderId = preferences.CoachProviderId,
            Endpoint = preferences.CoachEndpoint,
            Model = preferences.CoachModel,
            ApiKey = preferences.CoachApiKey,
        };
    }
}

// MARK: - Prompt & persona strings

/// <summary>
/// Every coach persona, instruction, and prompt template in one place, ported verbatim from the
/// macOS <c>FoundationModels</c> sessions (with macOS-specific wording adapted to Windows).
/// </summary>
public static class CoachPrompts
{
    /// <summary>System instruction for structured break prescriptions.</summary>
    public const string RecommendationInstructions =
        "You are a calm, concise workplace ergonomics coach. Pick one valid exerciseId from the Verified Catalog, " +
        "obey seated-only constraints when active, keep coachingNote under 20 words, and never invent medical claims.";

    /// <summary>System instruction for the multi-turn Break Coach chat.</summary>
    public const string ChatInstructions =
        "You are Sukun's built-in Windows wellness, ergonomics, and Prayer First coach.\n" +
        "Use the local tools whenever the user asks about their calendar (inspectSchedule), today's stats or rhythm " +
        "(inspectErgonomicStats), prayer times (inspectPrayerSchedule), mentions physical discomfort or preferences " +
        "(updateFocusNote), asks to pause reminders (pauseBreaks), or asks to start a stretch or eye reset right now " +
        "(startStretchForRegion).\n" +
        "Reply in 1-2 calm, helpful, anti-guilt sentences under 45 words.";

    /// <summary>System instruction for the daily movement reflection.</summary>
    public const string ReflectionInstructions =
        "You are a warm, calm, anti-guilt wellness coach. Keep responses brief and grounded strictly in the provided numbers.";

    /// <summary>System instruction for batched calendar-title classification.</summary>
    public const string EventClassificationInstructions =
        "Classify each numbered calendar title into category (meeting, focusBlock, personalOrAway) and load " +
        "(light, standard, highFocus). Return one item per index.";

    /// <summary>Copy shown when the user sends an empty question (matches macOS).</summary>
    public const string EmptyQuestionReply =
        "Ask about your schedule gaps, prayer times, sore areas, or tell me to pause reminders.";

    /// <summary>Copy used when even the deterministic coach cannot answer.</summary>
    public const string CoachUnavailableReply =
        "I'm offline right now, but your break plan still works: a short stretch or a 20-20-20 eye reset will help.";

    /// <summary>Reply when schedule data is missing entirely (no handlers and no live context).</summary>
    public const string NoScheduleContextReply =
        "I can't see your calendar right now, but a short reset every 30 minutes keeps the afternoon steadier.";

    /// <summary>Fully deterministic reply when no live context or tools are available.</summary>
    public const string GeneralFallbackReply =
        "I don't have live context yet. Once the app has tracked a few minutes of desk work I can tailor a break to your " +
        "sitting time, schedule, and recent stretches.";

    /// <summary>Verified exercise catalog prefix (identical to the macOS recommendation prefix).</summary>
    public static string RecommendationCatalog { get; } = BuildRecommendationCatalog();

    /// <summary>
    /// Explains the JSON function-call protocol. Models that do not support native tool calling
    /// (most OpenAI-compatible local servers) can still request a tool by emitting this JSON.
    /// </summary>
    public static string ToolProtocolInstructions { get; } = BuildToolProtocol();

    /// <summary>Returns the local-time day period label used in prompts ("Morning", "Afternoon", ...).</summary>
    public static string TimeOfDayLabel(DateTime date) => date.Hour switch
    {
        >= 5 and < 12 => "Morning",
        >= 12 and < 17 => "Afternoon",
        >= 17 and < 22 => "Evening",
        _ => "Night",
    };

    /// <summary>Builds the structured break-prescription prompt (mirrors the macOS prompt line for line).</summary>
    public static string BuildRecommendationPrompt(BreakCoachContext context, bool preferSeated, int sittingMinutes)
    {
        context ??= new BreakCoachContext();
        var schedule = context.Schedule ?? ScheduleInsight.Empty;
        var stats = context.Stats ?? new DailyErgonomicStats();
        var adaptation = context.Adaptation ?? new AdaptationProfile();
        var noteText = (context.UserNote ?? string.Empty).Trim();
        var recentIdsList = stats.RecentExerciseIds ?? new List<string>();
        var recentRegionList = stats.RecentRegions ?? new List<BodyRegion>();

        var recentIds = string.Join(", ", recentIdsList.Skip(Math.Max(0, recentIdsList.Count - 4)));
        var recentRegions = string.Join(", ",
            recentRegionList.Skip(Math.Max(0, recentRegionList.Count - 4)).Select(r => r.ToRaw()));
        var favoredRegions = string.Join(", ",
            CoachExercisePlanner.CombinedPreferredRegions(context, useExploration: true).Select(r => r.ToRaw()));
        var avoided = string.Join(", ", adaptation.AvoidedExerciseIds().OrderBy(id => id, StringComparer.Ordinal));
        var activeLoad = schedule.ActiveMeetingLoad ?? schedule.UpcomingMaxLoad;

        string calendarLine;
        if (schedule.MinutesUntilNextMeeting is int mins && schedule.NextMeetingTitle is { Length: > 0 } title)
        {
            calendarLine = schedule.IsMeetingMarathonImminent
                ? $"Next meeting '{title}' in {mins}m starts a {schedule.UpcomingMarathonMinutes}m block."
                : $"Next meeting '{title}' in {mins}m.";
        }
        else if (!string.IsNullOrWhiteSpace(schedule.SummaryBanner))
        {
            calendarLine = schedule.SummaryBanner!;
        }
        else
        {
            calendarLine = "No imminent meetings in the next hour.";
        }

        var timePeriod = TimeOfDayLabel(context.Now);
        var appLabel = context.FrontmostAppName is { Length: > 0 } appName
            ? $"{appName} ({context.WorkCategory.DisplayName()})"
            : context.WorkCategory.DisplayName();
        var constraintNote = preferSeated
            ? "MUST be seated (standing=false) and <= 35s."
            : sittingMinutes >= 90
                ? $"Standing or circulation-walk strongly encouraged after {sittingMinutes}m sitting."
                : "Seated or standing allowed.";
        var cognitiveLine = activeLoad.ToRaw()
            + (schedule.IsHighCognitiveLoadContext ? " (prefer calming breath & upper-body tension release)" : string.Empty);

        var builder = new StringBuilder();
        builder.AppendLine(RecommendationCatalog);
        builder.AppendLine();
        builder.AppendLine("Pick the best exerciseId for this moment.");
        builder.AppendLine($"Trigger: {context.Reason} ({context.Kind.ToRaw()})");
        builder.AppendLine($"Constraints: {constraintNote}");
        builder.AppendLine($"Time of day: {timePeriod}");
        builder.AppendLine($"Cognitive load: {cognitiveLine}");
        builder.AppendLine($"Sitting streak: {sittingMinutes}m · Completed today: {stats.StretchesCompleted}");
        builder.AppendLine($"Current work mode: {appLabel}");
        builder.AppendLine($"Schedule context: {calendarLine}");
        builder.AppendLine($"Preferred body focus: {(favoredRegions.Length == 0 ? "balanced" : favoredRegions)}");
        builder.AppendLine($"Recently used (avoid repeating): {(recentIds.Length == 0 ? "none" : recentIds)}");
        builder.AppendLine($"Recently stretched regions: {(recentRegions.Length == 0 ? "none" : recentRegions)}");
        builder.AppendLine($"Disliked/swapped exercises (avoid): {(avoided.Length == 0 ? "none" : avoided)}");
        builder.Append($"User focus note: {(noteText.Length == 0 ? "none" : noteText)}");
        return builder.ToString();
    }

    /// <summary>
    /// Builds the chat system prompt: persona, optional local context block (so the model can
    /// answer even if it never calls a tool), and the JSON tool protocol.
    /// </summary>
    public static string BuildChatSystemPrompt(CoachLiveContext? liveContext, IReadOnlyList<CoachToolDefinition>? tools)
    {
        var builder = new StringBuilder(ChatInstructions);
        var contextBlock = BuildLiveContextBlock(liveContext);
        if (contextBlock.Length > 0)
        {
            builder.AppendLine();
            builder.AppendLine();
            builder.Append(contextBlock);
        }
        if (tools is { Count: > 0 })
        {
            builder.AppendLine();
            builder.AppendLine();
            builder.Append(ToolProtocolInstructions);
            builder.AppendLine();
            builder.AppendLine();
            builder.AppendLine("Tool schemas:");
            foreach (var tool in tools)
            {
                builder.AppendLine($"- {tool.Name}: {tool.Description}");
                builder.AppendLine($"  parameters: {tool.ParametersSchemaJson}");
            }
        }
        return builder.ToString();
    }

    /// <summary>Builds the anti-guilt daily reflection prompt (mirrors the macOS prompt).</summary>
    public static string BuildReflectionPrompt(DailyErgonomicStats stats, AdaptationProfile? adaptation, ErgonomicHistory? history)
    {
        stats ??= new DailyErgonomicStats();
        var activeHours = (stats.ActiveDeskSecondsToday / 3600.0).ToString("0.0", CultureInfo.InvariantCulture);
        var activeDays7 = history?.ActiveMovementDays(7);
        var dominantWork = adaptation?.DominantWorkCategoryToday()?.DisplayName() ?? "General Desk Work";

        string weeklyContext;
        if (activeDays7 is int days)
        {
            var totals = history!.SittingBoutTotals(7);
            var under60 = totals.GetValueOrDefault(SittingBoutBucket.Under30m)
                          + totals.GetValueOrDefault(SittingBoutBucket.Between30And60m);
            var over60 = totals.GetValueOrDefault(SittingBoutBucket.Over60m);
            weeklyContext = $"Last 7 days: moved on {days}/7 days, sitting bouts <60m: {under60}, sitting bouts 60m+: {over60}.";
        }
        else
        {
            weeklyContext = "Weekly history: just starting.";
        }

        var builder = new StringBuilder();
        builder.AppendLine("Write 1 warm, guilt-free sentence (under 26 words) reflecting on desk movement rhythm using only these facts:");
        builder.AppendLine(
            $"Today: {activeHours}h active, {stats.StretchesCompleted} stretches, {stats.EyeResetsCompleted} eye resets, " +
            $"{stats.NaturalBreaksCredited} away breaks, longest sit {(int)(stats.LongestSittingStreakSeconds / 60)}m, " +
            $"work mode {dominantWork}.");
        builder.AppendLine(weeklyContext);
        builder.Append("Never mention streaks or guilt. Celebrate steady rhythm.");
        return builder.ToString();
    }

    /// <summary>Builds the batched calendar classification prompt from pre-numbered titles.</summary>
    public static string BuildEventClassificationPrompt(string numberedTitles) =>
        $"Classify these calendar entries:\n{numberedTitles}";

    /// <summary>Compact, private context block injected into chat prompts.</summary>
    public static string BuildLiveContextBlock(CoachLiveContext? context)
    {
        if (context is null) return string.Empty;
        var now = context.Now;
        var schedule = context.Schedule ?? ScheduleInsight.Empty;
        var stats = context.Stats ?? new DailyErgonomicStats();
        var adaptation = context.Adaptation;

        var builder = new StringBuilder();
        builder.AppendLine("Live context (all local and private; never claim data you were not given):");
        builder.AppendLine(
            $"- Now: {now:yyyy-MM-dd HH:mm} ({TimeOfDayLabel(now)}). Activity: {context.Mode.StatusTitle}. " +
            $"Sitting streak: {(int)(stats.ContinuousSittingSeconds / 60)}m.");
        builder.AppendLine(
            $"- Work mode: {context.WorkCategory.DisplayName()}" +
            (string.IsNullOrWhiteSpace(context.FrontmostAppName) ? "." : $" · {context.FrontmostAppName}."));

        var scheduleBits = new List<string>();
        if (schedule.NextMeetingTitle is { Length: > 0 } title && schedule.MinutesUntilNextMeeting is int minutes)
        {
            scheduleBits.Add($"next '{title}' in {minutes}m");
        }
        if (schedule.AvailableGapMinutes is int gap) scheduleBits.Add($"open gap {gap}m");
        if (schedule.IsMeetingMarathonImminent) scheduleBits.Add($"{schedule.UpcomingMarathonMinutes}m back-to-back block imminent");
        if (schedule.MeetingsAheadCount > 0) scheduleBits.Add($"{schedule.MeetingsAheadCount} meetings ahead");
        scheduleBits.Add($"load {(schedule.ActiveMeetingLoad ?? schedule.UpcomingMaxLoad).ToRaw()}");
        if (!string.IsNullOrWhiteSpace(schedule.SummaryBanner)) scheduleBits.Add(schedule.SummaryBanner!);
        builder.AppendLine($"- Schedule: {string.Join("; ", scheduleBits)}.");

        builder.AppendLine(
            $"- Today: {(stats.ActiveDeskSecondsToday / 3600.0).ToString("0.0", CultureInfo.InvariantCulture)}h active, " +
            $"{stats.StretchesCompleted} stretches, {stats.EyeResetsCompleted} eye resets, " +
            $"{stats.NaturalBreaksCredited} away breaks, longest sit {(int)(stats.LongestSittingStreakSeconds / 60)}m.");

        if (context.History is { } history)
        {
            var totals = history.SittingBoutTotals(7);
            var under60 = totals.GetValueOrDefault(SittingBoutBucket.Under30m)
                          + totals.GetValueOrDefault(SittingBoutBucket.Between30And60m);
            var over60 = totals.GetValueOrDefault(SittingBoutBucket.Over60m);
            builder.AppendLine(
                $"- Last 7 days: moved on {history.ActiveMovementDays(7)}/7 days; bouts <60m: {under60}; bouts 60m+: {over60}.");
        }

        var recentRegionList = stats.RecentRegions ?? new List<BodyRegion>();
        var recent = recentRegionList.Skip(Math.Max(0, recentRegionList.Count - 4))
            .Select(r => r.DisplayName().ToLowerInvariant()).ToList();
        if (recent.Count > 0) builder.AppendLine($"- Recently stretched: {string.Join(", ", recent)}.");

        var preferred = adaptation?.TopPreferredRegions(3) ?? Array.Empty<BodyRegion>();
        if (preferred.Count > 0)
        {
            builder.AppendLine($"- Preferred regions: {string.Join(", ", preferred.Select(r => r.DisplayName().ToLowerInvariant()))}.");
        }

        if (context.Prayer is { } prayer)
        {
            var prayerBits = new List<string>();
            if (prayer.NextPrayer is { } next)
            {
                var countdown = prayer.TimeUntilNextPrayer is { } until ? TimeText.Duration(until) : "soon";
                prayerBits.Add($"next {next.Prayer.DisplayName()} in {countdown} at {TimeText.Short(next.EffectiveTime)}");
            }
            if (prayer.CurrentWindow is { } window)
            {
                prayerBits.Add($"{window.Prayer.DisplayName()} window open");
            }
            prayerBits.Add($"{prayer.CompletedPrayersToday.Count} of 5 completed today");
            if (!string.IsNullOrWhiteSpace(prayer.LocationLabel)) prayerBits.Add(prayer.LocationLabel);
            builder.AppendLine($"- Prayer: {string.Join("; ", prayerBits)}.");
        }

        if (!string.IsNullOrWhiteSpace(context.UserNote))
        {
            builder.AppendLine($"- User ergonomic note: \"{context.UserNote.Trim()}\".");
        }

        return builder.ToString().TrimEnd();
    }

    private static string BuildRecommendationCatalog()
    {
        var builder = new StringBuilder("Verified Catalog:");
        foreach (var exercise in ExerciseLibrary.Exercises)
        {
            builder.AppendLine();
            builder.Append(
                $"- {exercise.Id}: {exercise.Name} [region={exercise.BodyRegion.ToRaw()}, " +
                $"standing={exercise.RequiresStanding.ToString().ToLowerInvariant()}, {exercise.DurationSeconds}s]");
        }
        return builder.ToString();
    }

    private static string BuildToolProtocol()
    {
        return
            "Tool protocol: when you need live local data or must perform an action, reply with ONLY one JSON object " +
            "inside a ```json fence, of the form " +
            "{\"toolCalls\":[{\"name\":\"<tool>\",\"arguments\":{...}}]}. " +
            "The app executes the calls locally and sends you the results, then you reply to the user in 1-2 calm " +
            "sentences. Call at most one round of tools per user turn, never invent tool results, and never mention the " +
            "protocol to the user. If no tool is needed, answer directly in plain prose with no JSON.";
    }
}

// MARK: - Shared JSON helpers

/// <summary>Finds JSON objects inside free-form model text (fenced blocks or raw objects).</summary>
internal static class CoachJsonScanner
{
    public static IEnumerable<string> EnumerateObjects(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) yield break;
        var trimmed = text!.Trim();

        if (trimmed.StartsWith('{') || trimmed.StartsWith('[')) yield return trimmed;

        foreach (var block in EnumerateFencedBlocks(trimmed)) yield return block;
        foreach (var block in EnumerateBalancedObjects(trimmed)) yield return block;
    }

    private static IEnumerable<string> EnumerateFencedBlocks(string text)
    {
        var index = 0;
        while (index < text.Length)
        {
            var start = text.IndexOf("```", index, StringComparison.Ordinal);
            if (start < 0) yield break;
            var contentStart = start + 3;
            var end = text.IndexOf("```", contentStart, StringComparison.Ordinal);
            if (end < 0) yield break;
            var block = text[contentStart..end];
            var newline = block.IndexOf('\n');
            if (newline >= 0)
            {
                var firstLine = block[..newline].Trim();
                if (firstLine.Length is > 0 and <= 12 && firstLine.All(char.IsLetter)) block = block[(newline + 1)..];
            }
            if (!string.IsNullOrWhiteSpace(block)) yield return block.Trim();
            index = end + 3;
        }
    }

    private static IEnumerable<string> EnumerateBalancedObjects(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] != '{') continue;
            var depth = 0;
            var inString = false;
            var escaped = false;
            var end = -1;
            for (var j = i; j < text.Length; j++)
            {
                var c = text[j];
                if (escaped)
                {
                    escaped = false;
                    continue;
                }
                if (inString)
                {
                    if (c == '\\') escaped = true;
                    else if (c == '"') inString = false;
                    continue;
                }
                if (c == '"')
                {
                    inString = true;
                    continue;
                }
                if (c == '{') depth++;
                else if (c == '}')
                {
                    depth--;
                    if (depth == 0)
                    {
                        end = j;
                        break;
                    }
                }
            }
            if (end > i)
            {
                yield return text[i..(end + 1)];
                i = end;
            }
        }
    }
}

/// <summary>Structured break prescription returned by a language model.</summary>
public sealed record CoachBreakPrescription(string? ExerciseId, string? CoachingNote, string? FocusCue);

/// <summary>Tolerant JSON reader for model output (fenced or bare JSON, snake_case tolerated).</summary>
internal static class CoachJson
{
    private static readonly JsonDocumentOptions ParseOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
    };

    public static CoachBreakPrescription? ParseBreakPrescription(string? text)
    {
        foreach (var candidate in CoachJsonScanner.EnumerateObjects(text))
        {
            JsonElement root;
            try
            {
                using var document = JsonDocument.Parse(candidate, ParseOptions);
                root = document.RootElement.Clone();
            }
            catch (JsonException)
            {
                continue;
            }

            if (!TryFindObjectWithProperty(root, "exerciseId", "exercise_id", out var target)) continue;

            var exerciseId = ReadString(target, "exerciseId", "exercise_id");
            if (string.IsNullOrWhiteSpace(exerciseId)) continue;
            return new CoachBreakPrescription(
                exerciseId!.Trim(),
                ReadString(target, "coachingNote", "coaching_note", "note"),
                ReadString(target, "focusCue", "focus_cue", "cue"));
        }
        return null;
    }

    public static IReadOnlyList<(int Index, string? Category, string? Load)> ParseEventBatch(string? text)
    {
        var results = new List<(int Index, string? Category, string? Load)>();
        foreach (var candidate in CoachJsonScanner.EnumerateObjects(text))
        {
            JsonElement root;
            try
            {
                using var document = JsonDocument.Parse(candidate, ParseOptions);
                root = document.RootElement.Clone();
            }
            catch (JsonException)
            {
                continue;
            }

            if (root.ValueKind == JsonValueKind.Object
                && TryGetPropertyIgnoreCase(root, "items", out var items)
                && items.ValueKind == JsonValueKind.Array)
            {
                root = items;
            }
            CollectItems(root, results);
            if (results.Count > 0) break;
        }
        return results;
    }

    private static void CollectItems(JsonElement element, List<(int Index, string? Category, string? Load)> results)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray()) CollectItems(item, results);
                break;
            case JsonValueKind.Object:
                var index = ReadInt(element, "index", "i");
                if (index is null) return;
                results.Add((index.Value,
                    ReadString(element, "category", "classification"),
                    ReadString(element, "load", "cognitiveLoad", "cognitive_load")));
                break;
        }
    }

    private static bool TryFindObjectWithProperty(JsonElement element, string primary, string alternate, out JsonElement target)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                if (TryGetPropertyIgnoreCase(element, primary, out _) || TryGetPropertyIgnoreCase(element, alternate, out _))
                {
                    target = element;
                    return true;
                }
                foreach (var property in element.EnumerateObject())
                {
                    if (property.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array
                        && TryFindObjectWithProperty(property.Value, primary, alternate, out target))
                    {
                        return true;
                    }
                }
                break;
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    if (TryFindObjectWithProperty(item, primary, alternate, out target)) return true;
                }
                break;
        }
        target = default;
        return false;
    }

    private static string? ReadString(JsonElement element, params string[] names)
    {
        foreach (var name in names)
        {
            if (TryGetPropertyIgnoreCase(element, name, out var property) && property.ValueKind == JsonValueKind.String)
            {
                return property.GetString();
            }
        }
        return null;
    }

    private static int? ReadInt(JsonElement element, params string[] names)
    {
        foreach (var name in names)
        {
            if (!TryGetPropertyIgnoreCase(element, name, out var property)) continue;
            if (property.ValueKind == JsonValueKind.Number && property.TryGetInt32(out var value)) return value;
            if (property.ValueKind == JsonValueKind.String
                && int.TryParse(property.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
            {
                return parsed;
            }
        }
        return null;
    }

    public static bool TryGetPropertyIgnoreCase(JsonElement element, string name, out JsonElement value)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            if (element.TryGetProperty(name, out value)) return true;
            foreach (var property in element.EnumerateObject())
            {
                if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    value = property.Value;
                    return true;
                }
            }
        }
        value = default;
        return false;
    }
}
