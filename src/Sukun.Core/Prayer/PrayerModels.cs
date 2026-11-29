using System.Globalization;

namespace Sukun.Core.Prayer;

/// <summary>The five obligatory daily prayers plus sunrise (end of Fajr, anchor for custom rules).</summary>
public enum PrayerName
{
    [RawValue("fajr")] Fajr,
    [RawValue("sunrise")] Sunrise,
    [RawValue("dhuhr")] Dhuhr,
    [RawValue("asr")] Asr,
    [RawValue("maghrib")] Maghrib,
    [RawValue("isha")] Isha,
}

public static class PrayerNameInfo
{
    public static readonly IReadOnlyList<PrayerName> Obligatory = new[]
    {
        PrayerName.Fajr, PrayerName.Dhuhr, PrayerName.Asr, PrayerName.Maghrib, PrayerName.Isha,
    };

    public static readonly IReadOnlyList<PrayerName> All = new[]
    {
        PrayerName.Fajr, PrayerName.Sunrise, PrayerName.Dhuhr, PrayerName.Asr, PrayerName.Maghrib, PrayerName.Isha,
    };

    public static bool IsObligatory(PrayerName prayer) => prayer != PrayerName.Sunrise;

    public static string DisplayName(this PrayerName prayer) =>
        Localization.Loc.T($"prayer.{prayer.ToRaw()}");

    public static string Glyph(this PrayerName prayer) => prayer switch
    {
        PrayerName.Fajr => "\uE706",      // Sun / horizon-ish
        PrayerName.Sunrise => "\uE706",
        PrayerName.Dhuhr => "\uE708",     // Sunny
        PrayerName.Asr => "\uE7C4",       // Sun low
        PrayerName.Maghrib => "\uE70F",   // Sunset
        PrayerName.Isha => "\uE708",      // Moon-ish fallback
        _ => "\uE946",
    };
}

/// <summary>Source used to obtain daily astronomical or official prayer timings.</summary>
public enum PrayerScheduleSource
{
    [RawValue("vaktijaBA")] VaktijaBa,
    [RawValue("vaktijaEU")] VaktijaEu,
    [RawValue("alAdhan")] AlAdhan,
    [RawValue("offlineAstronomical")] OfflineAstronomical,
}

public static class PrayerScheduleSourceInfo
{
    public static string DisplayName(this PrayerScheduleSource source) =>
        Localization.Loc.T($"prayerSource.{source.ToRaw()}");

    public static string ShortLabel(this PrayerScheduleSource source) =>
        Localization.Loc.T(source == PrayerScheduleSource.OfflineAstronomical
            ? "prayerSource.offlineShort"
            : $"prayerSource.{source.ToRaw()}Short");
}

/// <summary>Standard prayer calculation conventions for AlAdhan and offline astronomy.</summary>
public enum PrayerCalculationMethod
{
    [RawValue("turkeyDiyanet")] TurkeyDiyanet,
    [RawValue("muslimWorldLeague")] MuslimWorldLeague,
    [RawValue("isna")] Isna,
    [RawValue("egyptian")] Egyptian,
    [RawValue("ummAlQura")] UmmAlQura,
    [RawValue("karachi")] Karachi,
    [RawValue("singapore")] Singapore,
    [RawValue("kuwait")] Kuwait,
    [RawValue("qatar")] Qatar,
    [RawValue("tehran")] Tehran,
    [RawValue("moonsightingCommittee")] MoonsightingCommittee,
}

public static class PrayerCalculationMethodInfo
{
    public static string DisplayName(this PrayerCalculationMethod method) =>
        Localization.Loc.T($"prayerMethod.{method.ToRaw()}");

