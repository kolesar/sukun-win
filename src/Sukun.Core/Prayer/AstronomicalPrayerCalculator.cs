namespace Sukun.Core.Prayer;

/// <summary>
/// Zero-dependency astronomical prayer time calculator based on Jean Meeus's solar algorithms.
/// Serves both as the standalone offline engine and as the automatic fallback when network APIs
/// are unavailable.
/// </summary>
/// <remarks>
/// <para>
/// The implementation is a 1:1 numerical port of the macOS engine: Julian day, low-precision solar
/// coordinates, equation of time, hour angles, the Asr shadow factor and the high-latitude night
/// portion rules are intentionally kept in the same order and with the same constants so the
/// produced times match the Swift app to the minute.
/// </para>
/// <para>
/// All public helpers are pure functions of their arguments, which keeps the solar geometry
/// directly testable. Returned times are absolute <see cref="DateTimeKind.Utc"/> instants; the
/// caller always supplies the location's <see cref="TimeZoneInfo"/> — the machine's local zone is
/// never consulted for prayer math.
/// </para>
/// </remarks>
public static class AstronomicalPrayerCalculator
{
    /// <summary>Computes the raw daily prayer times for a date at a location.</summary>
    /// <param name="date">Reference instant; its civil date in <paramref name="timeZone"/> is calculated.</param>
    /// <param name="latitude">Latitude in decimal degrees (north positive).</param>
    /// <param name="longitude">Longitude in decimal degrees (east positive).</param>
    /// <param name="locationLabel">Human-readable location label persisted with the schedule.</param>
    /// <param name="method">Calculation convention supplying the Fajr/Isha twilight angles.</param>
    /// <param name="asrSchool">Juristic school controlling the Asr shadow factor (1.0 or 2.0).</param>
    /// <param name="highLatitudeRule">Fallback night-portion rule for high-latitude summers.</param>
    /// <param name="timeZone">Location time zone used to resolve civil clock hours.</param>
    public static RawDailyPrayerTimes Calculate(
        DateTime date,
        double latitude,
        double longitude,
        string locationLabel,
        PrayerCalculationMethod method,
        AsrJuristicSchool asrSchool,
        HighLatitudeRule highLatitudeRule,
        TimeZoneInfo timeZone)
    {
        ArgumentNullException.ThrowIfNull(timeZone);

        var localDate = PrayerTime.FromUtc(PrayerClockParser.AsInstant(date), timeZone).Date;
        var year = localDate.Year;
        var month = localDate.Month;
        var day = localDate.Day;

        var dateKey = PrayerClockParser.DateKey(localDate);

        // Evaluate the time zone offset at local solar noon so DST transition days use the active daytime offset.
        var referenceNoonLocal = localDate.AddHours(12);
        var timeZoneOffsetHours = timeZone.GetUtcOffset(referenceNoonLocal).TotalHours;

        var julianDay = JulianDay(year, month, day);
        var d = julianDay - 2451545.0;

        // Solar coordinates (low-precision Meeus equations accurate within ~1 minute).
        var g = DegreesToRadians(NormalizeAngle(357.529 + 0.98560028 * d));
        var q = NormalizeAngle(280.459 + 0.98564736 * d);
        var l = DegreesToRadians(NormalizeAngle(q + 1.915 * Math.Sin(g) + 0.020 * Math.Sin(2.0 * g)));

        var e = DegreesToRadians(23.439 - 0.00000036 * d);
        var declination = Math.Asin(Math.Sin(e) * Math.Sin(l));
        var rightAscensionHours = RadiansToDegrees(Math.Atan2(Math.Cos(e) * Math.Sin(l), Math.Cos(l))) / 15.0;
        var normalizedRightAscension = NormalizeHours(rightAscensionHours);

        // Normalize the equation of time into [-12, +12] hours to avoid ±24h wraparound near the vernal equinox.
        var equationOfTime = (q / 15.0) - normalizedRightAscension;
        if (equationOfTime > 12.0)
        {
            equationOfTime -= 24.0;
        }
        else if (equationOfTime < -12.0)
        {
            equationOfTime += 24.0;
        }

        // Solar transit (Dhuhr) in local clock hours.
        var dhuhrHours = 12.0 + timeZoneOffsetHours - (longitude / 15.0) - equationOfTime;

        const double sunriseAngle = 0.8333;
        var sunriseDelta = HourAngleHours(latitude, declination, sunriseAngle) ?? 6.0;
        var sunriseHours = dhuhrHours - sunriseDelta;
        var sunsetHours = dhuhrHours + sunriseDelta;

        // Asr time (shadow length = shadow factor + tan(|lat - decl|)).
        var latitudeRadians = DegreesToRadians(latitude);
        var asrTargetAngle = RadiansToDegrees(
            Math.Atan(1.0 / (asrSchool.ShadowFactor() + Math.Tan(Math.Abs(latitudeRadians - declination)))));
        var asrDelta = HourAngleHoursAtAltitude(latitude, declination, asrTargetAngle) ?? 3.5;
        var asrHours = dhuhrHours + asrDelta;

        // Fajr & Isha with high-latitude fallback.
        var nightDuration = (sunriseHours + 24.0) - sunsetHours;

        double fajrHours;
        var fajrAngle = method.FajrAngle();
        var fajrDeltaValue = HourAngleHours(latitude, declination, fajrAngle);

        if (fajrDeltaValue is not null
            && (Math.Abs(latitude) < 48.5 || (dhuhrHours - fajrDeltaValue.Value) < sunriseHours))
        {
            fajrHours = dhuhrHours - fajrDeltaValue.Value;
            if (Math.Abs(latitude) >= 48.5)
            {
                var portion = HighLatitudeNightPortion(fajrAngle, highLatitudeRule) * nightDuration;
                var minAllowed = sunriseHours - portion;
                if (fajrHours < minAllowed)
                {
                    fajrHours = minAllowed;
                }
            }
        }
        else
        {
            var portion = HighLatitudeNightPortion(fajrAngle, highLatitudeRule) * nightDuration;
            fajrHours = sunriseHours - portion;
        }

        double ishaHours;
        var fixedMinutesAfterMaghrib = method.IshaFixedMinutesAfterMaghrib();
        if (fixedMinutesAfterMaghrib is not null)
        {
            ishaHours = sunsetHours + (fixedMinutesAfterMaghrib.Value / 60.0);
        }
        else
        {
            var ishaAngle = method.IshaAngle() ?? 17.0;
            var ishaDeltaValue = HourAngleHours(latitude, declination, ishaAngle);

            if (ishaDeltaValue is not null
                && (Math.Abs(latitude) < 48.5 || (dhuhrHours + ishaDeltaValue.Value) > sunsetHours))
            {
                ishaHours = dhuhrHours + ishaDeltaValue.Value;
                if (Math.Abs(latitude) >= 48.5)
                {
                    var portion = HighLatitudeNightPortion(ishaAngle, highLatitudeRule) * nightDuration;
                    var maxAllowed = sunsetHours + portion;
                    if (ishaHours > maxAllowed)
                    {
                        ishaHours = maxAllowed;
                    }
                }
            }
            else
            {
                var portion = HighLatitudeNightPortion(ishaAngle, highLatitudeRule) * nightDuration;
                ishaHours = sunsetHours + portion;
            }
        }

        // Slight safety margin matching the Diyanet/Takvim convention (+1 minute for Dhuhr and Maghrib).
        var dhuhrAdjusted = dhuhrHours + (1.0 / 60.0);
        var maghribAdjusted = sunsetHours + (1.0 / 60.0);

        return new RawDailyPrayerTimes(
            dateKey,
            locationLabel,
            PrayerScheduleSource.OfflineAstronomical,
            DateFromHours(fajrHours, localDate, timeZone),
            DateFromHours(sunriseHours, localDate, timeZone),
            DateFromHours(dhuhrAdjusted, localDate, timeZone),
            DateFromHours(asrHours, localDate, timeZone),
            DateFromHours(maghribAdjusted, localDate, timeZone),
            DateFromHours(ishaHours, localDate, timeZone));
    }

