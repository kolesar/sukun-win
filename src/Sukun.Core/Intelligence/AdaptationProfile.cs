namespace Sukun.Core;

public enum BreakOutcomeKind
{
    [RawValue("completed")] Completed,
    [RawValue("snoozed")] Snoozed,
    [RawValue("skipped")] Skipped,
    [RawValue("swappedAnother")] SwappedAnother,
}

public enum TimeOfDayBucket
{
    [RawValue("morning")] Morning,
    [RawValue("midday")] Midday,
    [RawValue("afternoon")] Afternoon,
    [RawValue("evening")] Evening,
}

public static class TimeOfDayBucketInfo
{
    public static TimeOfDayBucket FromHour(int hour) => Math.Clamp(hour, 0, 23) switch
    {
        >= 5 and < 12 => TimeOfDayBucket.Morning,
        >= 12 and < 15 => TimeOfDayBucket.Midday,
        >= 15 and < 18 => TimeOfDayBucket.Afternoon,
        _ => TimeOfDayBucket.Evening,
    };

    public static string DisplayName(this TimeOfDayBucket bucket) =>
        Localization.Loc.T($"timeOfDay.{bucket.ToRaw()}");
}

public sealed record BanditContextKey(TimeOfDayBucket TimeBucket, WorkAppCategory WorkCategory, EventLoad EventLoad)
{
    public static BanditContextKey ForHour(int hour, WorkAppCategory workCategory, EventLoad eventLoad) =>
        new(TimeOfDayBucketInfo.FromHour(hour), workCategory, eventLoad);

    public string RawKey => $"{TimeBucket.ToRaw()}|{WorkCategory.ToRaw()}|{EventLoad.ToRaw()}";

    public static BanditContextKey? FromRawKey(string rawKey)
    {
        var parts = rawKey.Split('|', StringSplitOptions.None);
        if (parts.Length != 3) return null;
        if (!RawEnum.TryParseRaw(parts[0], out TimeOfDayBucket time)) return null;
        if (!RawEnum.TryParseRaw(parts[1], out WorkAppCategory work)) return null;
        if (!RawEnum.TryParseRaw(parts[2], out EventLoad load)) return null;
        return new BanditContextKey(time, work, load);
    }

    public string DisplayLabel
    {
        get
        {
            var parts = new List<string> { TimeBucket.DisplayName() };
            if (WorkCategory != WorkAppCategory.Other) parts.Add(WorkCategory.DisplayName());
            switch (EventLoad)
            {
                case EventLoad.HighFocus:
                    parts.Add("Deep Focus");
                    break;
                case EventLoad.Light:
                    parts.Add("Light Load");
                    break;
            }
            return string.Join(" · ", parts);
        }
    }
}

/// <summary>Beta-Bernoulli arm used by the contextual bandit for pacing acceptance and region choice.</summary>
public sealed class ContextualBanditArm
{
    public double Alpha { get; set; } = 2.0;
    public double Beta { get; set; } = 1.0;
    public int Observations { get; set; }

    public ContextualBanditArm() { }

    public ContextualBanditArm(double alpha, double beta, int observations = 0)
    {
        Alpha = Math.Max(0.1, alpha);
        Beta = Math.Max(0.1, beta);
        Observations = Math.Max(0, observations);
    }

    public double Mean
    {
        get
        {
            var denominator = Alpha + Beta;
            return denominator > 0 ? Alpha / denominator : 0.5;
        }
    }

    public void Update(double reward, double weight = 1.0)
    {
        var clampedReward = Math.Clamp(reward, 0, 1);
        var clampedWeight = Math.Max(0.05, weight);

        // Gentle exponential forgetting once mature so pacing adapts to changing routines.
        if (Observations >= 20)
        {
            const double decay = 0.96;
            Alpha = Math.Max(0.5, Alpha * decay);
            Beta = Math.Max(0.5, Beta * decay);
        }

        Alpha += clampedReward * clampedWeight;
        Beta += (1.0 - clampedReward) * clampedWeight;
        Observations += 1;
    }