    public static int AlAdhanMethodId(this PrayerCalculationMethod method) => method switch
    {
        PrayerCalculationMethod.TurkeyDiyanet => 13,
        PrayerCalculationMethod.MuslimWorldLeague => 3,
        PrayerCalculationMethod.Isna => 2,
        PrayerCalculationMethod.Egyptian => 5,
        PrayerCalculationMethod.UmmAlQura => 4,
        PrayerCalculationMethod.Karachi => 1,
        PrayerCalculationMethod.Singapore => 11,
        PrayerCalculationMethod.Kuwait => 9,
        PrayerCalculationMethod.Qatar => 10,
        PrayerCalculationMethod.Tehran => 7,
        PrayerCalculationMethod.MoonsightingCommittee => 15,
        _ => 3,
    };

    public static double FajrAngle(this PrayerCalculationMethod method) => method switch
    {
        PrayerCalculationMethod.TurkeyDiyanet => 18.0,
        PrayerCalculationMethod.MuslimWorldLeague => 18.0,
        PrayerCalculationMethod.Isna => 15.0,
        PrayerCalculationMethod.Egyptian => 19.5,
        PrayerCalculationMethod.UmmAlQura => 18.5,
        PrayerCalculationMethod.Karachi => 18.0,
        PrayerCalculationMethod.Singapore => 20.0,
        PrayerCalculationMethod.Kuwait => 18.0,
        PrayerCalculationMethod.Qatar => 18.0,
        PrayerCalculationMethod.Tehran => 17.7,
        PrayerCalculationMethod.MoonsightingCommittee => 18.0,
        _ => 18.0,
    };

    public static double? IshaAngle(this PrayerCalculationMethod method) => method switch
    {
        PrayerCalculationMethod.TurkeyDiyanet => 17.0,
        PrayerCalculationMethod.MuslimWorldLeague => 17.0,
        PrayerCalculationMethod.Isna => 15.0,
        PrayerCalculationMethod.Egyptian => 17.5,
        PrayerCalculationMethod.Karachi => 18.0,
        PrayerCalculationMethod.Singapore => 18.0,
        PrayerCalculationMethod.Kuwait => 17.5,
        PrayerCalculationMethod.Tehran => 14.0,
        PrayerCalculationMethod.MoonsightingCommittee => 18.0,
        _ => null,
    };

    public static int? IshaFixedMinutesAfterMaghrib(this PrayerCalculationMethod method) => method switch
    {
        PrayerCalculationMethod.UmmAlQura => 90,
        PrayerCalculationMethod.Qatar => 90,
        _ => null,
    };
}

/// <summary>Juristic school for Asr shadow length calculation.</summary>
public enum AsrJuristicSchool
{
    [RawValue("standard")] Standard,
    [RawValue("hanafi")] Hanafi,
}

public static class AsrJuristicSchoolInfo
{
    public static string DisplayName(this AsrJuristicSchool school) =>
        Localization.Loc.T($"asrSchool.{school.ToRaw()}");

    public static int AlAdhanSchoolId(this AsrJuristicSchool school) => school == AsrJuristicSchool.Hanafi ? 1 : 0;

    public static double ShadowFactor(this AsrJuristicSchool school) => school == AsrJuristicSchool.Hanafi ? 2.0 : 1.0;
}

/// <summary>Fallback adjustment for high-latitude summer twilight anomalies.</summary>
public enum HighLatitudeRule
{
    [RawValue("twilightAngle")] TwilightAngle,
    [RawValue("middleOfTheNight")] MiddleOfTheNight,
    [RawValue("seventhOfTheNight")] SeventhOfTheNight,
}

public static class HighLatitudeRuleInfo
{
    public static string DisplayName(this HighLatitudeRule rule) =>
        Localization.Loc.T($"highLatitude.{rule.ToRaw()}");

    public static int AlAdhanLatitudeAdjustmentId(this HighLatitudeRule rule) => rule switch
    {
        HighLatitudeRule.MiddleOfTheNight => 1,
        HighLatitudeRule.SeventhOfTheNight => 2,
        HighLatitudeRule.TwilightAngle => 3,
        _ => 3,
    };
}

// MARK: - Custom per-prayer scheduling rules

public enum PrayerRuleMode
{
    [RawValue("standard")] Standard,
    [RawValue("seasonalFixed")] SeasonalFixed,
    [RawValue("beforeSunrise")] BeforeSunrise,
    [RawValue("offsetMinutes")] OffsetMinutes,
}

