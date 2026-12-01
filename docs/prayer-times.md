# Prayer times: source identity, cache integrity, and UI refresh

## What went wrong

Two independent problems made Vaktija look broken:

1. **A cache entry was tied only to a numeric location id.**
   `Vaktija.ba` id `5` (Bosanski Brod) and `Vaktija.eu` id `5` (München) could share
   `paktija-eu-5-…` cache files after a provider switch. The app then showed Bosanski Brod Asr
   (13:50) while the page said München, or no rows at all.
2. **The Prayer page rebuilt its provider combo boxes every time it was opened.** Rebuilding the
   combo box raised selection events, which applied the preferences, reset the prayer runtime and
   started an asynchronous refresh. The page then rendered `--:--` and never refreshed when the
   schedule arrived.

## The fix

- Cache keys now contain **source + location identity**:
  - `vaktija-{id}-{city}-{date}`
  - `vaktija-eu-{id}-{slug}-{date}`
- Cached entries are accepted only when **source, date, and city label** match the current
  preferences (`PrayerPreferences.AcceptsCached`). Old wrong entries are ignored and replaced by a
  live fetch.
- The Prayer page suppresses change events while rebuilding its controls (`_loading` guard), so
  opening the page no longer resets the schedule.
- The page subscribes to `AppHost.StateChanged`; when the schedule or next-prayer state changes, it
  refreshes the five rows and the “Danas” card. If the schedule is missing when the page opens, it
  starts one forced refresh.

## Live verification

With **Vaktija.eu → München** on 29 November 2026, the app now renders:

```text
Fajr      05:48
Podne     12:07
Ikindija  14:09
Akšam     16:31
Jacija    18:01
München · Vaktija.eu
```

These are exactly the civil times decoded from the live Vaktija.eu `__NEXT_DATA__` page
(`2026-11-29T04:48Z`, `11:07Z`, `13:09Z`, `15:31Z`, `17:01Z` in Europe/Berlin).

![Corrected prayer page](screenshots/prayer.png)

## Tests

`PrayerCacheIdentityTests` asserts:

- the EU cache key includes the city slug and cannot equal a BA key for the same numeric id;
- a Bosanski Brod/`VaktijaBa` entry is rejected for München/`VaktijaEu`;
- the same entry with the right source and city is accepted, and a different date is rejected.

**127/127 unit tests pass**, and the installed build passes **46/46 UI steps** plus `--selftest`.

See [custom-prayer-times.md](custom-prayer-times.md) for fixed seasonal/jamaat times such as Dhuhr 13:30 summer / 12:30 winter.
