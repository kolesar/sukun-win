using Sukun.Core;
using Sukun.Core.Prayer;

namespace Sukun.Tests;

public static class PrayerEngineTests
{
    private static readonly DateTime Date = new(2026, 3, 10, 0, 0, 0, DateTimeKind.Utc);

    private static PrayerPreferences Preferences(Action<PrayerPreferences>? configure = null)
    {
        var preferences = new PrayerPreferences
        {
            IsEnabled = true,
            Source = PrayerScheduleSource.OfflineAstronomical,
            TimeZoneIdentifier = "UTC",
            Latitude = 43.8563,
            Longitude = 18.4131,
            CityName = "Sarajevo",
            CalculationMethod = PrayerCalculationMethod.TurkeyDiyanet,
            AsrSchool = AsrJuristicSchool.Standard,
            HighLatitudeRule = HighLatitudeRule.TwilightAngle,
            PrePrayerReminderMinutes = 10,
            SmartAdaptiveNotifications = true,
            QuietDuringMeetingsUntilUrgent = true,
            UrgentWindowEndingMinutes = 15,
            PlayPrayerChime = true,
            DeferStretchMinutesBeforePrayer = 5,
        };
        configure?.Invoke(preferences);
        return preferences;
    }

    private static RawDailyPrayerTimes Raw(
        int dayOffset = 0,
        int fajrHour = 5,
        int sunriseHour = 6,
        int sunriseMinute = 30,
        int dhuhrHour = 12,
        int dhuhrMinute = 30,
        int asrHour = 15,
        int asrMinute = 30,
        int maghribHour = 18,
        int ishaHour = 19,
        int ishaMinute = 30)
    {
        var day = Date.AddDays(dayOffset);
        return new RawDailyPrayerTimes(
            DateKey.For(day),
            "Sarajevo",
            PrayerScheduleSource.OfflineAstronomical,
            day.AddHours(fajrHour),
            day.AddHours(sunriseHour).AddMinutes(sunriseMinute),
            day.AddHours(dhuhrHour).AddMinutes(dhuhrMinute),
            day.AddHours(asrHour).AddMinutes(asrMinute),
            day.AddHours(maghribHour),
            day.AddHours(ishaHour).AddMinutes(ishaMinute));
    }

    private static SignalSnapshot Snapshot(DateTime now, double idle = 30, bool mic = false) => new()
    {
        Now = now,
        HidIdleSeconds = idle,
        IsMicrophoneActive = mic,
    };

    [Test]
    public static void Windows_Are_Anchored_To_The_Next_Prayer()
    {
        var engine = new PrayerScheduleEngine();
        var schedule = engine.ResolveDailySchedule(Raw(), Preferences());
        Assert.Equal(schedule.Entry(PrayerName.Fajr)!.WindowEnd, schedule.Entry(PrayerName.Sunrise)!.OfficialStart);
        Assert.Equal(schedule.Entry(PrayerName.Dhuhr)!.WindowEnd, schedule.Entry(PrayerName.Asr)!.OfficialStart);
        Assert.Equal(schedule.Entry(PrayerName.Maghrib)!.WindowEnd, schedule.Entry(PrayerName.Isha)!.OfficialStart);
        Assert.Equal(5, schedule.ObligatoryEntries.Count);
    }

    [Test]
    public static void Seasonal_Fixed_Rule_Uses_Winter_Time_Outside_Dst()
    {
        var engine = new PrayerScheduleEngine();
        var preferences = Preferences(p => p.SetCustomRule(
            PrayerName.Dhuhr, new PrayerCustomRule
            {
                Mode = PrayerRuleMode.SeasonalFixed,
                SummerHour = 13,
                SummerMinute = 30,
                WinterHour = 12,
                WinterMinute = 35,
            }));
        var schedule = engine.ResolveDailySchedule(Raw(), preferences);
        var dhuhr = schedule.Entry(PrayerName.Dhuhr)!;
        Assert.Equal(35, dhuhr.EffectiveTime.Minute);
        Assert.True(dhuhr.IsCustomized);
        Assert.False(dhuhr.WasClampedToValidWindow);
    }