    /// <summary>Thompson sample from Beta(alpha, beta) via Marsaglia-Tsang gamma sampling.</summary>
    public double SampleThompson(Random random)
    {
        var x = SampleGamma(Alpha, random);
        var y = SampleGamma(Beta, random);
        var sum = x + y;
        return sum > 0 ? x / sum : Mean;
    }

    private static double SampleGamma(double shape, Random random)
    {
        var k = Math.Max(0.05, shape);
        if (k < 1.0)
        {
            var u = Math.Max(1e-12, random.NextDouble());
            return SampleGamma(k + 1.0, random) * Math.Pow(u, 1.0 / k);
        }

        var d = k - 1.0 / 3.0;
        var c = 1.0 / Math.Sqrt(9.0 * d);
        for (var i = 0; i < 64; i++)
        {
            var z = SampleStandardNormal(random);
            var vBase = 1.0 + c * z;
            if (vBase <= 0) continue;
            var v = vBase * vBase * vBase;
            var u = Math.Max(1e-12, random.NextDouble());
            if (u < 1.0 - 0.0331 * (z * z) * (z * z)) return d * v;
            if (Math.Log(u) < 0.5 * z * z + d * (1.0 - v + Math.Log(v))) return d * v;
        }
        return k;
    }

    private static double SampleStandardNormal(Random random)
    {
        var u1 = Math.Max(1e-12, random.NextDouble());
        var u2 = random.NextDouble();
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
    }

    public ContextualBanditArm Clone() => new(Alpha, Beta, Observations);
}

public sealed record ContextualBanditInsight(
    string ContextKey,
    string ContextLabel,
    double AcceptanceRate,
    double PacingMultiplier,
    int Samples,
    IReadOnlyList<BodyRegion> TopRegions);

public sealed class HourAdaptationStats
{
    public int Completions { get; set; }
    public int Snoozes { get; set; }
    public int Skips { get; set; }
    /// <summary>Exponential moving average of acceptance (1.0 always completes, 0.0 always snoozes/skips).</summary>
    public double EmaAcceptance { get; set; } = 0.8;

    public int TotalSamples => Completions + Snoozes + Skips;
}

public readonly record struct HourlyPacingEntry(int Hour, double Multiplier, double Acceptance, int Samples);

/// <summary>
/// On-device contextual bandit over (time of day × work mode × cognitive load) plus per-hour
/// acceptance pacing and body-region affinity. No network involved; mirrors macOS behaviour.
/// </summary>
public sealed class AdaptationProfile
{
    public Dictionary<int, HourAdaptationStats> HourlyStats { get; set; } = new();
    public Dictionary<string, double> ExerciseAffinity { get; set; } = new();
    public Dictionary<string, double> RegionAffinity { get; set; } = new();
    public Dictionary<string, double> AppCategorySecondsToday { get; set; } = new();
    public string LastTrackedDateKey { get; set; } = string.Empty;

    public int TotalCompletions { get; set; }
    public int TotalSnoozes { get; set; }
    public int TotalSkips { get; set; }
    public int TotalSwaps { get; set; }

    public Dictionary<string, ContextualBanditArm> ContextualPacingBandit { get; set; } = new();
    public Dictionary<string, Dictionary<string, ContextualBanditArm>> ContextualRegionBandit { get; set; } = new();

    private readonly Random _random = new();

    public void RolloverDayIfNeeded(string dateKey)
    {
        if (LastTrackedDateKey != dateKey)
        {
            LastTrackedDateKey = dateKey;
            AppCategorySecondsToday = new Dictionary<string, double>();
        }
    }

    public void RecordActiveWork(WorkAppCategory category, double seconds, string dateKey)
    {
        RolloverDayIfNeeded(dateKey);
        if (seconds <= 0) return;
        var key = category.ToRaw();
        AppCategorySecondsToday[key] = AppCategorySecondsToday.GetValueOrDefault(key) + seconds;
    }

