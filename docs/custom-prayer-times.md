# Custom per-prayer times (static jamaat times)

Sukun for Windows now exposes the macOS **Custom Per-Prayer Scheduling** feature on
**Namaz prvo → Prilagođena vremena namaza**.

This is for mosques or communities that keep a **fixed clock time** instead of the calculated
astronomical start — for example:

- Dhuhr **13:30 in summer** and **12:30 in winter**
- Fajr **30 minutes before sunrise**
- A local congregation offset of **+10 / -5 minutes**

## Rules

| Mode | What it does |
|---|---|
| **Official Vaktija time** | No override; use the provider/astronomical start. |
| **Fixed seasonal (Summer / Winter)** | Uses the summer clock while daylight saving is active, otherwise the winter clock. |
| **Minutes before sunrise** | Available for Fajr only. |
| **Minute offset (+/-)** | Moves the start earlier or later within the valid window. |

**Never earlier than the official start** (default on) clamps a fixed clock so a reminder can
never fire before the valid astronomical start. For example, if winter Dhuhr starts at 12:40,
setting 12:30 will use 12:40 instead. A fixed time after the next prayer is also clamped to one
minute before that window ends.

## Presets

- **Džemat preset** — Dhuhr 13:30 summer / 12:30 winter, Fajr 30 minutes before sunrise.
- **Standard Vaktija** — clears all custom rules.

Both presets are localized; individual prayer rules are saved immediately to the state file and
survive restart.

## Why it is safe

- Inputs accept `HH:mm` and `HH.MM` (so `12.30` works) and are range-checked.
- The schedule engine is the single place where rules are applied; the daily provider times remain
  untouched and the custom effective time is shown separately.
- DST is resolved through the selected IANA time zone, not the operating-system clock alone.
- The current rule is summarized under the card, e.g. `Aktivno: Zima 12:30`.

## Verified

The UI was driven end-to-end through Windows UI Automation:

1. Select **Podne**.
2. Select **Fiksno sezonsko**.
3. Enter summer `13:30`, winter `12:30`.
4. Apply.
5. The schedule changed Dhuhr from `12:07` to **`12:30`**, and the summary showed
   `Aktivno: Zima 12:30`.
6. Selecting **Standardna vaktija** restored Dhuhr to `12:07` and `Aktivno: Zvanično`.

Core rule behavior — winter/summer selection, sunrise-relative Fajr, offsets, and both clamp
guards — is covered by the existing `PrayerScheduleEngine` tests.

The card is fully localized in all ten app languages.
