namespace Sukun.Core;

/// <summary>Body region targeted by a break; mirrors the macOS exercise taxonomy.</summary>
public enum BodyRegion
{
    [RawValue("neck")] Neck,
    [RawValue("shoulders")] Shoulders,
    [RawValue("chest")] Chest,
    [RawValue("wrists")] Wrists,
    [RawValue("spine")] Spine,
    [RawValue("hips")] Hips,
    [RawValue("legs")] Legs,
    [RawValue("calves")] Calves,
    [RawValue("eyes")] Eyes,
    [RawValue("cardio")] Cardio,
}

public static class BodyRegionInfo
{
    public static string DisplayName(this BodyRegion region) =>
        Localization.Loc.T($"region.{region.ToRaw()}");

    /// <summary>Segoe Fluent Icons glyph used in place of the macOS SF Symbol.</summary>
    public static string Glyph(this BodyRegion region) => region switch
    {
        BodyRegion.Neck => "\uE95E",          // Meditation / person
        BodyRegion.Shoulders => "\uE8D4",     // Contact
        BodyRegion.Chest => "\uEA3A",         // Heart/lung-ish
        BodyRegion.Wrists => "\uE8B9",        // Keyboard
        BodyRegion.Spine => "\uE9D2",         // Fitness
        BodyRegion.Hips => "\uE805",          // Running
        BodyRegion.Legs => "\uE70F",          // Walk-ish
        BodyRegion.Calves => "\uE7F8",        // Steps
        BodyRegion.Eyes => "\uE890",          // View
        BodyRegion.Cardio => "\uE9D6",        // Walking
        _ => "\uE946",
    };
}

public enum BreakKind
{
    [RawValue("eyeReset2020")] EyeReset2020,
    [RawValue("microStretch")] MicroStretch,
    [RawValue("walkingBreak")] WalkingBreak,
}

public static class BreakKindInfo
{
    public static string Title(this BreakKind kind) =>
        Localization.Loc.T($"breakKind.{kind.ToRaw()}");
}

public enum ExerciseSide
{
    [RawValue("neutral")] Neutral,
    [RawValue("right")] Right,
    [RawValue("left")] Left,
    [RawValue("transition")] Transition,
}

public static class ExerciseSideInfo
{
    public static string? BadgeLabel(this ExerciseSide side) => side switch
    {
        ExerciseSide.Right => Localization.Loc.T("side.right"),
        ExerciseSide.Left => Localization.Loc.T("side.left"),
        ExerciseSide.Transition => Localization.Loc.T("side.transition"),
        _ => null,
    };
}

public sealed record ExercisePhase
{
    public string Id { get; init; } = string.Empty;
    public string Headline { get; init; } = string.Empty;
    public string Cue { get; init; } = string.Empty;
    public int DurationSeconds { get; init; } = 1;
    public ExerciseSide Side { get; init; } = ExerciseSide.Neutral;
    public string? SpeechCue { get; init; }

    public ExercisePhase() { }

    public ExercisePhase(string id, string headline, string cue, int durationSeconds,
        ExerciseSide side = ExerciseSide.Neutral, string? speechCue = null)
    {
        Id = id;
        Headline = headline;
        Cue = cue;
        DurationSeconds = Math.Max(1, durationSeconds);
        Side = side;
        SpeechCue = speechCue;
    }
}

public sealed record Exercise
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public BodyRegion BodyRegion { get; init; }
    public BreakKind BreakKind { get; init; }
    public int DurationSeconds { get; init; }
    public string Instructions { get; init; } = string.Empty;
    public string SafetyCue { get; init; } = string.Empty;
    public string EvidenceTag { get; init; } = string.Empty;
    public string Emoji { get; init; } = string.Empty;
    public bool RequiresStanding { get; init; }
    public IReadOnlyList<ExercisePhase> Phases { get; init; } = Array.Empty<ExercisePhase>();

    public Exercise() { }

    public Exercise(string id, string name, BodyRegion bodyRegion, BreakKind breakKind, int durationSeconds,
        string instructions, string safetyCue, string evidenceTag, string emoji, bool requiresStanding,
        IReadOnlyList<ExercisePhase>? phases = null)
    {
        Id = id;
        Name = name;
        BodyRegion = bodyRegion;
        BreakKind = breakKind;
        DurationSeconds = durationSeconds;
        Instructions = instructions;
        SafetyCue = safetyCue;
        EvidenceTag = evidenceTag;
        Emoji = emoji;
        RequiresStanding = requiresStanding;
        Phases = phases ?? Array.Empty<ExercisePhase>();
    }

    /// <summary>Scales or pads the authored phase list to fill an exact total duration.</summary>
    public IReadOnlyList<ExercisePhase> ResolvedPhases(int totalSeconds)
    {
        var safeTotal = Math.Max(1, totalSeconds);
        if (Phases.Count == 0)
        {
            return new[]
            {
                new ExercisePhase(
                    $"{Id}-hold",
                    Name,
                    Instructions,
                    safeTotal,
                    ExerciseSide.Neutral,
                    $"{Name}. {Instructions}"),
            };
        }

        var baseSum = Math.Max(1, Phases.Sum(p => p.DurationSeconds));
        if (baseSum == safeTotal) return Phases.ToList();

        var scale = (double)safeTotal / baseSum;
        var scaled = Phases.Select(phase =>
        {
            var minDuration = phase.Side == ExerciseSide.Transition && safeTotal >= 15 ? 2 : 1;
            var raw = Math.Max(minDuration, (int)Math.Round(phase.DurationSeconds * scale, MidpointRounding.AwayFromZero));
            return phase with { DurationSeconds = raw };
        }).ToList();

        var diff = safeTotal - scaled.Sum(p => p.DurationSeconds);
        var nonTransitions = Enumerable.Range(0, scaled.Count)
            .Where(i => scaled[i].Side != ExerciseSide.Transition)
            .ToList();
        var adjustPool = nonTransitions.Count == 0 ? Enumerable.Range(0, scaled.Count).ToList() : nonTransitions;
        var cursor = 0;
        while (diff != 0 && adjustPool.Count > 0)
        {
            if (diff < 0 && adjustPool.All(i => scaled[i].DurationSeconds <= 1)) break;
            var idx = adjustPool[cursor % adjustPool.Count];
            var current = scaled[idx];
            if (diff > 0)
            {
                scaled[idx] = current with { DurationSeconds = current.DurationSeconds + 1 };
                diff -= 1;
            }
            else if (current.DurationSeconds > 1)
            {
                scaled[idx] = current with { DurationSeconds = current.DurationSeconds - 1 };
                diff += 1;
            }
            cursor += 1;
            if (cursor > adjustPool.Count * 240) break;
        }
        return scaled;
    }
}