    public void RecordOutcome(BreakOutcomeKind outcome, string? exerciseId, BodyRegion? bodyRegion, int hour)
    {
        var clampedHour = Math.Clamp(hour, 0, 23);
        if (!HourlyStats.TryGetValue(clampedHour, out var hourStat))
        {
            hourStat = new HourAdaptationStats();
        }
        const double alpha = 0.3;

        switch (outcome)
        {
            case BreakOutcomeKind.Completed:
                TotalCompletions += 1;
                hourStat.Completions += 1;
                hourStat.EmaAcceptance = (1 - alpha) * hourStat.EmaAcceptance + alpha * 1.0;
                if (exerciseId is not null)
                {
                    DecayAllExerciseAffinities();
                    ExerciseAffinity[exerciseId] = Math.Min(4.0, ExerciseAffinity.GetValueOrDefault(exerciseId) + 1.0);
                }
                if (bodyRegion is BodyRegion region)
                {
                    var key = region.ToRaw();
                    RegionAffinity[key] = Math.Min(4.0, RegionAffinity.GetValueOrDefault(key) + 0.6);
                }
                break;

            case BreakOutcomeKind.Snoozed:
                TotalSnoozes += 1;
                hourStat.Snoozes += 1;
                hourStat.EmaAcceptance = (1 - alpha) * hourStat.EmaAcceptance + alpha * 0.2;
                HourlyStats[clampedHour] = hourStat;
                break;

            case BreakOutcomeKind.Skipped:
                TotalSkips += 1;
                hourStat.Skips += 1;
                hourStat.EmaAcceptance = (1 - alpha) * hourStat.EmaAcceptance + alpha * 0.0;
                if (exerciseId is not null)
                {
                    ExerciseAffinity[exerciseId] = Math.Max(-4.0, ExerciseAffinity.GetValueOrDefault(exerciseId) - 0.6);
                }
                break;

            case BreakOutcomeKind.SwappedAnother:
                TotalSwaps += 1;
                if (exerciseId is not null)
                {
                    ExerciseAffinity[exerciseId] = Math.Max(-4.0, ExerciseAffinity.GetValueOrDefault(exerciseId) - 0.8);
                }
                if (bodyRegion is BodyRegion swappedRegion)
                {
                    var key = swappedRegion.ToRaw();
                    RegionAffinity[key] = Math.Max(-3.0, RegionAffinity.GetValueOrDefault(key) - 0.35);
                }
                break;
        }

        if (outcome != BreakOutcomeKind.SwappedAnother)
        {
            HourlyStats[clampedHour] = hourStat;
        }
    }

    /// <summary>Context-aware bandit update (time of day × work app category × cognitive event load).</summary>
    public void RecordContextualOutcome(BreakOutcomeKind outcome, string? exerciseId, BodyRegion? bodyRegion,
        int hour, WorkAppCategory workCategory, EventLoad eventLoad)
    {
        RecordOutcome(outcome, exerciseId, bodyRegion, hour);

        var context = BanditContextKey.ForHour(hour, workCategory, eventLoad);
        var key = context.RawKey;

        if (outcome != BreakOutcomeKind.SwappedAnother)
        {
            var arm = ContextualPacingBandit.TryGetValue(key, out var existing)
                ? existing
                : new ContextualBanditArm(2.4, 0.6);
            switch (outcome)
            {
                case BreakOutcomeKind.Completed:
                    arm.Update(1.0);
                    break;
                case BreakOutcomeKind.Snoozed:
                    arm.Update(0.25);
                    break;
                case BreakOutcomeKind.Skipped:
                    arm.Update(0.0);
                    break;
            }
            ContextualPacingBandit[key] = arm;
        }

        if (bodyRegion is BodyRegion region && region != BodyRegion.Eyes)
        {
            if (!ContextualRegionBandit.TryGetValue(key, out var arms))
            {
                arms = new Dictionary<string, ContextualBanditArm>();
                ContextualRegionBandit[key] = arms;
            }
            var regionKey = region.ToRaw();
            var arm = arms.TryGetValue(regionKey, out var existingArm) ? existingArm : new ContextualBanditArm();
            switch (outcome)
            {
                case BreakOutcomeKind.Completed:
                    arm.Update(1.0);
                    break;
                case BreakOutcomeKind.SwappedAnother:
                    arm.Update(0.0);
                    break;
                case BreakOutcomeKind.Skipped:
                    arm.Update(0.15, 0.7);
                    break;
                case BreakOutcomeKind.Snoozed:
                    arm.Update(0.35, 0.4);
                    break;
            }
            arms[regionKey] = arm;
        }

        PruneContextualBanditIfNeeded();
    }