public static class PrayerRuleModeInfo
{
    public static string DisplayName(this PrayerRuleMode mode) =>
        Localization.Loc.T($"prayerRule.{mode.ToRaw()}");
}

/// <summary>
/// Per-prayer customization supporting fixed summer/winter times (for example Bosnian jamaat
/// Dhuhr 13:30 / 12:30) and sunrise-anchored scheduling (Fajr 30 minutes before sunrise).
/// </summary>
public sealed class PrayerCustomRule
{
    public PrayerRuleMode Mode { get; set; } = PrayerRuleMode.Standard;
    public int SummerHour { get; set; } = 13;
    public int SummerMinute { get; set; } = 30;
    public int WinterHour { get; set; } = 12;
    public int WinterMinute { get; set; } = 30;
    public int MinutesBeforeSunrise { get; set; } = 30;
    public int OffsetMinutes { get; set; }
    /// <summary>Prevents a fixed custom time firing before the valid astronomical start.</summary>
    public bool ClampToEarliestValid { get; set; } = true;

    public static PrayerCustomRule Standard() => new();

    public static PrayerCustomRule BosnianDhuhrDefault() => new()
    {
        Mode = PrayerRuleMode.SeasonalFixed,
        SummerHour = 13,
        SummerMinute = 30,
        WinterHour = 12,
        WinterMinute = 30,
        ClampToEarliestValid = true,
    };

    public static PrayerCustomRule FajrBeforeSunriseDefault(int minutes = 30) => new()
    {
        Mode = PrayerRuleMode.BeforeSunrise,
        MinutesBeforeSunrise = minutes,
        ClampToEarliestValid = true,
    };

    public PrayerCustomRule Normalize()
    {
        SummerHour = Math.Clamp(SummerHour, 0, 23);
        SummerMinute = Math.Clamp(SummerMinute, 0, 59);
        WinterHour = Math.Clamp(WinterHour, 0, 23);
        WinterMinute = Math.Clamp(WinterMinute, 0, 59);
        MinutesBeforeSunrise = Math.Clamp(MinutesBeforeSunrise, 5, 120);
        OffsetMinutes = Math.Clamp(OffsetMinutes, -90, 90);
        return this;
    }

    public string ShortSummary(bool isDaylightSavingTime) => Mode switch
    {
        PrayerRuleMode.Standard => Localization.Loc.T("prayerRule.officialShort"),
        PrayerRuleMode.SeasonalFixed => Localization.Loc.T(
            "prayerRule.seasonalShort",
            Localization.Loc.T(isDaylightSavingTime ? "prayerRule.summer" : "prayerRule.winter"),
            (isDaylightSavingTime ? SummerHour : WinterHour).ToString("00", CultureInfo.InvariantCulture) + ":" +
            (isDaylightSavingTime ? SummerMinute : WinterMinute).ToString("00", CultureInfo.InvariantCulture)),
        PrayerRuleMode.BeforeSunrise => Localization.Loc.T("prayerRule.beforeSunriseShort", MinutesBeforeSunrise),
        PrayerRuleMode.OffsetMinutes => Localization.Loc.T("prayerRule.offsetShort",
            OffsetMinutes >= 0 ? $"+{OffsetMinutes}" : OffsetMinutes.ToString(CultureInfo.InvariantCulture)),
        _ => Localization.Loc.T("prayerRule.officialShort"),
    };

    public PrayerCustomRule Clone() => (PrayerCustomRule)MemberwiseClone();
}

public enum PrayerCustomRulePreset
{
    [RawValue("standardOfficial")] StandardOfficial,
    [RawValue("bosnianJamaat")] BosnianJamaat,
}

public static class PrayerCustomRulePresetInfo
{
    public static string DisplayName(this PrayerCustomRulePreset preset) =>
        Localization.Loc.T($"prayerPreset.{preset.ToRaw()}");