    [Test]
    public static void Seasonal_Rule_Never_Fires_Before_The_Official_Start()
    {
        var engine = new PrayerScheduleEngine();
        var preferences = Preferences(p => p.SetCustomRule(
            PrayerName.Dhuhr, new PrayerCustomRule
            {
                Mode = PrayerRuleMode.SeasonalFixed,
                WinterHour = 11,
                WinterMinute = 0,
                ClampToEarliestValid = true,
            }));
        var schedule = engine.ResolveDailySchedule(Raw(), preferences);
        var dhuhr = schedule.Entry(PrayerName.Dhuhr)!;
        Assert.Equal(dhuhr.OfficialStart, dhuhr.EffectiveTime);
        Assert.True(dhuhr.WasClampedToValidWindow);
    }

    [Test]
    public static void Seasonal_Rule_Clamps_To_One_Minute_Before_Window_End()
    {
        var engine = new PrayerScheduleEngine();
        var preferences = Preferences(p => p.SetCustomRule(
            PrayerName.Dhuhr, new PrayerCustomRule
            {
                Mode = PrayerRuleMode.SeasonalFixed,
                WinterHour = 23,
                WinterMinute = 0,
            }));
        var schedule = engine.ResolveDailySchedule(Raw(), preferences);
        var dhuhr = schedule.Entry(PrayerName.Dhuhr)!;
        Assert.Equal(dhuhr.WindowEnd.AddMinutes(-1), dhuhr.EffectiveTime);
        Assert.True(dhuhr.WasClampedToValidWindow);
    }

    [Test]
    public static void Sunrise_Relative_Fajr_Rule_Offsets_Correctly()
    {
        var engine = new PrayerScheduleEngine();
        var preferences = Preferences(p => p.SetCustomRule(
            PrayerName.Fajr, PrayerCustomRule.FajrBeforeSunriseDefault(30)));
        var schedule = engine.ResolveDailySchedule(Raw(), preferences);
        var fajr = schedule.Entry(PrayerName.Fajr)!;
        Assert.Equal(6, fajr.EffectiveTime.Hour);
        Assert.Equal(0, fajr.EffectiveTime.Minute);
        Assert.False(fajr.WasClampedToValidWindow);
    }

    [Test]
    public static void Offset_Rules_Move_Forward_And_Back()
    {
        var engine = new PrayerScheduleEngine();
        var forward = Preferences(p => p.SetCustomRule(
            PrayerName.Asr, new PrayerCustomRule { Mode = PrayerRuleMode.OffsetMinutes, OffsetMinutes = 10 }));
        var asr = engine.ResolveDailySchedule(Raw(), forward).Entry(PrayerName.Asr)!;
        Assert.Equal(40, asr.EffectiveTime.Minute);

        var back = Preferences(p => p.SetCustomRule(
            PrayerName.Asr, new PrayerCustomRule { Mode = PrayerRuleMode.OffsetMinutes, OffsetMinutes = -30 }));
        var earlier = engine.ResolveDailySchedule(Raw(), back).Entry(PrayerName.Asr)!;
        Assert.Equal(0, earlier.EffectiveTime.Minute);
        Assert.Equal(15, earlier.EffectiveTime.Hour);
    }

    [Test]
    public static void Status_Snapshot_Reports_Current_Window_And_Next_Prayer()
    {
        var engine = new PrayerScheduleEngine();
        var preferences = Preferences();
        var today = engine.ResolveDailySchedule(Raw(), preferences);
        var status = engine.StatusSnapshot(Date.AddHours(13), today, null, null, preferences);

        Assert.Equal(PrayerName.Dhuhr, status.CurrentWindow!.Prayer);
        Assert.Equal(PrayerName.Asr, status.NextPrayer!.Prayer);
        Assert.True(status.CurrentWindowProgress is > 0 and < 1);
        Assert.NotNull(status.TimeUntilNextPrayer);
    }

    [Test]
    public static void Overnight_Isha_Window_Carries_Into_The_Next_Morning()
    {
        var engine = new PrayerScheduleEngine();
        var preferences = Preferences();
        var yesterday = engine.ResolveDailySchedule(Raw(-1), preferences);
        var today = engine.ResolveDailySchedule(Raw(), preferences, Raw(1));
        var status = engine.StatusSnapshot(Date.AddHours(2), today, null, yesterday, preferences);

        Assert.Equal(PrayerName.Isha, status.CurrentWindow!.Prayer);
        Assert.Equal(today.Entry(PrayerName.Fajr)!.OfficialStart, status.CurrentWindow.WindowEnd);
    }

