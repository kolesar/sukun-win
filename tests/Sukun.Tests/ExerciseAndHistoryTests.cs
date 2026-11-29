using Sukun.Core;

namespace Sukun.Tests;

public static class ExerciseLibraryTests
{
    [Test]
    public static void Library_Has_EyeReset_And_Twelve_MicroExercises()
    {
        Assert.Equal(12, ExerciseLibrary.Exercises.Count);
        Assert.Equal(11, ExerciseLibrary.Exercises.Count(e => e.BreakKind == BreakKind.MicroStretch));
        Assert.Equal("eye-20-20-20", ExerciseLibrary.EyeReset.Id);
        Assert.Equal("circulation-walk", ExerciseLibrary.WalkingBreak.Id);
    }

    [Test]
    public static void Guided_Pacing_Gives_Enough_Time_For_Each_Hold()
    {
        var chin = ExerciseLibrary.WithId("chin-tucks")!;
        Assert.True(chin.DurationSeconds >= 30, "chin tucks should not be compressed below 30 seconds");
        Assert.True(chin.Phases.Where(p => p.Id.EndsWith("-in", StringComparison.Ordinal))
            .All(p => p.DurationSeconds >= 5), "each chin glide needs a 5-second hold");

        var calf = ExerciseLibrary.WithId("calf-raise-ankle-pump")!;
        Assert.True(calf.Phases.Where(p => p.Id.Contains("-up", StringComparison.Ordinal))
            .All(p => p.DurationSeconds >= 4), "each calf rise needs a readable 4-second hold");

        var eye = ExerciseLibrary.EyeReset;
        Assert.True(eye.Phases.Sum(p => p.DurationSeconds) >= 20, "20-20-20 needs at least 20 seconds");
    }
    [Test]
    public static void EyeReset_Always_Returns_The_Eye_Exercise()
    {
        var picked = ExerciseLibrary.Select(BreakKind.EyeReset2020, Array.Empty<string>(),
            Array.Empty<BodyRegion>(), continuousSittingMinutes: 5);
        Assert.Equal(ExerciseLibrary.EyeReset.Id, picked.Id);
    }

    [Test]
    public static void Long_Sitting_Forces_A_Walking_Break()
    {
        var picked = ExerciseLibrary.Select(BreakKind.MicroStretch, Array.Empty<string>(),
            Array.Empty<BodyRegion>(), continuousSittingMinutes: 95);
        Assert.Equal(ExerciseLibrary.WalkingBreak.Id, picked.Id);
    }

    [Test]
    public static void Selector_Prefers_Preferred_Region_When_Unvisited()
    {
        var picked = ExerciseLibrary.Select(
            BreakKind.MicroStretch,
            recentIds: Array.Empty<string>(),
            recentRegions: Array.Empty<BodyRegion>(),
            continuousSittingMinutes: 20,
            preferSeated: false,
            preferredRegions: new[] { BodyRegion.Wrists });
        Assert.Equal(BodyRegion.Wrists, picked.BodyRegion);
    }

    [Test]
    public static void Selector_Avoids_Recently_Visited_Regions_And_Ids()
    {
        var recentRegions = new[] { BodyRegion.Wrists, BodyRegion.Neck, BodyRegion.Shoulders };
        var recentIds = new[] { "chin-tucks", "scapular-retractions", "wrist-median-glide", "lateral-neck-tilt" };
        var picked = ExerciseLibrary.Select(BreakKind.MicroStretch, recentIds, recentRegions, 20);
        Assert.False(recentIds.Contains(picked.Id), $"picked a recent id: {picked.Id}");
        Assert.False(recentRegions.Contains(picked.BodyRegion), $"picked a recent region: {picked.BodyRegion}");
    }

    [Test]
    public static void Seated_Preference_Excludes_Standing_Exercises()
    {
        for (var i = 0; i < 40; i++)
        {
            var picked = ExerciseLibrary.Select(
                BreakKind.MicroStretch,
                Array.Empty<string>(),
                Array.Empty<BodyRegion>(),
                20,
                preferSeated: true,
                preferredRegions: new[] { BodyRegion.Hips, BodyRegion.Legs, BodyRegion.Calves });
            Assert.False(picked.RequiresStanding, $"standing exercise chosen: {picked.Id}");
            Assert.NotEqual(BreakKind.WalkingBreak, picked.BreakKind);
        }
    }