    public static Dictionary<PrayerName, PrayerCustomRule> Rules(this PrayerCustomRulePreset preset) => preset switch
    {
        PrayerCustomRulePreset.BosnianJamaat => new Dictionary<PrayerName, PrayerCustomRule>
        {
            [PrayerName.Fajr] = PrayerCustomRule.FajrBeforeSunriseDefault(30),
            [PrayerName.Dhuhr] = PrayerCustomRule.BosnianDhuhrDefault(),
        },
        _ => new Dictionary<PrayerName, PrayerCustomRule>(),
    };
}

public enum DhikrRotationMode
{
    [RawValue("rotatePerBreak")] RotatePerBreak,
    [RawValue("matchBreathing")] MatchBreathing,
}

public static class DhikrRotationModeInfo
{
    public static string DisplayName(this DhikrRotationMode mode) =>
        Localization.Loc.T($"dhikrRotation.{mode.ToRaw()}");
}

// MARK: - Prayer preferences

public sealed class PrayerPreferences
{
    public bool IsEnabled { get; set; }
    public PrayerScheduleSource Source { get; set; } = PrayerScheduleSource.VaktijaBa;
    public int VaktijaLocationId { get; set; } = 77;
    public string VaktijaLocationName { get; set; } = "Sarajevo";
    public int VaktijaEuLocationId { get; set; } = 288;
    public string VaktijaEuLocationSlug { get; set; } = "wien";
    public string VaktijaEuLocationName { get; set; } = "Wien";
    public string VaktijaEuCountryCode { get; set; } = "AT";
    public string VaktijaEuApiKey { get; set; } = string.Empty;
    public string CityName { get; set; } = "Sarajevo";
    public string CountryName { get; set; } = "Bosnia and Herzegovina";
    public double Latitude { get; set; } = 43.8563;
    public double Longitude { get; set; } = 18.4131;
    public string TimeZoneIdentifier { get; set; } = "Europe/Sarajevo";
    public PrayerCalculationMethod CalculationMethod { get; set; } = PrayerCalculationMethod.TurkeyDiyanet;
    public AsrJuristicSchool AsrSchool { get; set; } = AsrJuristicSchool.Standard;
    public HighLatitudeRule HighLatitudeRule { get; set; } = HighLatitudeRule.TwilightAngle;

    /// <summary>Minutes before a prayer's effective time to display a soft pre-prayer reminder.</summary>
    public int PrePrayerReminderMinutes { get; set; } = 10;
    /// <summary>Context-aware adaptive timing (waits for typing lull, respects calls/meetings).</summary>
    public bool SmartAdaptiveNotifications { get; set; } = true;
    /// <summary>Suppresses audible chimes during calls/Focus unless the window is closing soon.</summary>
    public bool QuietDuringMeetingsUntilUrgent { get; set; } = true;
    public int UrgentWindowEndingMinutes { get; set; } = 15;
    public bool PlayPrayerChime { get; set; } = true;
    /// <summary>Defers stretch nudges when a prayer begins within this many minutes.</summary>
    public int DeferStretchMinutesBeforePrayer { get; set; } = 5;

    /// <summary>Per-prayer custom overrides keyed by <see cref="PrayerName"/> raw value.</summary>
    public Dictionary<string, PrayerCustomRule> CustomRulesByRawKey { get; set; } = new();

    public bool ShowDhikrInStretchOverlay { get; set; }
    public DhikrRotationMode DhikrRotationMode { get; set; } = DhikrRotationMode.RotatePerBreak;

    public PrayerCustomRule CustomRule(PrayerName prayer) =>
        CustomRulesByRawKey.TryGetValue(prayer.ToRaw(), out var rule) ? rule : PrayerCustomRule.Standard();

    public void SetCustomRule(PrayerName prayer, PrayerCustomRule rule)
    {
        if (rule.Mode == PrayerRuleMode.Standard)
        {
            CustomRulesByRawKey.Remove(prayer.ToRaw());
        }
        else
        {
            CustomRulesByRawKey[prayer.ToRaw()] = rule;
        }
    }