    /// <summary>Pacing multiplier from historical acceptance at this hour.</summary>
    public double IntervalMultiplier(int hour)
    {
        var clampedHour = Math.Clamp(hour, 0, 23);
        if (!HourlyStats.TryGetValue(clampedHour, out var stats) || stats.TotalSamples < 3) return 1.0;
        if (stats.EmaAcceptance < 0.45)
        {
            var deficit = Math.Clamp((0.45 - stats.EmaAcceptance) / 0.45, 0, 1);
            return 1.15 + deficit * 0.25;
        }
        if (stats.EmaAcceptance > 0.88 && stats.Completions >= 4) return 0.95;
        return 1.0;
    }

    /// <summary>Context-aware pacing combining the Beta-Bernoulli arm with hourly cadence.</summary>
    public double ContextualIntervalMultiplier(int hour, WorkAppCategory workCategory, EventLoad eventLoad)
    {
        var hourly = IntervalMultiplier(hour);
        var key = BanditContextKey.ForHour(hour, workCategory, eventLoad).RawKey;

        if (ContextualPacingBandit.TryGetValue(key, out var arm) && arm.Observations >= 3)
        {
            var contextMultiplier = PacingMultiplier(arm, eventLoad);
            var blended = 0.7 * contextMultiplier + 0.3 * hourly;
            return Math.Clamp(blended, 0.90, 1.45);
        }

        if (eventLoad == EventLoad.HighFocus && hourly < 1.15) return Math.Min(1.45, hourly + 0.08);
        return hourly;
    }

