using Sukun.Core;
using Sukun.Core.Prayer;

namespace Sukun.App.Services;

/// <summary>
/// Adapts <see cref="PrayerTimesService"/> (providers + disk cache + offline astronomy fallback)
/// to the app's <see cref="IPrayerTimesSource"/> seam.
/// </summary>
public sealed class PrayerTimesAdapter : IPrayerTimesSource
{
    private readonly PrayerTimesService _service;

    public PrayerTimesAdapter(string cacheDirectory)
    {
        _service = new PrayerTimesService(cacheDirectory: cacheDirectory);
    }

    /// <summary>Uses an existing service (tests and deterministic offline scenarios).</summary>
    public PrayerTimesAdapter(PrayerTimesService service)
    {
        _service = service;
    }

    public string Name => "Prayer times";

    public PrayerTimesService Service => _service;

    public async Task<RawDailyPrayerTimes?> GetDayAsync(
        DateTime localDate,
        PrayerPreferences preferences,
        CancellationToken cancellationToken)
    {
        var instant = PrayerTime.ToUtc(localDate.Date, preferences.EffectiveTimeZone);
        return await _service.FetchDailyTimesAsync(instant, preferences, cancellationToken);
    }
}