    public void ApplyPreset(PrayerCustomRulePreset preset)
    {
        CustomRulesByRawKey.Clear();
        foreach (var (prayer, rule) in preset.Rules())
        {
            SetCustomRule(prayer, rule);
        }
    }

    /// <summary>Single source of truth for the active city label across all schedule sources.</summary>
    public string ActiveLocationLabel => Source switch
    {
        PrayerScheduleSource.VaktijaBa => VaktijaLocationName,
        PrayerScheduleSource.VaktijaEu => VaktijaEuLocationName,
        _ => CityName,
    };

    /// <summary>Single source of truth for the resolved local time zone across fetching, scheduling and UI.</summary>
    public TimeZoneInfo EffectiveTimeZone
    {
        get
        {
            switch (Source)
            {
                case PrayerScheduleSource.VaktijaBa:
                    return Resolve("Europe/Sarajevo");
                case PrayerScheduleSource.VaktijaEu:
                {
                    var country = (VaktijaEuCountryCode ?? string.Empty).Trim().ToUpperInvariant();
                    if (country.Length > 0
                        && (string.IsNullOrEmpty(TimeZoneIdentifier)
                            || (TimeZoneIdentifier == "Europe/Sarajevo" && country != "BA")))
                    {
                        return Resolve(DefaultTimeZoneIdentifierForEuCountry(country));
                    }
                    return Resolve(TimeZoneIdentifier) ?? Resolve(DefaultTimeZoneIdentifierForEuCountry(country)) ?? TimeZoneInfo.Local;
                }
                default:
                    return Resolve(TimeZoneIdentifier);
            }
        }
    }