    [Test]
    public static void Prayer_Entered_Alert_Fires_Once()
    {
        var engine = new PrayerScheduleEngine();
        var preferences = Preferences();
        var today = engine.ResolveDailySchedule(Raw(), preferences);
        var now = today.Entry(PrayerName.Dhuhr)!.EffectiveTime.AddSeconds(30);

        var alert = engine.EvaluateAlert(now, Snapshot(now), today, null, preferences);
        Assert.NotNull(alert);
        Assert.Equal(PrayerAlertKind.PrayerEntered, alert!.AlertKind);
        Assert.Contains(alert.Headline, "Dhuhr");

        var second = engine.EvaluateAlert(now.AddSeconds(20), Snapshot(now.AddSeconds(20)), today, null, preferences);
        Assert.True(second is null, "the same prayer must not alert twice");
    }

    [Test]
    public static void Completed_Prayer_Suppresses_Its_Alert()
    {
        var engine = new PrayerScheduleEngine();
        var preferences = Preferences();
        var today = engine.ResolveDailySchedule(Raw(), preferences);
        var entry = today.Entry(PrayerName.Dhuhr)!;
        engine.MarkPrayerCompleted(PrayerName.Dhuhr, entry.EffectiveTime.AddMinutes(1), today.DateKey);

        var alert = engine.EvaluateAlert(
            entry.EffectiveTime.AddMinutes(2), Snapshot(entry.EffectiveTime.AddMinutes(2)), today, null, preferences);
        Assert.True(alert is null || alert.Prayer != PrayerName.Dhuhr);
    }

    [Test]
    public static void Pre_Prayer_Reminder_Fires_Inside_The_Lead_Window()
    {
        var engine = new PrayerScheduleEngine();
        var preferences = Preferences();
        var today = engine.ResolveDailySchedule(Raw(), preferences);
        var entry = today.Entry(PrayerName.Asr)!;
        // Finish the previous prayer so its window-closing alert cannot pre-empt the reminder.
        engine.MarkPrayerCompleted(PrayerName.Dhuhr, now0(), today.DateKey);
        var now = entry.EffectiveTime.AddMinutes(-5);

        var alert = engine.EvaluateAlert(now, Snapshot(now), today, null, preferences);
        Assert.NotNull(alert);
        Assert.Equal(PrayerAlertKind.PrePrayer, alert!.AlertKind);
        Assert.Equal(PrayerName.Asr, alert.Prayer);

        static DateTime now0() => Date.AddHours(12);
    }

    [Test]
    public static void Urgent_Window_Closing_Alert_Precedes_The_Entered_Alert()
    {
        var engine = new PrayerScheduleEngine();
        var preferences = Preferences();
        var today = engine.ResolveDailySchedule(Raw(), preferences);
        var entry = today.Entry(PrayerName.Dhuhr)!;
        var now = entry.WindowEnd.AddMinutes(-10);

        var alert = engine.EvaluateAlert(now, Snapshot(now), today, null, preferences);
        Assert.NotNull(alert);
        Assert.Equal(PrayerAlertKind.WindowClosingUrgent, alert!.AlertKind);
    }

    [Test]
    public static void Busy_Context_Delivers_You_Silently_But_Still_Delivers()
    {
        var engine = new PrayerScheduleEngine();
        var preferences = Preferences();
        var today = engine.ResolveDailySchedule(Raw(), preferences);
        var now = today.Entry(PrayerName.Maghrib)!.EffectiveTime.AddSeconds(15);

        var alert = engine.EvaluateAlert(now, Snapshot(now, mic: true), today, null, preferences);
        Assert.NotNull(alert);
        Assert.True(alert!.IsQuietMeetingDelivery);
        Assert.False(alert.ShouldPlaySound);
    }

    [Test]
    public static void Snoozed_Prayer_Repeats_After_The_Snooze()
    {
        var engine = new PrayerScheduleEngine();
        var preferences = Preferences();
        var today = engine.ResolveDailySchedule(Raw(), preferences);
        var entry = today.Entry(PrayerName.Isha)!;
        var now = entry.EffectiveTime.AddSeconds(10);

        var first = engine.EvaluateAlert(now, Snapshot(now), today, null, preferences);
        Assert.NotNull(first);
        engine.SnoozePrayer(PrayerName.Isha, 10, now);
        var suppressed = engine.EvaluateAlert(now.AddMinutes(2), Snapshot(now.AddMinutes(2)), today, null, preferences);
        Assert.True(suppressed is null, "snooze must silence the alert");

        var repeated = engine.EvaluateAlert(now.AddMinutes(11), Snapshot(now.AddMinutes(11)), today, null, preferences);
        Assert.NotNull(repeated);
        Assert.Equal(PrayerName.Isha, repeated!.Prayer);
    }

