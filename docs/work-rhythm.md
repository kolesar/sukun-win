# Work rhythm, meeting insights, and adaptive break policy

Ported from Sukun for macOS v1.2 (`WorkRhythmAnalyzer`, `AdaptiveBreakPolicy`, `HourlyActivityBucket`, and `DailyMeetingDigest`) to the Windows core.

## What it adds

- **Meeting digest** — deduplicated, merged busy calendar meetings, back-to-back chains, period distribution, and per-hour minutes.
- **Hourly work rhythm** — local active, deep-focus, and meeting minutes per clock hour.
- **Peak focus window** — a contiguous two-hour window weighted toward deep focus and penalized by meetings.
- **Receptive break window** — the two-hour window with the strongest observed break acceptance.
- **Adaptive break policy** — combines the contextual bandit with deterministic ergonomic rules:
  - post-meeting decompression for neck, shoulders, and chest after a 20+ minute meeting;
  - post-lunch standing bias (12:30–15:00) after 25+ minutes sitting;
  - standing/circulation bias after 50+ minutes sitting;
  - peak-focus flow protection with calmer pacing;
  - afternoon energy cadence;
  - seated constraints before an imminent meeting always win.

## Where it lives

- `src/Sukun.Core/Intelligence/WorkRhythmAnalyzer.cs`
- `src/Sukun.Core/Intelligence/AdaptiveBreakPolicy.cs`
- `src/Sukun.Core/Models/History.cs`
- `src/Sukun.Core/Context/ContextEngine.cs`
- `src/Sukun.App/AppHost.cs`
- `src/Sukun.App/ViewModels/MainViewModel.cs`
- `src/Sukun.App/Views/Pages/InsightsPage.xaml`

![Work rhythm in Insights](screenshots/work-rhythm.png)

The work-rhythm card appears in **Insights** and shows 7-day meetings, peak focus, receptive break time, deep-focus share, a 24-hour desk-rhythm chart, and the current adaptive rationale.

## Privacy

All telemetry stays on the device:

- no window titles, keystrokes, or event titles in the rhythm history;
- only counts, durations, and hour buckets;
- no network calls for this feature.

## Verification

- `WorkRhythmAnalyzerTests` covers meeting deduplication/merge/back-to-back/periods, peak focus, receptive window, and legacy stats.
- `AdaptiveBreakPolicyTests` covers post-lunch standing, imminent-meeting seated constraints, post-meeting decompression, and peak-focus pacing.
- `ContextTelemetryTests` covers hourly deep-focus/meeting accumulation, live call completion, recent-meeting memory, and clearing after a completed break.
- The suite now contains **127 tests**.