    [Test]
    public static void Avoided_Exercises_Are_Skipped_When_Alternatives_Exist()
    {
        var avoided = ExerciseLibrary.Exercises
            .Where(e => e.BreakKind == BreakKind.MicroStretch && !e.RequiresStanding)
            .Take(6)
            .Select(e => e.Id)
            .ToHashSet();

        var picked = ExerciseLibrary.Select(
            BreakKind.MicroStretch,
            Array.Empty<string>(),
            Array.Empty<BodyRegion>(),
            20,
            preferSeated: true,
            avoidedIds: avoided);

        Assert.False(avoided.Contains(picked.Id), $"picked avoided exercise {picked.Id}");
    }

    [Test]
    public static void Alternative_Prefers_MicroStretch_Before_A_Walk()
    {
        var alternative = ExerciseLibrary.SelectAlternative(
            "wrist-median-glide", new HashSet<string> { "wrist-median-glide" });
        Assert.Equal(BreakKind.MicroStretch, alternative.BreakKind);
        Assert.NotEqual("wrist-median-glide", alternative.Id);
    }

    [Test]
    public static void Phase_Scaling_Fills_Exact_Duration()
    {
        var chinTucks = ExerciseLibrary.WithId("chin-tucks")!;
        var phases = chinTucks.ResolvedPhases(45);
        Assert.Equal(45, phases.Sum(p => p.DurationSeconds));
        Assert.True(phases.All(p => p.DurationSeconds >= 1), "every phase must keep at least one second");
    }

    [Test]
    public static void Phase_Scaling_Keeps_Transitions_At_Least_Two_Seconds_For_Long_Breaks()
    {
        var neck = ExerciseLibrary.WithId("lateral-neck-tilt")!;
        var phases = neck.ResolvedPhases(60);
        Assert.Equal(60, phases.Sum(p => p.DurationSeconds));
        foreach (var transition in phases.Where(p => p.Side == ExerciseSide.Transition))
        {
            Assert.True(transition.DurationSeconds >= 2, "transitions should stay visible");
        }
    }

    [Test]
    public static void Exercise_Without_Phases_Gets_A_Single_Hold_Phase()
    {
        var bare = new Exercise("bare", "Bare", BodyRegion.Neck, BreakKind.MicroStretch, 20,
            "Do the thing.", "Careful.", "Source", "🙂", false);
        var phases = bare.ResolvedPhases(20);
        Assert.Equal(1, phases.Count);
        Assert.Equal(20, phases[0].DurationSeconds);
        Assert.Equal("bare-hold", phases[0].Id);
    }

    [Test]
    public static void Every_Fact_Region_Maps_To_A_Cited_Fact()
    {
        foreach (var region in Enum.GetValues<BodyRegion>())
        {
            var fact = HealthFactLibrary.For(region);
            Assert.NotNull(fact);
            Assert.True(fact.Source.Length > 3, "facts need a real citation");
        }
    }
}

public static class HistoryTests
{
    [Test]
    public static void Completed_Break_Updates_Counts_And_Recency()
    {
        var stats = new DailyErgonomicStats("2026-01-05");
        var exercise = ExerciseLibrary.WithId("chin-tucks")!;
        stats.RecordCompleted(exercise);

        Assert.Equal(1, stats.StretchesCompleted);
        Assert.Equal(1, stats.RegionCounts["neck"]);
        Assert.Equal(exercise.Id, stats.RecentExerciseIds.Last());
        Assert.Equal(BodyRegion.Neck, stats.RecentRegions.Last());
    }

    [Test]
    public static void Walking_Break_Counts_As_Stretch_And_Walk()
    {
        var stats = new DailyErgonomicStats("2026-01-05");
        stats.RecordCompleted(ExerciseLibrary.WalkingBreak);
        Assert.Equal(1, stats.WalkingBreaksCompleted);
        Assert.Equal(1, stats.StretchesCompleted);
        Assert.Equal(1, stats.TotalCompletedBreaks);
    }

    [Test]
    public static void Recency_Windows_Are_Bounded()
    {
        var stats = new DailyErgonomicStats("2026-01-05");
        for (var i = 0; i < 20; i++) stats.RecordCompleted(ExerciseLibrary.WithId("chin-tucks")!);
        Assert.Equal(12, stats.RecentExerciseIds.Count);
        Assert.Equal(8, stats.RecentRegions.Count);
    }