    [Test]
    public static void Stretch_Nudges_Yield_Near_Prayer_Time()
    {
        var engine = new PrayerScheduleEngine();
        var preferences = Preferences();
        var today = engine.ResolveDailySchedule(Raw(), preferences);
        var entry = today.Entry(PrayerName.Dhuhr)!;

        Assert.True(engine.ShouldDeferStretchForImminentPrayer(
            entry.EffectiveTime.AddMinutes(-3), today, null, preferences));
        Assert.False(engine.ShouldDeferStretchForImminentPrayer(
            entry.EffectiveTime.AddMinutes(-30), today, null, preferences));
    }

    [Test]
    public static void Completed_Prayers_Restore_For_A_Date()
    {
        var engine = new PrayerScheduleEngine();
        engine.RestoreCompletedPrayers(new[] { PrayerName.Fajr, PrayerName.Dhuhr }, "2026-03-10");
        Assert.Equal(2, engine.CompletedPrayersToday.Count);
        Assert.Equal("2026-03-10", engine.CompletedDateKey);

        engine.TogglePrayerCompleted(PrayerName.Dhuhr, Date, "2026-03-10");
        Assert.False(engine.CompletedPrayersToday.Contains(PrayerName.Dhuhr));
    }

    [Test]
    public static void Preferences_Expose_One_Location_And_TimeZone_Truth()
    {
        var preferences = Preferences();
        Assert.Equal("Sarajevo", preferences.ActiveLocationLabel);
        Assert.Equal(TimeSpan.Zero, preferences.EffectiveTimeZone.GetUtcOffset(Date));

        preferences.Source = PrayerScheduleSource.VaktijaEu;
        preferences.VaktijaEuCountryCode = "AT";
        preferences.VaktijaEuLocationName = "Wien";
        preferences.TimeZoneIdentifier = "Europe/Sarajevo";
        Assert.Equal("Wien", preferences.ActiveLocationLabel);
        Assert.Equal("Europe/Vienna", preferences.EffectiveTimeZone.Id);
    }
}

public static class AstronomicalCalculatorTests
{
    private static readonly DateTime Date = new(2026, 6, 21, 12, 0, 0, DateTimeKind.Utc);

    private static RawDailyPrayerTimes Calculate(
        DateTime date, double lat, double lon, PrayerCalculationMethod method,
        AsrJuristicSchool school = AsrJuristicSchool.Standard, string tz = "Europe/Sarajevo")
    {
        return AstronomicalPrayerCalculator.Calculate(
            date, lat, lon, "Test", method, school, HighLatitudeRule.TwilightAngle,
            TimeZoneInfo.FindSystemTimeZoneById(tz));
    }

    [Test]
    public static void Julian_Day_Matches_The_J2000_Epoch()
    {
        Assert.Near(2451544.5, AstronomicalPrayerCalculator.JulianDay(2000, 1, 1), 1e-6);
    }

    [Test]
    public static void Summer_Day_Produces_Ordered_Prayer_Times()
    {
        var times = Calculate(Date, 43.8563, 18.4131, PrayerCalculationMethod.TurkeyDiyanet);
        Assert.True(times.Fajr < times.Sunrise, "fajr precedes sunrise");
        Assert.True(times.Sunrise < times.Dhuhr, "sunrise precedes dhuhr");
        Assert.True(times.Dhuhr < times.Asr, "dhuhr precedes asr");
        Assert.True(times.Asr < times.Maghrib, "asr precedes maghrib");
        Assert.True(times.Maghrib < times.Isha, "maghrib precedes isha");
        Assert.Equal(DateTimeKind.Utc, times.Dhuhr.Kind);
    }

    [Test]
    public static void Hanafi_Asr_Is_Later_Than_Standard_Asr()
    {
        var standard = Calculate(Date, 43.8563, 18.4131, PrayerCalculationMethod.MuslimWorldLeague);
        var hanafi = Calculate(Date, 43.8563, 18.4131, PrayerCalculationMethod.MuslimWorldLeague,
            AsrJuristicSchool.Hanafi);
        Assert.True(hanafi.Asr > standard.Asr, "Hanafi shadow factor pushes Asr later");
    }

    [Test]
    public static void Fixed_Isha_Convention_Uses_Ninety_Minutes_After_Maghrib()
    {
        var times = Calculate(Date, 21.4225, 39.8262, PrayerCalculationMethod.UmmAlQura, tz: "Asia/Riyadh");
        Assert.Near(90, (times.Isha - times.Maghrib).TotalMinutes, 1.5);
    }