public enum BreathStage
{
    [RawValue("inhale")] Inhale,
    [RawValue("topOffInhale")] TopOffInhale,
    [RawValue("hold")] Hold,
    [RawValue("exhale")] Exhale,
}

public static class BreathStageInfo
{
    public static string Label(this BreathStage stage) =>
        Localization.Loc.T($"breathStage.{stage.ToRaw()}");
}

public readonly record struct BreathSample(BreathStage Stage, double Openness, double StageProgress);

public enum BreathCadence
{
    [RawValue("resonance446")] Resonance446,
    [RawValue("physiologicalSigh")] PhysiologicalSigh,
}

public static class BreathCadenceInfo
{
    public static string DisplayName(this BreathCadence cadence) =>
        Localization.Loc.T($"breathCadence.{cadence.ToRaw()}");

    public static string ShortLabel(this BreathCadence cadence) =>
        Localization.Loc.T($"breathCadence.{cadence.ToRaw()}Short");

    public static TimeSpan CycleDuration(this BreathCadence cadence) => cadence switch
    {
        BreathCadence.Resonance446 => TimeSpan.FromSeconds(14),
        BreathCadence.PhysiologicalSigh => TimeSpan.FromSeconds(9),
        _ => TimeSpan.FromSeconds(14),
    };

    /// <summary>Breath phase sample for the elapsed time inside the current cycle.</summary>
    public static BreathSample Sample(this BreathCadence cadence, TimeSpan elapsed)
    {
        var period = cadence.CycleDuration().TotalSeconds;
        var t = elapsed.TotalSeconds % period;
        if (t < 0) t += period;

        static double SmoothStep(double x)
        {
            var c = Math.Clamp(x, 0, 1);
            return c * c * (3 - 2 * c);
        }

        switch (cadence)
        {
            case BreathCadence.Resonance446:
                if (t < 4.0)
                {
                    var p = t / 4.0;
                    return new BreathSample(BreathStage.Inhale, SmoothStep(p), p);
                }
                if (t < 8.0)
                {
                    var p = (t - 4.0) / 4.0;
                    return new BreathSample(BreathStage.Hold, 1.0, p);
                }
                {
                    var p = (t - 8.0) / 6.0;
                    return new BreathSample(BreathStage.Exhale, 1.0 - SmoothStep(p), p);
                }

            case BreathCadence.PhysiologicalSigh:
                if (t < 2.5)
                {
                    var p = t / 2.5;
                    return new BreathSample(BreathStage.Inhale, 0.72 * SmoothStep(p), p);
                }
                if (t < 3.5)
                {
                    var p = (t - 2.5) / 1.0;
                    return new BreathSample(BreathStage.TopOffInhale, 0.72 + 0.28 * SmoothStep(p), p);
                }
                {
                    var p = (t - 3.5) / 5.5;
                    return new BreathSample(BreathStage.Exhale, 1.0 - SmoothStep(p), p);
                }

            default:
                return new BreathSample(BreathStage.Inhale, 0, 0);
        }
    }
}

public sealed record HealthFact(string Id, string Category, string Text, string Source);

public enum SoundTheme
{
    [RawValue("gentleChime")] GentleChime,
    [RawValue("glassBell")] GlassBell,
    [RawValue("subtleTap")] SubtleTap,
    [RawValue("systemGlass")] SystemGlass,
}

public static class SoundThemeInfo
{
    public static string DisplayName(this SoundTheme theme) =>
        Localization.Loc.T($"soundTheme.{theme.ToRaw()}");
}