    [Test]
    public static void Sitting_Bouts_Are_Bucketed_And_Ignore_Short_Holds()
    {
        var stats = new DailyErgonomicStats("2026-01-05");
        stats.RecordSittingBout(4 * 60);      // too short
        stats.RecordSittingBout(10 * 60);     // under 30
        stats.RecordSittingBout(45 * 60);     // 30-60
        stats.RecordSittingBout(75 * 60);     // over 60

        Assert.Equal(1, stats.BoutCount(SittingBoutBucket.Under30m));
        Assert.Equal(1, stats.BoutCount(SittingBoutBucket.Between30And60m));
        Assert.Equal(1, stats.BoutCount(SittingBoutBucket.Over60m));
    }

    [Test]
    public static void History_Prunes_To_The_Requested_Window()
    {
        var history = new ErgonomicHistory();
        for (var day = 0; day < 40; day++)
        {
            var key = DateKey.For(new DateTime(2026, 1, 1).AddDays(day));
            history.Upsert(new DailyErgonomicStats(key));
        }
        Assert.Equal(30, history.RecordsByDateKey.Count);
        Assert.False(history.RecordsByDateKey.ContainsKey("2026-01-01"), "oldest record should be pruned");
    }

    [Test]
    public static void Recent_Records_Are_Chronological_And_Dense()
    {
        var history = new ErgonomicHistory();
        var reference = new DateTime(2026, 2, 10);
        history.Upsert(new DailyErgonomicStats(DateKey.For(reference.AddDays(-1))));
        var records = history.RecentRecords(5, reference);
        Assert.Equal(5, records.Count);
        Assert.Equal(DateKey.For(reference), records.Last().DateKey);
        Assert.Equal(DateKey.For(reference.AddDays(-4)), records.First().DateKey);
    }

    [Test]
    public static void Active_Movement_Days_Counts_Any_Break()
    {
        var history = new ErgonomicHistory();
        var reference = new DateTime(2026, 3, 15);
        var busy = new DailyErgonomicStats(DateKey.For(reference));
        busy.RecordCompleted(ExerciseLibrary.WithId("chin-tucks")!);
        history.Upsert(busy);
        Assert.Equal(1, history.ActiveMovementDays(7, reference));
    }

    [Test]
    public static void Prayer_Completion_Round_Trips_Through_History()
    {
        var history = new ErgonomicHistory();
        var key = "2026-04-01";
        var prayers = new HashSet<Sukun.Core.Prayer.PrayerName>
        {
            Sukun.Core.Prayer.PrayerName.Fajr,
            Sukun.Core.Prayer.PrayerName.Isha,
        };
        history.UpdateCompletedPrayers(prayers, key);
        var restored = history.CompletedPrayersFor(key);
        Assert.Equal(2, restored.Count);
        Assert.True(restored.Contains(Sukun.Core.Prayer.PrayerName.Fajr));
    }
}

public static class AdaptationProfileTests
{
    [Test]
    public static void Completed_Break_Raises_Hourly_Acceptance()
    {
        var profile = new AdaptationProfile();
        var before = profile.IntervalMultiplier(9);
        for (var i = 0; i < 5; i++)
        {
            profile.RecordOutcome(BreakOutcomeKind.Completed, "chin-tucks", BodyRegion.Neck, 9);
        }
        Assert.True(profile.IntervalMultiplier(9) <= before, "acceptance should not slow pacing");
        Assert.Equal(5, profile.TotalCompletions);
    }

    [Test]
    public static void Repeated_Snoozes_Stretch_The_Interval()
    {
        var profile = new AdaptationProfile();
        for (var i = 0; i < 4; i++)
        {
            profile.RecordOutcome(BreakOutcomeKind.Snoozed, null, null, 14);
        }
        Assert.True(profile.IntervalMultiplier(14) > 1.1, "friction should lengthen the interval");
    }

    [Test]
    public static void Thompson_Samples_Stay_In_Unit_Interval()
    {
        var arm = new ContextualBanditArm(2, 3);
        var random = new Random(42);
        for (var i = 0; i < 200; i++)
        {
            var sample = arm.SampleThompson(random);
            Assert.Between(0, 1, sample);
        }
    }

    [Test]
    public static void Bandit_Updates_Are_Bounded_And_Observations_Accumulate()
    {
        var arm = new ContextualBanditArm();
        arm.Update(1.0);
        arm.Update(0.0);
        Assert.Equal(2, arm.Observations);
        Assert.Between(0, 1, arm.Mean);
    }