    public static TimeZoneInfo Resolve(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return TimeZoneInfo.Local;
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id);
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.Local;
        }
        catch (InvalidTimeZoneException)
        {
            return TimeZoneInfo.Local;
        }
    }

    /// <summary>Canonical cache key for persisting daily prayer times per source and configuration.</summary>
    public string CacheKey(string dateKey)
    {
        var lat = Latitude.ToString("0.00", CultureInfo.InvariantCulture);
        var lon = Longitude.ToString("0.00", CultureInfo.InvariantCulture);
        return Source switch
        {
            PrayerScheduleSource.VaktijaBa =>
                $"vaktija-{VaktijaLocationId}-{Token(VaktijaLocationName)}-{dateKey}",
            PrayerScheduleSource.VaktijaEu =>
                $"vaktija-eu-{VaktijaEuLocationId}-{Token(VaktijaEuLocationSlug.Length > 0 ? VaktijaEuLocationSlug : VaktijaEuLocationName)}-{dateKey}",
            PrayerScheduleSource.AlAdhan =>
                $"aladhan-{lat}-{lon}-{CalculationMethod.ToRaw()}-{AsrSchool.ToRaw()}-{HighLatitudeRule.ToRaw()}-{dateKey}",
            _ => $"offline-{lat}-{lon}-{CalculationMethod.ToRaw()}-{AsrSchool.ToRaw()}-{HighLatitudeRule.ToRaw()}-{dateKey}",
        };
    }

    /// <summary>
    /// A cache entry is usable only when it belongs to this source and this city. This prevents a
    /// stale Vaktija.ba entry (for example id 5) from being shown as a Vaktija.eu city that happens
    /// to share the same numeric id.
    /// </summary>
    public bool AcceptsCached(RawDailyPrayerTimes entry, string dateKey)
    {
        if (entry is null) return false;
        if (!string.Equals(entry.DateKey, dateKey, StringComparison.Ordinal)) return false;
        if (entry.Source != Source) return false;
        var expected = ActiveLocationLabel;
        return string.IsNullOrWhiteSpace(expected)
               || string.IsNullOrWhiteSpace(entry.LocationLabel)
               || string.Equals(CitySearch.Normalize(expected), CitySearch.Normalize(entry.LocationLabel), StringComparison.Ordinal);
    }

    private static string Token(string? value)
    {
        var normalized = CitySearch.Normalize(value).Replace(' ', '-');
        var builder = new System.Text.StringBuilder(normalized.Length);
        foreach (var character in normalized)
        {
            if (char.IsLetterOrDigit(character) || character == '-') builder.Append(character);
        }
        return builder.Length == 0 ? "city" : builder.ToString();
    }

    /// <summary>Maps ISO-3166-1 alpha-2 European country codes to their primary IANA time zone.</summary>
    public static string DefaultTimeZoneIdentifierForEuCountry(string code) => code.ToUpperInvariant() switch
    {
        "AT" => "Europe/Vienna",
        "DE" => "Europe/Berlin",
        "CH" => "Europe/Zurich",
        "FR" => "Europe/Paris",
        "NL" => "Europe/Amsterdam",
        "BE" => "Europe/Brussels",
        "LU" => "Europe/Luxembourg",
        "SE" => "Europe/Stockholm",
        "DK" => "Europe/Copenhagen",
        "NO" => "Europe/Oslo",
        "FI" => "Europe/Helsinki",
        "GB" => "Europe/London",
        "UK" => "Europe/London",
        "IE" => "Europe/Dublin",
        "PT" => "Europe/Lisbon",
        "IT" => "Europe/Rome",
        "ES" => "Europe/Madrid",
        "PL" => "Europe/Warsaw",
        "CZ" => "Europe/Prague",
        "HU" => "Europe/Budapest",
        "SK" => "Europe/Bratislava",
        "SI" => "Europe/Ljubljana",
        "HR" => "Europe/Zagreb",
        "BA" => "Europe/Sarajevo",
        "RS" => "Europe/Belgrade",
        "XK" => "Europe/Belgrade",
        "ME" => "Europe/Podgorica",
        "MK" => "Europe/Skopje",
        "AL" => "Europe/Tirane",
        "GR" => "Europe/Athens",
        "RO" => "Europe/Bucharest",
        "BG" => "Europe/Sofia",
        "LI" => "Europe/Vaduz",
        "MT" => "Europe/Malta",
        _ => TimeZoneInfo.Local.Id,
    };

    public void Normalize()
    {
        Latitude = Math.Clamp(Latitude, -90, 90);
        Longitude = Math.Clamp(Longitude, -180, 180);
        PrePrayerReminderMinutes = Math.Clamp(PrePrayerReminderMinutes, 0, 60);
        UrgentWindowEndingMinutes = Math.Clamp(UrgentWindowEndingMinutes, 5, 60);
        DeferStretchMinutesBeforePrayer = Math.Clamp(DeferStretchMinutesBeforePrayer, 0, 30);
        foreach (var rule in CustomRulesByRawKey.Values) rule.Normalize();
    }

    public PrayerPreferences Clone()
    {
        var clone = (PrayerPreferences)MemberwiseClone();
        clone.CustomRulesByRawKey = CustomRulesByRawKey.ToDictionary(
            kvp => kvp.Key,
            kvp => kvp.Value.Clone());
        return clone;
    }
}

// MARK: - Schedule & location models

public sealed record VaktijaLocation(int Id, string Name);

public sealed record VaktijaEuLocation(
    int Id,
    string Name,
    string Slug,
    double Latitude,
    double Longitude,
    string CountryCode,
    string CountryName)
{
    public string DisplayCountryName
    {
        get
        {
            var trimmed = (CountryName ?? string.Empty).Trim();
            if (trimmed.Length == 0) return CountryCode;
            var lower = trimmed.ToLowerInvariant();
            if (lower == "bosnia") return "Bosnia & Herzegovina";
            if (lower == "republic of kosovo") return "Kosovo";
            return char.ToUpperInvariant(trimmed[0]) + trimmed[1..];
        }
    }

    public string DisplayLabel => string.IsNullOrEmpty(CountryCode) ? Name : $"{Name}, {CountryCode}";
}