    // MARK: - Solar geometry helpers

    /// <summary>Julian day number for a Gregorian calendar date (Meeus, chapter 7).</summary>
    public static double JulianDay(int year, int month, int day)
    {
        var y = year;
        var m = month;
        if (m <= 2)
        {
            y -= 1;
            m += 12;
        }
        var a = Math.Floor(y / 100.0);
        var b = 2.0 - a + Math.Floor(a / 4.0);
        return Math.Floor(365.25 * (y + 4716))
               + Math.Floor(30.6001 * (m + 1))
               + day + b - 1524.5;
    }

    /// <summary>
    /// Hour angle (in hours) for the sun being <paramref name="angleBelowHorizon"/> degrees below the horizon.
    /// </summary>
    /// <returns><c>null</c> when the sun never reaches that depression (polar day/night).</returns>
    public static double? HourAngleHours(double latitude, double declination, double angleBelowHorizon) =>
        HourAngleHoursAtAltitude(latitude, declination, -angleBelowHorizon);

    /// <summary>Hour angle (in hours) for the sun reaching <paramref name="altitudeAngle"/> degrees.</summary>
    /// <returns><c>null</c> when the sun never reaches that altitude (polar day/night).</returns>
    public static double? HourAngleHoursAtAltitude(double latitude, double declination, double altitudeAngle)
    {
        var latitudeRadians = DegreesToRadians(latitude);
        var altitudeRadians = DegreesToRadians(altitudeAngle);
        var numerator = Math.Sin(altitudeRadians) - Math.Sin(latitudeRadians) * Math.Sin(declination);
        var denominator = Math.Cos(latitudeRadians) * Math.Cos(declination);
        if (Math.Abs(denominator) <= 1e-9) return null;

        var cosH = numerator / denominator;
        if (cosH is < -1.0 or > 1.0) return null;

        return RadiansToDegrees(Math.Acos(cosH)) / 15.0;
    }