    /// <summary>Ranks body regions for the active context via posterior mean or Thompson sampling.</summary>
    public IReadOnlyList<BodyRegion> ContextualPreferredRegions(int hour, WorkAppCategory workCategory,
        EventLoad eventLoad, int limit = 3, bool useExploration = false, Random? random = null)
    {
        var rng = random ?? _random;
        var key = BanditContextKey.ForHour(hour, workCategory, eventLoad).RawKey;
        var contextArms = ContextualRegionBandit.TryGetValue(key, out var arms)
            ? arms
            : new Dictionary<string, ContextualBanditArm>();

        var hasContextData = contextArms.Values.Any(a => a.Observations > 0);
        var hasGlobalData = RegionAffinity.Values.Any(v => Math.Abs(v) > 0.2);
        if (!hasContextData && !hasGlobalData) return Array.Empty<BodyRegion>();

        var workBoostSet = workCategory.PreferredRegions().ToHashSet();
        var candidateRegions = Enum.GetValues<BodyRegion>()
            .Where(r => r != BodyRegion.Eyes && r != BodyRegion.Cardio)
            .ToList();

        var scored = candidateRegions.Select(region =>
        {
            var regionKey = region.ToRaw();
            var arm = contextArms.TryGetValue(regionKey, out var existing) ? existing : new ContextualBanditArm();
            var baseScore = useExploration ? arm.SampleThompson(rng) : arm.Mean;
            var globalPrior = RegionAffinity.GetValueOrDefault(regionKey) * 0.05;
            var workPrior = workBoostSet.Contains(region) ? 0.06 : 0.0;
            return (Region: region, Score: baseScore + globalPrior + workPrior);
        });

        return scored
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Region.ToRaw(), StringComparer.Ordinal)
            .Take(limit)
            .Select(x => x.Region)
            .ToList();
    }

    /// <summary>Human-readable summary of top learned contexts for the Insights panel.</summary>
    public IReadOnlyList<ContextualBanditInsight> ContextualInsights(int limit = 4)
    {
        var allKeys = ContextualPacingBandit.Keys.Union(ContextualRegionBandit.Keys).ToList();
        var entries = new List<ContextualBanditInsight>();

        foreach (var rawKey in allKeys)
        {
            var parsed = BanditContextKey.FromRawKey(rawKey);
            if (parsed is null) continue;

            var pacingArm = ContextualPacingBandit.GetValueOrDefault(rawKey);
            var regionArms = ContextualRegionBandit.TryGetValue(rawKey, out var arms)
                ? arms
                : new Dictionary<string, ContextualBanditArm>();
            var regionObservations = regionArms.Values.Sum(a => a.Observations);
            var samples = Math.Max(pacingArm?.Observations ?? 0, regionObservations);
            if (samples == 0) continue;

            var acceptance = pacingArm?.Mean ?? 0.8;
            var multiplier = pacingArm is null ? 1.0 : PacingMultiplier(pacingArm, parsed.EventLoad);
            var topRegions = regionArms
                .Where(kvp => kvp.Value.Observations > 0 && kvp.Value.Mean >= 0.55)
                .OrderByDescending(kvp => kvp.Value.Mean)
                .ThenByDescending(kvp => kvp.Value.Observations)
                .Select(kvp => RawEnum.TryParseRaw(kvp.Key, out BodyRegion region) ? region : (BodyRegion?)null)
                .Where(r => r is not null)
                .Take(2)
                .Select(r => r!.Value)
                .ToList();

            entries.Add(new ContextualBanditInsight(
                rawKey, parsed.DisplayLabel, acceptance, multiplier, samples, topRegions));
        }

        return entries
            .OrderByDescending(e => e.Samples)
            .ThenBy(e => e.ContextLabel, StringComparer.Ordinal)
            .Take(limit)
            .ToList();
    }

    public WorkAppCategory? DominantWorkCategoryToday()
    {
        var best = AppCategorySecondsToday.OrderByDescending(kvp => kvp.Value).FirstOrDefault();
        if (best.Value >= 120 && RawEnum.TryParseRaw(best.Key, out WorkAppCategory category))
        {
            return category;
        }
        return null;
    }

    public IReadOnlyList<(WorkAppCategory Category, double Seconds)> WorkBreakdownToday() =>
        AppCategorySecondsToday
            .Where(kvp => kvp.Value >= 10 && RawEnum.TryParseRaw(kvp.Key, out WorkAppCategory _))
            .Select(kvp => (RawEnum.ParseRaw<WorkAppCategory>(kvp.Key), kvp.Value))
            .OrderByDescending(x => x.Value)
            .ToList();

    public IReadOnlyList<BodyRegion> TopPreferredRegions(int limit = 3) =>
        RegionAffinity
            .Where(kvp => kvp.Value > 0.2)
            .OrderByDescending(kvp => kvp.Value)
            .Select(kvp => RawEnum.TryParseRaw(kvp.Key, out BodyRegion r) ? r : (BodyRegion?)null)
            .Where(r => r is not null)
            .Take(limit)
            .Select(r => r!.Value)
            .ToList();

    public HashSet<string> AvoidedExerciseIds() =>
        ExerciseAffinity.Where(kvp => kvp.Value <= -1.0).Select(kvp => kvp.Key).ToHashSet();

    public IReadOnlyList<string> FavoredExerciseNames(int limit = 3) =>
        ExerciseAffinity
            .Where(kvp => kvp.Value > 0.3)
            .OrderByDescending(kvp => kvp.Value)
            .Select(kvp => ExerciseLibrary.WithId(kvp.Key)?.Name)
            .Where(n => n is not null)
            .Take(limit)
            .Select(n => n!)
            .ToList();

    public IReadOnlyList<string> AvoidedExerciseNames() =>
        AvoidedExerciseIds()
            .OrderBy(id => id, StringComparer.Ordinal)
            .Select(id => ExerciseLibrary.WithId(id)?.Name)
            .Where(n => n is not null)
            .Select(n => n!)
            .ToList();

    public IReadOnlyList<HourlyPacingEntry> HourlyPacingAdjustments() =>
        HourlyStats.Keys.OrderBy(h => h)
            .Where(hour => HourlyStats.TryGetValue(hour, out var stats) && stats.TotalSamples > 0)
            .Select(hour =>
            {
                var stats = HourlyStats[hour];
                return new HourlyPacingEntry(hour, IntervalMultiplier(hour), stats.EmaAcceptance, stats.TotalSamples);
            })
            .ToList();

    public IReadOnlyList<string> AdaptedHoursDescription() =>
        HourlyStats.Keys.OrderBy(h => h)
            .Where(hour => HourlyStats.TryGetValue(hour, out var stats)
                           && stats.TotalSamples >= 3
                           && stats.EmaAcceptance < 0.45)
            .Select(hour => hour.ToString("00") + ":00")
            .ToList();

    public string? InsightSummary()
    {
        var parts = new List<string>();
        var extendedHours = AdaptedHoursDescription();
        if (extendedHours.Count > 0)
        {
            parts.Add(Localization.Loc.T("adaptation.longerPacing", string.Join(", ", extendedHours.Take(3))));
        }
        else if (ContextualInsights(1).FirstOrDefault() is { } strongContext && strongContext.Samples >= 3)
        {
            if (strongContext.PacingMultiplier > 1.05)
            {
                parts.Add(Localization.Loc.T("adaptation.calmerPacing", strongContext.ContextLabel));
            }
            else if (strongContext.TopRegions.Count > 0)
            {
                parts.Add(Localization.Loc.T("adaptation.favors",
                    strongContext.ContextLabel,
                    string.Join(" & ", strongContext.TopRegions.Select(r => r.DisplayName()))));
            }
        }

        var favored = TopPreferredRegions(2).Select(r => r.DisplayName()).ToList();
        if (favored.Count > 0 && parts.Count == 0)
        {
            parts.Add(Localization.Loc.T("adaptation.favorsShort", string.Join(" & ", favored)));
        }

        if (DominantWorkCategoryToday() is { } dominant && dominant != WorkAppCategory.Other)
        {
            parts.Add(Localization.Loc.T("adaptation.mode", dominant.DisplayName()));
        }

        return parts.Count == 0 ? null : Localization.Loc.T("adaptation.prefix", string.Join(" · ", parts));
    }

    private static double PacingMultiplier(ContextualBanditArm arm, EventLoad eventLoad)
    {
        if (arm.Observations < 3) return 1.0;
        var acceptance = arm.Mean;
        if (acceptance < 0.50)
        {
            var deficit = Math.Clamp((0.50 - acceptance) / 0.50, 0, 1);
            var loadBonus = eventLoad == EventLoad.HighFocus ? 0.05 : 0.0;
            return Math.Min(1.45, 1.12 + deficit * 0.28 + loadBonus);
        }
        if (acceptance > 0.85 && arm.Observations >= 4) return 0.95;
        return 1.0;
    }

    private void PruneContextualBanditIfNeeded()
    {
        const int maxContexts = 64;
        if (ContextualPacingBandit.Count > maxContexts)
        {
            var keep = ContextualPacingBandit
                .OrderByDescending(kvp => kvp.Value.Observations)
                .Take(maxContexts)
                .Select(kvp => kvp.Key)
                .ToHashSet();
            ContextualPacingBandit = ContextualPacingBandit
                .Where(kvp => keep.Contains(kvp.Key))
                .ToDictionary(kvp => kvp.Key, kvp => kvp.Value);
        }

        if (ContextualRegionBandit.Count > maxContexts)
        {
            var keep = ContextualRegionBandit
                .OrderByDescending(kvp => kvp.Value.Values.Sum(a => a.Observations))
                .Take(maxContexts)
                .Select(kvp => kvp.Key)
                .ToHashSet();
            ContextualRegionBandit = ContextualRegionBandit
                .Where(kvp => keep.Contains(kvp.Key))
                .ToDictionary(kvp => kvp.Key, kvp => kvp.Value);
        }
    }

    private void DecayAllExerciseAffinities()
    {
        foreach (var key in ExerciseAffinity.Keys.ToList())
        {
            ExerciseAffinity[key] *= 0.96;
        }
    }
}
