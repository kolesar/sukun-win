using System.Globalization;
using System.Text;
using System.Text.Json;
using Sukun.Core.Prayer;

namespace Sukun.Core;

/// <summary>
/// Deterministic local execution for the six coach tools. Each call performs its real local
/// effect (records the ergonomic note, pause window, or selected stretch) and then forwards to
/// the app-provided <see cref="CoachActionHandlers"/> when they exist.
/// </summary>
public sealed class BreakCoachTools : ICoachToolDispatcher
{
    private readonly CoachActionHandlers _handlers;

    public BreakCoachTools(CoachActionHandlers? handlers = null) => _handlers = handlers ?? CoachActionHandlers.Empty;

    /// <summary>The six tool definitions this dispatcher understands.</summary>
    public IReadOnlyList<CoachToolDefinition> Definitions => CoachToolCatalog.All;

    /// <summary>Most recent ergonomic focus note saved through <c>updateFocusNote</c>.</summary>
    public string FocusNote { get; private set; } = string.Empty;

    /// <summary>Minutes requested by the last <c>pauseBreaks</c> call (already clamped 5-240).</summary>
    public int? LastPauseMinutes { get; private set; }

    /// <summary>Local pause window end produced by the last <c>pauseBreaks</c> call.</summary>
    public DateTime? PausedUntil { get; private set; }

    /// <summary>Region targeted by the last <c>startStretchForRegion</c> call.</summary>
    public BodyRegion? LastStretchRegion { get; private set; }

    /// <summary>Exercise selected locally by the last <c>startStretchForRegion</c> call.</summary>
    public Exercise? LastStretchExercise { get; private set; }