    [Test]
    public static void Contextual_Region_Ranking_Favours_Acceptance()
    {
        var profile = new AdaptationProfile();
        for (var i = 0; i < 5; i++)
        {
            profile.RecordContextualOutcome(
                BreakOutcomeKind.Completed, "scapular-retractions", BodyRegion.Shoulders,
                10, WorkAppCategory.CodingAndWriting, EventLoad.Standard);
            profile.RecordContextualOutcome(
                BreakOutcomeKind.Skipped, "calf-raise-ankle-pump", BodyRegion.Calves,
                10, WorkAppCategory.CodingAndWriting, EventLoad.Standard);
        }

        var ranked = profile.ContextualPreferredRegions(10, WorkAppCategory.CodingAndWriting, EventLoad.Standard);
        Assert.True(ranked.Count > 0, "context has data so a ranking is expected");
        Assert.Equal(BodyRegion.Shoulders, ranked[0]);
    }

    [Test]
    public static void No_Data_Means_No_Region_Bias()
    {
        var profile = new AdaptationProfile();
        Assert.Empty(profile.ContextualPreferredRegions(9, WorkAppCategory.Other, EventLoad.Standard));
    }

    [Test]
    public static void Avoided_Exercise_Ids_Track_Negative_Affinity()
    {
        var profile = new AdaptationProfile();
        for (var i = 0; i < 2; i++)
        {
            profile.RecordOutcome(BreakOutcomeKind.Skipped, "seated-figure-four", BodyRegion.Hips, 11);
        }
        Assert.True(profile.AvoidedExerciseIds().Contains("seated-figure-four"));
    }

    [Test]
    public static void Context_Key_Round_Trips_Through_Raw_Key()
    {
        var key = new BanditContextKey(TimeOfDayBucket.Afternoon, WorkAppCategory.DesignOrCreative, EventLoad.HighFocus);
        var parsed = BanditContextKey.FromRawKey(key.RawKey);
        Assert.NotNull(parsed);
        Assert.Equal(key, parsed);
    }

    [Test]
    public static void Dominant_Work_Category_Needs_Two_Minutes()
    {
        var profile = new AdaptationProfile();
        profile.RecordActiveWork(WorkAppCategory.VideoOrComms, 60, "2026-05-01");
        Assert.True(profile.DominantWorkCategoryToday() is null, "one minute is not enough signal");
        profile.RecordActiveWork(WorkAppCategory.VideoOrComms, 90, "2026-05-01");
        Assert.Equal(WorkAppCategory.VideoOrComms, profile.DominantWorkCategoryToday());
    }
}

public static class PreferencesTests
{
    [Test]
    public static void Partial_Json_Keeps_Defaults()
    {
        var json = """{"microBreakIntervalMinutes": 45}""";
        var preferences = System.Text.Json.JsonSerializer.Deserialize<ErgonomicPreferences>(
            json, SukunJson.Options)!;
        Assert.Equal(45, preferences.MicroBreakIntervalMinutes);
        Assert.True(preferences.IsEnabled, "missing booleans must keep their default");
        Assert.True(preferences.WeekdaysOnly);
        Assert.Equal(120, preferences.MaxContinuousSittingMinutes);
    }

    [Test]
    public static void Normalize_Clamps_Out_Of_Range_Values()
    {
        var preferences = new ErgonomicPreferences
        {
            MicroBreakIntervalMinutes = 500,
            SoundVolume = 3,
            StartHour = 22,
            EndHour = 3,
        };
        preferences.Normalize();
        Assert.Between(5, 180, preferences.MicroBreakIntervalMinutes);
        Assert.Equal(1.0, preferences.SoundVolume);
        Assert.True(preferences.EndHour > preferences.StartHour, "end must be after start");
    }

    [Test]
    public static void Clone_Is_Deep_For_Prayer_Rules()
    {
        var preferences = new ErgonomicPreferences();
        preferences.Prayer.SetCustomRule(Sukun.Core.Prayer.PrayerName.Dhuhr,
            Sukun.Core.Prayer.PrayerCustomRule.BosnianDhuhrDefault());
        var clone = preferences.Clone();
        clone.Prayer.CustomRulesByRawKey["dhuhr"].SummerMinute = 5;
        Assert.Equal(30, preferences.Prayer.CustomRulesByRawKey["dhuhr"].SummerMinute);
    }

    [Test]
    public static void Raw_Enum_Names_Are_Stable_For_Storage()
    {
        Assert.Equal("eyeReset2020", BreakKind.EyeReset2020.ToRaw());
        Assert.Equal("vaktijaEU", Sukun.Core.Prayer.PrayerScheduleSource.VaktijaEu.ToRaw());
        Assert.Equal("between30And60m", SittingBoutBucket.Between30And60m.ToRaw());
        Assert.Equal(BreakKind.WalkingBreak, RawEnum.ParseRaw<BreakKind>("walkingBreak"));
    }
}