public sealed record GeocodedCityResult(
    string Id,
    string Name,
    string Country,
    double Latitude,
    double Longitude,
    string? TimeZoneIdentifier = null)
{
    public string DisplayLabel => string.IsNullOrEmpty(Country) ? Name : $"{Name}, {Country}";

    public static GeocodedCityResult FromAlAdhanId(int id, string name, string country, double lat, double lon) =>
        new($"aladhan-{id}-{lat:0.00}-{lon:0.00}", name, country, lat, lon);
}

/// <summary>Raw astronomical or official prayer times for a date before custom rules are applied.</summary>
public sealed record RawDailyPrayerTimes(
    string DateKey,
    string LocationLabel,
    PrayerScheduleSource Source,
    DateTime Fajr,
    DateTime Sunrise,
    DateTime Dhuhr,
    DateTime Asr,
    DateTime Maghrib,
    DateTime Isha)
{
    public DateTime Time(PrayerName prayer) => prayer switch
    {
        PrayerName.Fajr => Fajr,
        PrayerName.Sunrise => Sunrise,
        PrayerName.Dhuhr => Dhuhr,
        PrayerName.Asr => Asr,
        PrayerName.Maghrib => Maghrib,
        PrayerName.Isha => Isha,
        _ => Fajr,
    };
}

/// <summary>Resolved prayer slot with official start, effective reminder time, and window end.</summary>
public sealed record ResolvedPrayerEntry(
    PrayerName Prayer,
    DateTime OfficialStart,
    DateTime EffectiveTime,
    DateTime WindowEnd,
    PrayerCustomRule RuleApplied,
    bool WasClampedToValidWindow,
    bool IsDaylightSavingTime)
{
    public bool IsCustomized => RuleApplied.Mode != PrayerRuleMode.Standard;
}

/// <summary>Complete resolved schedule for one calendar day.</summary>
public sealed record DailyPrayerSchedule(
    string DateKey,
    string LocationLabel,
    PrayerScheduleSource Source,
    IReadOnlyList<ResolvedPrayerEntry> Entries)
{
    public ResolvedPrayerEntry? Entry(PrayerName prayer) => Entries.FirstOrDefault(e => e.Prayer == prayer);

    public IReadOnlyList<ResolvedPrayerEntry> ObligatoryEntries =>
        Entries.Where(e => PrayerNameInfo.IsObligatory(e.Prayer)).ToList();
}

/// <summary>Live snapshot summarizing the current prayer window and countdowns.</summary>
public sealed record PrayerStatusSnapshot
{
    public ResolvedPrayerEntry? CurrentWindow { get; init; }
    public ResolvedPrayerEntry? NextPrayer { get; init; }
    public TimeSpan? TimeUntilNextPrayer { get; init; }
    public TimeSpan? TimeRemainingInCurrentWindow { get; init; }
    public double CurrentWindowProgress { get; init; }
    public IReadOnlySet<PrayerName> CompletedPrayersToday { get; init; } = new HashSet<PrayerName>();
    public string LocationLabel { get; init; } = string.Empty;
    public PrayerScheduleSource Source { get; init; } = PrayerScheduleSource.VaktijaBa;

    public static PrayerStatusSnapshot Empty { get; } = new();
}

public enum PrayerAlertKind
{
    [RawValue("prePrayer")] PrePrayer,
    [RawValue("prayerEntered")] PrayerEntered,
    [RawValue("windowClosingUrgent")] WindowClosingUrgent,
}

public static class PrayerAlertKindInfo
{
    public static string TitlePrefix(this PrayerAlertKind kind) => kind switch
    {
        PrayerAlertKind.PrePrayer => "Approaching",
        PrayerAlertKind.PrayerEntered => "Time for",
        PrayerAlertKind.WindowClosingUrgent => "Closing Soon",
        _ => string.Empty,
    };
}

public sealed record PrayerNotificationEvent(
    PrayerName Prayer,
    PrayerAlertKind AlertKind,
    ResolvedPrayerEntry Entry,
    string Headline,
    string Detail,
    bool ShouldPlaySound,
    bool IsQuietMeetingDelivery);