    /// <inheritdoc />
    public async Task<CoachToolResult> InvokeAsync(CoachToolCall call, CancellationToken cancellationToken = default)
    {
        if (call is null) return CoachToolResult.Error(string.Empty, "No tool call supplied.");
        var definition = CoachToolCatalog.WithName(call.Name);
        if (definition is null) return CoachToolResult.Error(call.Name, $"Unknown tool \"{call.Name}\".");

        try
        {
            switch (definition.Name)
            {
                case CoachToolCatalog.InspectScheduleName:
                {
                    var purpose = call.GetString("purpose") ?? "plan a break";
                    var text = await _handlers.ScheduleSummary(cancellationToken).ConfigureAwait(false);
                    return CoachToolResult.Success(definition.Name, Normalize(text, $"No schedule detail available for {purpose}."));
                }

                case CoachToolCatalog.InspectErgonomicStatsName:
                {
                    var detail = call.GetString("detail") ?? "today's rhythm";
                    var text = await _handlers.StatsSummary(cancellationToken).ConfigureAwait(false);
                    return CoachToolResult.Success(definition.Name, Normalize(text, $"No ergonomic stats available for {detail}."));
                }

                case CoachToolCatalog.UpdateFocusNoteName:
                {
                    var note = (call.GetString("note") ?? string.Empty).Trim();
                    if (note.Length == 0) return CoachToolResult.Error(definition.Name, "A focus note is required.");
                    FocusNote = note;
                    var text = await _handlers.UpdateFocusNote(note, cancellationToken).ConfigureAwait(false);
                    return CoachToolResult.Success(definition.Name, Normalize(text, CoachSummaries.FocusNoteApplied(note)));
                }

                case CoachToolCatalog.PauseBreaksName:
                {
                    var minutes = Math.Clamp(
                        call.GetInt32("minutes") ?? 60,
                        CoachToolCatalog.MinimumPauseMinutes,
                        CoachToolCatalog.MaximumPauseMinutes);
                    LastPauseMinutes = minutes;
                    PausedUntil = DateTime.Now.AddMinutes(minutes);
                    var text = await _handlers.PauseMinutes(minutes, cancellationToken).ConfigureAwait(false);
                    return CoachToolResult.Success(definition.Name, Normalize(text, CoachSummaries.Pause(minutes)));
                }

                case CoachToolCatalog.InspectPrayerScheduleName:
                {
                    var detail = call.GetString("detail") ?? "next prayer";
                    var text = await _handlers.PrayerSummary(cancellationToken).ConfigureAwait(false);
                    return CoachToolResult.Success(
                        definition.Name,
                        Normalize(text, $"No prayer timing available for {detail}; Prayer First may be turned off."));
                }

                case CoachToolCatalog.StartStretchForRegionName:
                {
                    var region = ParseRegion(call.GetString("region"));
                    var exercise = CoachExercisePlanner.SelectForRegion(region);
                    LastStretchRegion = region;
                    LastStretchExercise = exercise;
                    var text = await _handlers.StartStretchForRegion(region, cancellationToken).ConfigureAwait(false);
                    return CoachToolResult.Success(
                        definition.Name,
                        Normalize(text, CoachSummaries.StretchRequest(region, exercise)));
                }

                default:
                    return CoachToolResult.Error(call.Name, $"Unknown tool \"{call.Name}\".");
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return CoachToolResult.Error(definition.Name, $"{definition.Name} failed locally: {ex.Message}");
        }
    }

    /// <summary>Parses a tool region argument, defaulting to the neck exactly like the macOS tool.</summary>
    public static BodyRegion ParseRegion(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return BodyRegion.Neck;
        if (RawEnum.TryParseRaw<BodyRegion>(raw.Trim(), out var region)) return region;

        // Tolerate the singular/plural variants models commonly emit.
        return raw.Trim().ToLowerInvariant() switch
        {
            "eye" => BodyRegion.Eyes,
            "shoulder" => BodyRegion.Shoulders,
            "wrist" or "hand" or "hands" => BodyRegion.Wrists,
            "hip" => BodyRegion.Hips,
            "calf" or "ankle" => BodyRegion.Calves,
            "leg" or "quad" or "quads" => BodyRegion.Legs,
            "back" or "lumbar" => BodyRegion.Spine,
            "cardio" or "walk" or "walking" => BodyRegion.Cardio,
            _ => BodyRegion.Neck,
        };
    }

    private static string Normalize(string? text, string fallback)
    {
        var trimmed = (text ?? string.Empty).Trim();
        return trimmed.Length == 0 ? fallback : trimmed;
    }
}

/// <summary>
/// Locates and parses tool calls from model text. Accepted shapes are a bare JSON object, a
/// <c>{"toolCalls":[...]}</c> wrapper, OpenAI's <c>{"function":{"name":...}}</c> shape, and the
/// same objects inside a <c>```json</c> fence. Unknown tool names are ignored.
/// </summary>
public static class CoachToolCallParser
{
    public static IReadOnlyList<CoachToolCall> Parse(string? text)
    {
        var calls = new List<CoachToolCall>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var candidate in CoachJsonScanner.EnumerateObjects(text))
        {
            JsonElement root;
            try
            {
                using var document = JsonDocument.Parse(candidate, new JsonDocumentOptions
                {
                    AllowTrailingCommas = true,
                    CommentHandling = JsonCommentHandling.Skip,
                });
                root = document.RootElement.Clone();
            }
            catch (JsonException)
            {
                continue;
            }

            foreach (var call in ReadCalls(root))
            {
                var key = call.Name + "|" + call.RawArguments;
                if (seen.Add(key)) calls.Add(call);
            }
        }
        return calls;
    }

    /// <summary>True when the text contains at least one well-formed tool call.</summary>
    public static bool ContainsToolCall(string? text) => Parse(text).Count > 0;

    private static IEnumerable<CoachToolCall> ReadCalls(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    foreach (var call in ReadCalls(item)) yield return call;
                }
                break;