    [Test]
    public static void Winter_Day_Still_Produces_A_Valid_Schedule()
    {
        var winter = new DateTime(2026, 12, 21, 12, 0, 0, DateTimeKind.Utc);
        var times = Calculate(winter, 43.8563, 18.4131, PrayerCalculationMethod.TurkeyDiyanet);
        Assert.True(times.Fajr < times.Sunrise);
        Assert.True(times.Maghrib < times.Isha);
        Assert.True((times.Dhuhr - times.Sunrise).TotalHours is > 3 and < 8, "short winter day");
    }

    [Test]
    public static void High_Latitude_Summer_Keeps_Twilight_Times_Usable()
    {
        var tromso = Calculate(Date, 69.6492, 18.9553, PrayerCalculationMethod.MuslimWorldLeague,
            tz: "Europe/Oslo");
        Assert.True(tromso.Isha > tromso.Maghrib, "isha must follow maghrib even with no true night");
        Assert.True(tromso.Fajr < tromso.Sunrise);
    }
}

public static class PrayerCacheIdentityTests
{
    [Test]
    public static void Eu_Cache_Key_Includes_The_City_And_Cannot_Collide_With_Ba()
    {
        var eu = new PrayerPreferences
        {
            Source = PrayerScheduleSource.VaktijaEu,
            VaktijaEuLocationId = 5,
            VaktijaEuLocationSlug = "muenchen",
            VaktijaEuLocationName = "M\u00FCnchen",
        };
        var ba = new PrayerPreferences
        {
            Source = PrayerScheduleSource.VaktijaBa,
            VaktijaLocationId = 5,
            VaktijaLocationName = "Bosanski Brod",
        };
        Assert.Contains(eu.CacheKey("2026-11-29"), "muenchen");
        Assert.NotEqual(eu.CacheKey("2026-11-29"), ba.CacheKey("2026-11-29"));
    }

    [Test]
    public static void Cached_Ba_Entry_Is_Rejected_For_The_Eu_City()
    {
        var eu = new PrayerPreferences
        {
            Source = PrayerScheduleSource.VaktijaEu,
            VaktijaEuLocationId = 5,
            VaktijaEuLocationSlug = "muenchen",
            VaktijaEuLocationName = "M\u00FCnchen",
        };
        var day = new DateTime(2026, 11, 29, 0, 0, 0, DateTimeKind.Utc);
        var wrong = new RawDailyPrayerTimes("2026-11-29", "Bosanski Brod", PrayerScheduleSource.VaktijaBa,
            day.AddHours(4), day.AddHours(6), day.AddHours(11), day.AddHours(13), day.AddHours(16), day.AddHours(17));
        Assert.False(eu.AcceptsCached(wrong, "2026-11-29"));

        var right = wrong with { LocationLabel = "M\u00FCnchen", Source = PrayerScheduleSource.VaktijaEu };
        Assert.True(eu.AcceptsCached(right, "2026-11-29"));
        Assert.False(eu.AcceptsCached(right, "2026-11-28"));
    }
}
public static class DhikrLibraryTests
{
    [Test]
    public static void Library_Has_Authentic_Entries_With_Arabic_And_Translations()
    {
        Assert.True(DhikrLibrary.Items.Count >= 10, "expected a meaningful rotation library");
        foreach (var item in DhikrLibrary.Items)
        {
            Assert.True(item.Arabic.Length > 2, $"{item.Id} needs Arabic script");
            Assert.True(item.Transliteration.Length > 1, $"{item.Id} needs transliteration");
            Assert.True(item.Source.Length > 2, $"{item.Id} needs a source");
            foreach (var language in Sukun.Core.Localization.AppLanguages.All)
            {
                if (language.Code == "ar") continue;
                Assert.NotNull(item.Translation(language.Code));
            }
        }
    }

    [Test]
    public static void Arabic_Ui_Uses_Arabic_Only()
    {
        var item = DhikrLibrary.Items[0];
        Assert.True(item.Translation("ar") is null, "Arabic UI must not show a translation");
        Assert.False(DhikrPresentation.ShowTransliteration("ar"));
        Assert.False(DhikrPresentation.ShowMeaning("ar"));
        Assert.False(DhikrPresentation.ShowGuidance("ar"));
        Assert.True(DhikrPresentation.ShowTransliteration("bs"));
        Assert.True(DhikrPresentation.ShowMeaning("ur"));
        Assert.True(item.Arabic.Length > 2);
        Assert.True(item.Transliteration.Length > 1, "the data still keeps transliteration for non-Arabic UI");
    }