    /// <summary>Fraction of the night used by the selected high-latitude fallback rule.</summary>
    public static double HighLatitudeNightPortion(double angle, HighLatitudeRule rule) => rule switch
    {
        HighLatitudeRule.TwilightAngle => angle / 60.0,
        HighLatitudeRule.MiddleOfTheNight => 0.5,
        HighLatitudeRule.SeventhOfTheNight => 1.0 / 7.0,
        _ => angle / 60.0,
    };

    /// <summary>
    /// Converts local clock hours into an absolute UTC instant on the given civil day,
    /// rolling into the next day when the hour count exceeds 24 (post-midnight Isha).
    /// </summary>
    public static DateTime DateFromHours(double hours, DateTime startOfDayLocalDate, TimeZoneInfo timeZone)
    {
        ArgumentNullException.ThrowIfNull(timeZone);

        var totalMinutes = (int)Math.Round(hours * 60.0, MidpointRounding.AwayFromZero);
        var dayOffset = (int)Math.Floor(totalMinutes / 1440.0);
        var minuteOfDay = ((totalMinutes % 1440) + 1440) % 1440;
        var hour = minuteOfDay / 60;
        var minute = minuteOfDay % 60;

        var targetDay = startOfDayLocalDate.AddDays(dayOffset);
        var wallClock = new DateTime(targetDay.Year, targetDay.Month, targetDay.Day, hour, minute, 0, DateTimeKind.Unspecified);

        // The Swift implementation only falls back to raw interval arithmetic if Calendar refuses the
        // wall clock time; TimeZoneInfo conversion always succeeds, so the fallback is unnecessary here.
        return PrayerTime.ToUtc(wallClock, timeZone);
    }

    /// <summary>Degrees to radians.</summary>
    public static double DegreesToRadians(double degrees) => degrees * Math.PI / 180.0;

    /// <summary>Radians to degrees.</summary>
    public static double RadiansToDegrees(double radians) => radians * 180.0 / Math.PI;

    /// <summary>Normalizes an angle into <c>[0, 360)</c>.</summary>
    public static double NormalizeAngle(double angle)
    {
        var normalized = angle % 360.0;
        if (normalized < 0) normalized += 360.0;
        return normalized;
    }

    /// <summary>Normalizes an hour value into <c>[0, 24)</c>.</summary>
    public static double NormalizeHours(double hours)
    {
        var normalized = hours % 24.0;
        if (normalized < 0) normalized += 24.0;
        return normalized;
    }
}