            case JsonValueKind.Object:
                if (CoachJson.TryGetPropertyIgnoreCase(element, "toolCalls", out var toolCalls)
                    || CoachJson.TryGetPropertyIgnoreCase(element, "tool_calls", out toolCalls))
                {
                    foreach (var call in ReadCalls(toolCalls)) yield return call;
                    yield break;
                }

                var singleCall = ReadSingleCall(element);
                if (singleCall is not null) yield return singleCall;
                break;
        }
    }

    private static CoachToolCall? ReadSingleCall(JsonElement element)
    {
        string? name = null;
        JsonElement arguments = default;

        if (CoachJson.TryGetPropertyIgnoreCase(element, "name", out var nameProperty)
            && nameProperty.ValueKind == JsonValueKind.String)
        {
            name = nameProperty.GetString();
        }
        if (name is null
            && CoachJson.TryGetPropertyIgnoreCase(element, "tool", out var toolProperty)
            && toolProperty.ValueKind == JsonValueKind.String)
        {
            name = toolProperty.GetString();
        }
        if (CoachJson.TryGetPropertyIgnoreCase(element, "function", out var functionProperty))
        {
            if (functionProperty.ValueKind == JsonValueKind.Object)
            {
                if (name is null
                    && CoachJson.TryGetPropertyIgnoreCase(functionProperty, "name", out var functionName)
                    && functionName.ValueKind == JsonValueKind.String)
                {
                    name = functionName.GetString();
                }
                if (CoachJson.TryGetPropertyIgnoreCase(functionProperty, "arguments", out var functionArguments))
                {
                    arguments = functionArguments;
                }
            }
            else if (name is null && functionProperty.ValueKind == JsonValueKind.String)
            {
                name = functionProperty.GetString();
            }
        }

        if (arguments.ValueKind == JsonValueKind.Undefined)
        {
            foreach (var key in new[] { "arguments", "parameters", "args", "input" })
            {
                if (CoachJson.TryGetPropertyIgnoreCase(element, key, out var candidate))
                {
                    arguments = candidate;
                    break;
                }
            }
        }

        var definition = CoachToolCatalog.WithName(name);
        if (definition is null) return null;

        JsonElement objectArguments;
        switch (arguments.ValueKind)
        {
            case JsonValueKind.Object:
                objectArguments = arguments.Clone();
                break;
            case JsonValueKind.String:
            {
                var raw = arguments.GetString();
                objectArguments = TryParseObject(raw) ?? JsonSerializer.SerializeToElement(
                    new Dictionary<string, object?> { ["value"] = raw }, SukunJson.Options);
                break;
            }
            case JsonValueKind.Undefined:
                objectArguments = JsonSerializer.SerializeToElement(new Dictionary<string, object?>(), SukunJson.Options);
                break;
            default:
                objectArguments = JsonSerializer.SerializeToElement(
                    new Dictionary<string, object?> { ["value"] = arguments.GetRawText() }, SukunJson.Options);
                break;
        }

        return new CoachToolCall
        {
            Name = definition.Name,
            Arguments = objectArguments,
            RawArguments = objectArguments.GetRawText(),
        };
    }

    private static JsonElement? TryParseObject(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        try
        {
            using var document = JsonDocument.Parse(raw, new JsonDocumentOptions
            {
                AllowTrailingCommas = true,
                CommentHandling = JsonCommentHandling.Skip,
            });
            return document.RootElement.ValueKind == JsonValueKind.Object
                ? document.RootElement.Clone()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>Keyword ladders and small text helpers shared by the deterministic coach and tools.</summary>
public static class CoachPhrases
{
    /// <summary>Prayer First vocabulary (identical to the macOS deterministic fallback).</summary>
    public static IReadOnlyList<string> PrayerKeywords { get; } = new[]
    {
        "prayer", "namaz", "vakat", "fajr", "dhuhr", "asr", "maghrib", "isha", "dhikr",
    };

    /// <summary>Body-part vocabulary that means "save a focus note" (identical to macOS).</summary>
    public static IReadOnlyList<string> BodyKeywords { get; } = new[]
    {
        "neck", "back", "wrist", "shoulder", "hip", "leg", "calf", "eye", "seated", "standing",
        "sore", "stiff", "tight", "pain",
    };

    /// <summary>Maps free text onto the first matching body region, in the same priority order as macOS.</summary>
    public static BodyRegion? DetectBodyRegion(string lowerText)
    {
        if (string.IsNullOrEmpty(lowerText)) return null;
        if (lowerText.Contains("eye", StringComparison.Ordinal)) return BodyRegion.Eyes;
        if (lowerText.Contains("neck", StringComparison.Ordinal)) return BodyRegion.Neck;
        if (lowerText.Contains("wrist", StringComparison.Ordinal) || lowerText.Contains("hand", StringComparison.Ordinal))
            return BodyRegion.Wrists;
        if (lowerText.Contains("shoulder", StringComparison.Ordinal)) return BodyRegion.Shoulders;
        if (lowerText.Contains("chest", StringComparison.Ordinal)) return BodyRegion.Chest;
        if (lowerText.Contains("back", StringComparison.Ordinal)
            || lowerText.Contains("spine", StringComparison.Ordinal)
            || lowerText.Contains("lumbar", StringComparison.Ordinal))
            return BodyRegion.Spine;
        if (lowerText.Contains("hip", StringComparison.Ordinal) || lowerText.Contains("glute", StringComparison.Ordinal))
            return BodyRegion.Hips;
        if (lowerText.Contains("calf", StringComparison.Ordinal)
            || lowerText.Contains("calves", StringComparison.Ordinal)
            || lowerText.Contains("ankle", StringComparison.Ordinal))
            return BodyRegion.Calves;
        if (lowerText.Contains("leg", StringComparison.Ordinal) || lowerText.Contains("quad", StringComparison.Ordinal))
            return BodyRegion.Legs;
        return null;
    }

    /// <summary>
    /// Extracts a pause duration in minutes from free text, clamping exactly like the macOS
    /// implementation (hours ×60 clamped to 15..240, minutes clamped to 5..240).
    /// </summary>
    public static int? ExtractMinutes(string text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        var tokens = new List<string>();
        var current = new StringBuilder();
        foreach (var c in text)
        {
            if (char.IsLetterOrDigit(c))
            {
                current.Append(c);
            }
            else if (current.Length > 0)
            {
                tokens.Add(current.ToString());
                current.Clear();
            }
        }
        if (current.Length > 0) tokens.Add(current.ToString());

        for (var index = 0; index < tokens.Count; index++)
        {
            var token = tokens[index];
            var digitCount = 0;
            while (digitCount < token.Length && char.IsDigit(token[digitCount])) digitCount++;
            if (digitCount == 0) continue;

            var digits = token[..digitCount];
            if (!int.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)) continue;

            var attachedSuffix = token[digitCount..];
            var unitToken = attachedSuffix.Length == 0
                ? (index + 1 < tokens.Count ? tokens[index + 1] : string.Empty)
                : attachedSuffix;

            if (unitToken.StartsWith("h", StringComparison.OrdinalIgnoreCase))
            {
                return Math.Min(240, Math.Max(15, value * 60));
            }
            return Math.Min(240, Math.Max(5, value));
        }
        return null;
    }

    /// <summary>Regions implied by a free-text focus note, in priority order.</summary>
    public static IReadOnlyList<BodyRegion> RegionsMentionedIn(string? note)
    {
        var regions = new List<BodyRegion>();
        var lower = (note ?? string.Empty).ToLowerInvariant();
        if (lower.Contains("neck", StringComparison.Ordinal)) regions.Add(BodyRegion.Neck);
        if (lower.Contains("wrist", StringComparison.Ordinal) || lower.Contains("hand", StringComparison.Ordinal))
            regions.Add(BodyRegion.Wrists);
        if (lower.Contains("back", StringComparison.Ordinal)
            || lower.Contains("spine", StringComparison.Ordinal)
            || lower.Contains("lumbar", StringComparison.Ordinal))
            regions.Add(BodyRegion.Spine);
        if (lower.Contains("shoulder", StringComparison.Ordinal)) regions.Add(BodyRegion.Shoulders);
        if (lower.Contains("chest", StringComparison.Ordinal)) regions.Add(BodyRegion.Chest);
        if (lower.Contains("hip", StringComparison.Ordinal)) regions.Add(BodyRegion.Hips);
        if (lower.Contains("calf", StringComparison.Ordinal) || lower.Contains("calves", StringComparison.Ordinal))
            regions.Add(BodyRegion.Calves);
        if (lower.Contains("leg", StringComparison.Ordinal)) regions.Add(BodyRegion.Legs);
        if (lower.Contains("eye", StringComparison.Ordinal)) regions.Add(BodyRegion.Eyes);
        return regions;
    }
}

/// <summary>
/// Deterministic exercise selection and coaching-note composition shared by the service and the
/// deterministic language model. Ports the macOS <c>combinedPreferredRegions</c> and
/// <c>smartFallbackNote</c> helpers.
/// </summary>
internal static class CoachExercisePlanner
{
    public static IReadOnlyList<BodyRegion> CombinedPreferredRegions(BreakCoachContext context, bool useExploration)
    {
        var regions = new List<BodyRegion>(CoachPhrases.RegionsMentionedIn(context.UserNote));
        if (context.Guidance is { PriorityRegions.Count: > 0 } guidance)
        {
            foreach (var region in guidance.PriorityRegions)
            {
                if (!regions.Contains(region)) regions.Add(region);
            }
        }

        var adaptation = context.Adaptation ?? new AdaptationProfile();
        var schedule = context.Schedule ?? ScheduleInsight.Empty;
        var activeLoad = schedule.ActiveMeetingLoad ?? schedule.UpcomingMaxLoad;
        var banditRegions = adaptation.ContextualPreferredRegions(
            context.Now.Hour, context.WorkCategory, activeLoad, limit: 3, useExploration: useExploration);
        foreach (var region in banditRegions)
        {
            if (!regions.Contains(region)) regions.Add(region);
        }

        // During high cognitive load, gently favor calming upper-body and breath-opening stretches.
        if (schedule.IsHighCognitiveLoadContext)
        {
            foreach (var calming in new[] { BodyRegion.Neck, BodyRegion.Chest, BodyRegion.Shoulders })
            {
                if (!regions.Contains(calming)) regions.Add(calming);
            }
        }

        foreach (var region in context.WorkCategory.PreferredRegions())
        {
            if (!regions.Contains(region)) regions.Add(region);
        }
        foreach (var region in adaptation.TopPreferredRegions(2))
        {
            if (!regions.Contains(region)) regions.Add(region);
        }
        return regions;
    }

    /// <summary>Deterministic break selection, mirroring the macOS <c>instantRecommendation</c> call.</summary>
    public static Exercise Select(BreakCoachContext context, string? excludingExerciseId = null)
    {
        var stats = context.Stats ?? new DailyErgonomicStats();
        var schedule = context.Schedule ?? ScheduleInsight.Empty;
        var adaptation = context.Adaptation ?? new AdaptationProfile();

        var sittingMinutes = (int)(stats.ContinuousSittingSeconds / 60);
        var excludedIds = (stats.RecentExerciseIds ?? new List<string>()).ToList();
        if (!string.IsNullOrWhiteSpace(excludingExerciseId)) excludedIds.Add(excludingExerciseId);

        var preferSeated = schedule.ShouldPreferShortSeatedBreak;
        var preferStanding = !preferSeated && context.Guidance?.PreferStanding == true;
        int? maxDuration = preferSeated ? 35 : null;
        var preferred = CombinedPreferredRegions(context, useExploration: true);
        var avoided = adaptation.AvoidedExerciseIds();

        var recentRegions = stats.RecentRegions is null
            ? (IReadOnlyList<BodyRegion>)Array.Empty<BodyRegion>()
            : stats.RecentRegions;
        return ExerciseLibrary.Select(
            context.Kind,
            excludedIds,
            recentRegions,
            sittingMinutes,
            preferSeated,
            preferred,
            avoided,
            maxDuration,
            preferStanding);
    }

    /// <summary>Picks a sensible exercise for a body region when the coach asks to stretch right now.</summary>
    public static Exercise SelectForRegion(BodyRegion region)
    {
        if (region == BodyRegion.Eyes) return ExerciseLibrary.EyeReset;
        var exact = ExerciseLibrary.Exercises.FirstOrDefault(e => e.BodyRegion == region);
        if (exact is not null) return exact;
        return region == BodyRegion.Cardio
            ? ExerciseLibrary.WalkingBreak
            : ExerciseLibrary.Exercises[0];
    }

    /// <summary>Ports the macOS <c>smartFallbackNote</c> tone rules.</summary>
    public static string BuildCoachingNote(BreakCoachContext context, Exercise exercise)
    {
        var schedule = context.Schedule ?? ScheduleInsight.Empty;
        if (!string.IsNullOrWhiteSpace(context.Guidance?.HeadlineReason))
        {
            return context.Guidance!.HeadlineReason!;
        }
        if (schedule.IsMeetingMarathonImminent)
        {
            return $"Prep before your {schedule.UpcomingMarathonMinutes}m meeting block with {exercise.Name}.";
        }
        if (schedule.ShouldPreferShortSeatedBreak && schedule.MinutesUntilNextMeeting is int minutes)
        {
            return $"Quick {exercise.DurationSeconds}s seated reset — {minutes}m before your next call.";
        }
        if (schedule.IsHighCognitiveLoadContext)
        {
            return $"Calm {exercise.DurationSeconds}s {exercise.BodyRegion.DisplayName().ToLowerInvariant()} reset to decompress from high-focus work.";
        }

        return context.WorkCategory switch
        {
            WorkAppCategory.CodingAndWriting =>
                $"Counter {context.WorkCategory.DisplayName().ToLowerInvariant()} posture with a quick {exercise.BodyRegion.DisplayName().ToLowerInvariant()} release.",
            WorkAppCategory.VideoOrComms =>
                $"Unwind from calls and open your posture with {exercise.Name}.",
            _ => string.IsNullOrWhiteSpace(context.Reason) ? exercise.SafetyCue : context.Reason,
        };
    }

    /// <summary>Projects a live snapshot onto a break context, using safe defaults when absent.</summary>
    public static BreakCoachContext FromLive(CoachLiveContext? live, BreakKind kind, string reason) =>
        (live ?? new CoachLiveContext()).ToBreakCoachContext(kind, reason);
}

/// <summary>
/// Renderers for the deterministic tool answers. They produce specific, calm, non-guilt copy
/// grounded in local state so the coach is useful with no network and no LLM.
/// </summary>
public static class CoachSummaries
{
    /// <summary>Status + time-of-day + work-mode line ("Active at desk · Afternoon · Coding & Writing").</summary>
    public static string Status(CoachLiveContext context)
    {
        var builder = new StringBuilder();
        builder.Append(context.Mode.StatusTitle);
        builder.Append(" · ").Append(CoachPrompts.TimeOfDayLabel(context.Now));
        builder.Append(" · ").Append(context.WorkCategory.DisplayName());
        if (!string.IsNullOrWhiteSpace(context.FrontmostAppName))
        {
            builder.Append(" (").Append(context.FrontmostAppName).Append(')');
        }
        builder.Append('.');
        return builder.ToString();
    }

    /// <summary>Schedule summary: next meeting, gap, marathon risk, and cognitive load.</summary>
    public static string Schedule(ScheduleInsight insight, DateTime now)
    {
        insight ??= ScheduleInsight.Empty;
        var parts = new List<string>();

        if (insight.NextMeetingTitle is { Length: > 0 } title && insight.MinutesUntilNextMeeting is int minutes)
        {
            parts.Add($"Next: \"{title}\" in {minutes}m.");
        }
        else if (!string.IsNullOrWhiteSpace(insight.SummaryBanner))
        {
            parts.Add(insight.SummaryBanner!.Trim().TrimEnd('.') + ".");
        }
        else
        {
            parts.Add("No meetings in the next four hours.");
        }

        if (insight.IsMeetingMarathonImminent)
        {
            parts.Add($"{insight.UpcomingMarathonMinutes}m of back-to-back meetings starts soon, so a short reset now is the best window.");
        }
        else if (insight.AvailableGapMinutes is int gap)
        {
            parts.Add(gap switch
            {
                >= 15 => $"That leaves a {gap}m gap — enough for a standing walk or a full stretch.",
                >= 7 => $"That leaves a {gap}m gap — a 30-40s seated stretch fits.",
                _ => $"That leaves a {gap}m gap — one quick seated reset only.",
            });
        }

        if (insight.MeetingsAheadCount > 1)
        {
            parts.Add($"{insight.MeetingsAheadCount} meetings ahead.");
        }

        if (insight.IsHighCognitiveLoadContext)
        {
            parts.Add("High-focus context — calming neck, chest, and shoulder work suits it best.");
        }
        else if ((insight.ActiveMeetingLoad ?? insight.UpcomingMaxLoad) == EventLoad.Light)
        {
            parts.Add("Load looks light today.");
        }

        return string.Join(" ", parts);
    }

    /// <summary>Ergonomic rhythm summary: today's counters, 7-day consistency, and preferred regions.</summary>
    public static string Stats(
        DailyErgonomicStats stats,
        ErgonomicHistory? history = null,
        AdaptationProfile? adaptation = null,
        DateTime? now = null,
        WorkAppCategory category = WorkAppCategory.Other,
        EventLoad load = EventLoad.Standard)
    {
        stats ??= new DailyErgonomicStats();
        var hour = (now ?? DateTime.Now).Hour;
        var builder = new StringBuilder();

        builder.Append("Today: ")
            .Append((stats.ActiveDeskSecondsToday / 3600.0).ToString("0.0", CultureInfo.InvariantCulture))
            .Append("h active, ")
            .Append(stats.StretchesCompleted).Append(stats.StretchesCompleted == 1 ? " stretch, " : " stretches, ")
            .Append(stats.EyeResetsCompleted).Append(stats.EyeResetsCompleted == 1 ? " eye reset, " : " eye resets, ")
            .Append(stats.NaturalBreaksCredited).Append(stats.NaturalBreaksCredited == 1 ? " away break" : " away breaks")
            .Append(", longest sit ").Append((int)(stats.LongestSittingStreakSeconds / 60)).Append("m.")
            .Append(" Sitting streak ").Append((int)(stats.ContinuousSittingSeconds / 60)).Append("m.");

        if (history is not null)
        {
            var totals = history.SittingBoutTotals(7);
            var under60 = totals.GetValueOrDefault(SittingBoutBucket.Under30m)
                          + totals.GetValueOrDefault(SittingBoutBucket.Between30And60m);
            var over60 = totals.GetValueOrDefault(SittingBoutBucket.Over60m);
            builder.Append(" Last 7 days: moved on ").Append(history.ActiveMovementDays(7)).Append("/7 days");
            if (under60 + over60 > 0)
            {
                builder.Append(" (").Append(under60).Append(" shorter bouts vs ").Append(over60).Append(" 60m+ bouts)");
            }
            builder.Append('.');
        }

        var recentRegionList = stats.RecentRegions ?? new List<BodyRegion>();
        var recent = recentRegionList.Skip(Math.Max(0, recentRegionList.Count - 4))
            .Select(r => r.DisplayName().ToLowerInvariant()).Distinct().ToList();
        if (recent.Count > 0)
        {
            builder.Append(" Recently stretched: ").Append(string.Join(", ", recent)).Append('.');
        }

        var preferred = new List<BodyRegion>();
        if (adaptation is not null)
        {
            preferred.AddRange(adaptation.ContextualPreferredRegions(hour, category, load, limit: 3));
        }
        if (preferred.Count == 0 && adaptation is not null)
        {
            preferred.AddRange(adaptation.TopPreferredRegions(3));
        }
        if (preferred.Count > 0)
        {
            builder.Append(" Preferred now: ")
                .Append(string.Join(", ", preferred.Select(r => r.DisplayName().ToLowerInvariant())))
                .Append('.');
        }

        return builder.ToString();
    }

    /// <summary>Prayer summary from the live status snapshot (and full schedule when supplied).</summary>
    public static string Prayer(PrayerStatusSnapshot? snapshot, DailyPrayerSchedule? schedule = null)
    {
        if (snapshot is null && schedule is null)
        {
            return "Prayer First isn't configured yet, so I don't have prayer times to plan around.";
        }

        var parts = new List<string>();
        if (schedule is not null)
        {
            var times = schedule.ObligatoryEntries
                .Select(entry => $"{entry.Prayer.DisplayName()} {TimeText.Short(entry.EffectiveTime)}")
                .ToList();
            if (times.Count > 0)
            {
                var location = string.IsNullOrWhiteSpace(schedule.LocationLabel) ? string.Empty : $" ({schedule.LocationLabel})";
                parts.Add($"Today{location}: {string.Join(" · ", times)}.");
            }
        }

        if (snapshot is not null)
        {
            if (snapshot.NextPrayer is { } next)
            {
                var countdown = snapshot.TimeUntilNextPrayer is { } until ? TimeText.Duration(until) : "soon";
                parts.Add($"{next.Prayer.DisplayName()} is next in {countdown} at {TimeText.Short(next.EffectiveTime)}.");
            }
            else if (snapshot.CurrentWindow is { } window)
            {
                parts.Add($"{window.Prayer.DisplayName()} window is open until {TimeText.Short(window.WindowEnd)}.");
            }
            var completed = snapshot.CompletedPrayersToday.Count;
            parts.Add($"{completed} of 5 prayers completed today.");
        }

        if (parts.Count == 0) return "No prayer times cached for today yet.";
        return string.Join(" ", parts);
    }

    /// <summary>Confirmation text after recording an ergonomic focus note.</summary>
    public static string FocusNoteApplied(string note)
    {
        var trimmed = (note ?? string.Empty).Trim();
        if (trimmed.Length == 0) return "No note saved.";
        var regions = CoachPhrases.RegionsMentionedIn(trimmed);
        var focus = regions.Count > 0
            ? string.Join(" and ", regions.Select(r => r.DisplayName().ToLowerInvariant()))
            : "your next breaks";
        return $"Noted — I'll favor {focus} in your next breaks.";
    }

    /// <summary>Confirmation text for a local reminder pause.</summary>
    public static string Pause(int minutes) =>
        $"Reminders paused for {minutes} minutes. I'll stay quiet and pick up when you're ready.";

    /// <summary>Launch copy for an immediate stretch, including safety cue.</summary>
    public static string StretchRequest(BodyRegion region, Exercise exercise)
    {
        var safety = (exercise.SafetyCue ?? string.Empty).Trim();
        var head = $"Starting {exercise.Name} ({exercise.DurationSeconds}s) for your {region.DisplayName().ToLowerInvariant()}.";
        return safety.Length == 0 ? head : $"{head} {safety}";
    }
}