    [Test]
    public static void Rotation_Avoids_The_Most_Recent_Item()
    {
        var first = DhikrLibrary.SelectDhikr(DhikrRotationMode.RotatePerBreak);
        var second = DhikrLibrary.SelectDhikr(DhikrRotationMode.RotatePerBreak, new[] { first.Id });
        Assert.NotEqual(first.Id, second.Id);
    }

    [Test]
    public static void Breath_Mode_Prefers_Breath_Friendly_Categories()
    {
        var item = DhikrLibrary.SelectDhikr(DhikrRotationMode.MatchBreathing);
        Assert.True(item.Category is DhikrCategory.BreathAnchor or DhikrCategory.Tasbih or DhikrCategory.Istighfar,
            $"unexpected category {item.Category}");
    }

    [Test]
    public static void Next_Dhikr_Wraps_Around()
    {
        var last = DhikrLibrary.Items[^1];
        var next = DhikrLibrary.NextDhikr(last.Id);
        Assert.Equal(DhikrLibrary.Items[0].Id, next.Id);
    }
}

public static class SoundSynthesisTests
{
    [Test]
    public static void Every_Theme_Produces_Valid_Pcm_Wav()
    {
        foreach (var theme in Enum.GetValues<SoundTheme>())
        {
            var wav = Sukun.Core.Audio.SoundCueSynth.Synthesize(
                Sukun.Core.Audio.SoundCueKind.Nudge, theme, 0.6);
            Assert.NotNull(wav);
            Assert.True(wav!.Length > 44, "WAV needs a data chunk");
            Assert.Equal((byte)'R', wav[0]);
            Assert.Equal((byte)'I', wav[1]);
            Assert.Equal((byte)'F', wav[2]);
            Assert.Equal((byte)'F', wav[3]);
            Assert.Equal((byte)'W', wav[8]);
        }
    }

    [Test]
    public static void Chime_Is_Not_Silent()
    {
        var wav = Sukun.Core.Audio.SoundCueSynth.Synthesize(
            Sukun.Core.Audio.SoundCueKind.StretchComplete, SoundTheme.GentleChime, 0.7)!;
        var peak = 0;
        for (var i = 44; i + 1 < wav.Length; i += 2)
        {
            var sample = BitConverter.ToInt16(wav, i);
            peak = Math.Max(peak, Math.Abs(sample));
        }
        Assert.True(peak > 500, $"expected audible samples, peak was {peak}");
    }

    [Test]
    public static void Higher_Gain_Produces_A_Louder_Peak()
    {
        static int Peak(byte[] wav)
        {
            var peak = 0;
            for (var i = 44; i + 1 < wav.Length; i += 2)
            {
                peak = Math.Max(peak, Math.Abs(BitConverter.ToInt16(wav, i)));
            }
            return peak;
        }

        var quiet = Peak(Sukun.Core.Audio.SoundCueSynth.Synthesize(
            Sukun.Core.Audio.SoundCueKind.Nudge, SoundTheme.GentleChime, 0.2)!);
        var loud = Peak(Sukun.Core.Audio.SoundCueSynth.Synthesize(
            Sukun.Core.Audio.SoundCueKind.Nudge, SoundTheme.GentleChime, 0.9)!);
        Assert.True(loud > quiet, "volume must scale the PCM peak");
    }
}

public static class BreathPacingTests
{
    [Test]
    public static void Resonance_Cadence_Spans_Four_Four_Six()
    {
        var cadence = BreathCadence.Resonance446;
        Assert.Equal(TimeSpan.FromSeconds(14), cadence.CycleDuration());
        Assert.Equal(BreathStage.Inhale, cadence.Sample(TimeSpan.FromSeconds(1)).Stage);
        Assert.Equal(BreathStage.Hold, cadence.Sample(TimeSpan.FromSeconds(5)).Stage);
        Assert.Equal(BreathStage.Exhale, cadence.Sample(TimeSpan.FromSeconds(10)).Stage);
    }

    [Test]
    public static void Openness_Stays_In_Unit_Interval_Across_Cycles()
    {
        var cadence = BreathCadence.PhysiologicalSigh;
        for (var t = 0.0; t < 40; t += 0.05)
        {
            var sample = cadence.Sample(TimeSpan.FromSeconds(t));
            Assert.Between(0, 1, sample.Openness);
            Assert.Between(0, 1, sample.StageProgress);
        }
    }
}
