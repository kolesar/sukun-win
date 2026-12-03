# Sukun for Windows

A native Windows build of Sukun (سكون) — the calm, evidence-based desk-wellness assistant from the Sukun
macOS project. The scheduling engine, exercise library, adaptive bandit, prayer algorithms, and OAuth
integration were ported one-for-one from the macOS Swift sources; the presentation layer is a new
Windows 11–styled WPF application.

```
.
├─ src/Sukun.Core/     # platform-neutral port of SukunCore (net8.0, zero dependencies)
├─ src/Sukun.App/      # WPF shell: tray, popover, HUD, overlay, dashboard, onboarding
├─ tests/Sukun.Tests/  # zero-dependency console test suite (127 tests)
├─ scripts/generate-icons.ps1 # multi-resolution app icon + 256 px mark
├─ scripts/            # build.ps1, bootstrap-dotnet.ps1
├─ docs/screenshots/   # rendered windows (regenerate with --render)
└─ Sukun.Windows.sln
```

## Screenshots

| | |
| --- | --- |
| ![Popover](docs/screenshots/popover.png) | ![Overview](docs/screenshots/overview.png) |
| **Menu-bar popover** — countdown ring, sitting meter, Prayer First card, one-click actions | **Overview** — live state, daily counters, weekly rhythm, quick resets |
| ![Break HUD](docs/screenshots/break-hud.png) | ![Overlay](docs/screenshots/overlay.png) |
| **Tier-1 floating HUD** — non-activating, snooze/skip/swap | **Tier-2 overlay** — breath pacer, phase cue, keyboard control |
| ![Insights](docs/screenshots/insights.png) | ![Exercises](docs/screenshots/exercise-library.png) |
| **Insights** — 7/30-day rhythm, sitting bouts, learned bandit, streaming coach | **Exercise library** — twelve clinical resets with citations |
| ![Prayer](docs/screenshots/prayer.png) | ![Calendars](docs/screenshots/calendars.png) |
| **Prayer First** — providers, location search, rules, Dhikr | **Calendars & sensors** — ICS, Microsoft 365, live signals |
| ![Light theme](docs/screenshots/overview-light.png) | ![Onboarding](docs/screenshots/onboarding.png) |
| **Light theme** — warm neutrals, AA contrast | **Onboarding** — three calm, skippable steps |
| ![Installer welcome](docs/screenshots/installer-welcome.png) | ![Installer options](docs/screenshots/installer-options.png) |
| **Installer** — per-user, self-contained, all ten languages | **Options** — install path, shortcuts, launch after setup |
| ![City search](docs/screenshots/city-search.png) | ![Selected city](docs/screenshots/city-selected.png) |
| **City search** — optional diacritics, all 118 BiH cities | **Selected** — official id, coordinates, refreshed Salah card |

Automated UI-test captures (onboarding, HUDs, modals, light theme, RTL) live in
[`docs/uitest/`](docs/uitest), together with the 46-step `uitest-report.txt`.

## Design and color

Sukun's visual system is documented and tested, not improvised. It follows the Windows 11 / Fluent 2
principles (calm, effortless, coherent), the Windows type ramp, 4/8 px geometry, and WCAG 2.2 AA
contrast, focus, and target-size requirements. Light, dark, and **High Contrast** are first-class;
**Follow system** is the default and updates live. Decorative motion is skipped when Windows
animations are off.

A few deliberate choices: the accent is a calibrated mint rather than the Windows accent color
(a user-chosen accent could fail contrast), dark mode uses a soft charcoal rather than pure black,
and light mode uses warm off-white rather than pure white. Mica/Acrylic are intentionally not used
because WPF's custom chrome would make contrast and performance unpredictable.

Read the research, audit, tokens, and verification:
[`docs/design-system.md`](docs/design-system.md).

## Languages

The interface ships in **Bosnian, English, German, Slovenian, Macedonian, Albanian, Arabic, Urdu,
Turkish, and French**, with right-to-left layout and fonts for Arabic and Urdu. Pick a language on
the first onboarding screen or later in **General → Language** ("Follow system" tracks Windows).
Changing language is immediate — no restart — and is remembered.

Bosnian is a first-class adaptation, not a literal translation: Salah is *namaz*, wudu is *abdest*,
the timetable is *takvim*, and prayer names follow local usage (Fajr, Podne, Ikindija, Akšam, Jacija).
The Bosnian build also includes a complete clinical content pack (exercise instructions, phase cues,
health facts), so the break overlay is fully Bosnian.

All ten languages cover the entire interface, settings, onboarding, dialogs, status text, and domain
labels. Exercise/health long-form content and coach prose are translated through content packs;
Bosnian is complete, and other languages fall back to English for that content until a verified pack
is contributed. Adding a language or a content pack is data-only.

| | |
| --- | --- |
| ![Bosnian interface](docs/screenshots/language-bosnian.png) | ![Arabic interface, right to left](docs/screenshots/language-arabic-rtl.png) |
| **Bosnian** — *Namaz prvo*, Fajr/Podne/Ikindija/Akšam/Jacija, fully translated clinical content | **Arabic** — mirrored layout, Arabic day labels, RTL charts |

Architecture, key conventions, coverage matrix, and the extension guide:
[`docs/localization.md`](docs/localization.md).

## Install

Build **`SukunSetup.exe`** with `scripts/build-setup.ps1` (it is generated under `artifacts/` and is intentionally not committed because of its size). The wizard is self-contained: it needs no administrator rights, no
separate .NET installation, and installs for the current Windows account only. It can also reinstall
or uninstall, preserves history in `%LOCALAPPDATA%\Sukun`, and ships in all ten app languages.

```powershell
# from the repository, build the installer
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/build-setup.ps1
# output: artifacts/SukunSetup.exe
```

The same executable supports silent install/uninstall; see [`docs/installer.md`](docs/installer.md). City search: [`docs/city-search.md`](docs/city-search.md). Windows AI: [`docs/intelligence.md`](docs/intelligence.md). Calendar integration: [`docs/calendars.md`](docs/calendars.md). Animation pacing: [`docs/exercise-animation.md`](docs/exercise-animation.md). Dhikr language policy: [`docs/dhikr-localization.md`](docs/dhikr-localization.md). Vaktija cache/live verification: [`docs/prayer-times.md`](docs/prayer-times.md). Fixed seasonal/jamaat times: [`docs/custom-prayer-times.md`](docs/custom-prayer-times.md). Work rhythm and adaptive pacing: [`docs/work-rhythm.md`](docs/work-rhythm.md). Windows updater and release manifest: [`docs/updates.md`](docs/updates.md). HUD interaction design: [`docs/hud-design.md`](docs/hud-design.md). Release automation: [`docs/release.md`](docs/release.md).

## Quick start

Requirements for building: Windows 10 1809+ or Windows 11, x64. No Visual Studio required — only
the .NET 8 SDK. The installed app and the setup wizard do not require a separate .NET installation.

```powershell
# 1. Install the SDK locally into .tools\dotnet (per-user, no admin)
./scripts/bootstrap-dotnet.ps1

# 2. Build + run the tests
./scripts/build.ps1 -Configuration Debug

# 3. Install into your profile (Start Menu + optional desktop shortcut, Apps & features entry)
./scripts/install.ps1 -DesktopShortcut

# Or run straight from the build tree
./src/Sukun.App/bin/Debug/net8.0-windows/Sukun.exe
```

`install.ps1` needs no administrator rights; it writes only to `%LOCALAPPDATA%\Programs\Sukun`,
`HKCU`, and the Start Menu. Remove it later with
`./scripts/install.ps1 -Uninstall` (your history is left untouched unless you delete
`%LOCALAPPDATA%\Sukun`).

`build.ps1` finds the repository-local SDK first, then one on `PATH`. It always runs the test suite.

To produce a distributable build:

```powershell
# Framework-dependent (small; requires the .NET 8 Desktop Runtime on the target PC)
./scripts/build.ps1 -Publish

# Self-contained single file (~150 MB; nothing to install on the target PC)
./scripts/build.ps1 -Publish -SelfContained
```

Artifacts land in `artifacts/Sukun/Sukun.exe`.

## What it does

- **Two-step breaks.** A non-activating floating HUD first, then an optional full-screen breathing
  overlay. Esc skips, Space pauses, and the overlay's circle follows a 4-4-6 or physiological-sigh
  cadence.
- **Deterministic context engine.** Detects work start, natural away breaks (150 s credit), 45-minute
  session resets, meetings, full-screen presentations, Focus Assist, and typing lulls; protects flow
  by waiting for a breakpoint; enforces "no more than 30 minutes unbroken sitting" pacing and a
  2-hour hard cap that insists on a walking break.
- **Body-region rotation.** Twelve clinical desk resets with citations and safety cues, selected to
  avoid recently used regions and exercises.
- **Contextual bandit.** Learns pacing and body-region preferences per (time of day × work mode ×
  cognitive load). Everything is local and inspectable in Insights.
- **Prayer First.** Vaktija.ba, Vaktija.eu, AlAdhan, and a fully offline Jean Meeus astronomical
  calculator; seasonal/jamaat and sunrise-relative custom rules with Takvim clamping; pre-prayer,
  entrance, and urgent window-closing alerts; private completion tracking; optional breath-synced
  Dhikr inside the stretch overlay.
- **Coach.** A grounded, streaming coach with six live tools (schedule, stats, focus note, pause,
  prayer, start stretch). It works fully offline in deterministic mode, or against Ollama or any
  OpenAI-compatible endpoint.
- **Calendars.** ICS/webcal subscriptions and local `.ics` files (Apple Calendar's replacement), plus
  Microsoft 365 Outlook calendar and Teams presence via OAuth2 PKCE + Microsoft Graph.

## Windows-specific mapping

| macOS | Windows |
| --- | --- |
| Menu-bar item + `NSPopover` | `NotifyIcon` in the notification area + custom glass popover |
| `NSPanel` HUD / full-screen overlay | WPF topmost, non-activating `Window`s, per-monitor overlay |
| `GetLastInputInfo` (IOKit HID) | `GetLastInputInfo` via `user32.dll` |
| CoreAudio / CoreMediaIO call detection | Windows capability consent store (`CapabilityAccessManager`) |
| Focus mode | `SHQueryUserNotificationState` + toast settings |
| EventKit (iCloud/Google/Exchange) | RFC 5545 ICS subscriptions + files, and Microsoft Graph |
| `FoundationModels` | `ICoachLanguageModel`: automatic local-model discovery (Ollama/Foundry Local/any OpenAI-compatible endpoint) with a labeled guided fallback |
| `AVSpeechSynthesizer` | SAPI 5 (late-bound COM) |
| `NSSound` chimes | in-memory 16-bit PCM WAV, `SoundPlayer` (same note tables) |
| Keychain | DPAPI (`CryptProtectData`) |
| `UserDefaults` | `%LOCALAPPDATA%\Sukun\sukun-state.json` (atomic writes) |

## Data and privacy

All state lives in `%LOCALAPPDATA%\Sukun`:

```
sukun-state.json     preferences, today's stats, 30-day history, learned bandit, calendar config
prayer-cache/        daily prayer schedules (per source + configuration)
ics-cache/           fetched calendar feeds + HTTP validators
tokens/              DPAPI-encrypted Microsoft 365 token bundles
logs/                startup/diagnostic errors only
```

Sukun never records audio, never captures the screen, never reads window contents, and never uploads
usage data. Network access only happens for the prayer provider or calendar bridge you configure.
Set `SUKUN_DATA_DIR` to relocate storage (portable/testing).

## Keyboard

- `Ctrl + Alt + B` — take a break now (or skip a running break).
- Popover: `Esc` closes.
- Overlay: `Esc` skip, `Space` pause, `D`/`Z` toggle Dhikr.

## Verification

```powershell
# 127 unit tests over the ported core (engine, library, bandit, prayer, astronomy, audio, localization, design system)
dotnet run --project tests/Sukun.Tests

# End-to-end smoke test: persistence, sensors, astronomy, coach, integrations
Sukun.exe --selftest

# 46-step scripted UI test: drives the real controls through their automation peers,
# asserts state after every interaction, and screenshots each step
Sukun.exe --uitest .\uitest

# Render every window to PNG for visual review (no screen capture needed)
Sukun.exe --render .\screenshots

# Build the multilingual, self-contained installer wizard
powershell -ExecutionPolicy Bypass -File scripts/build-setup.ps1
```

All diagnostics modes write to the data directory, so they also work on a locked or remote
session. `--uitest` covers onboarding (all three steps, sliders, combos, toggles), the popover
(countdown, pause/resume, snooze), the break HUD (stretch, eye reset, prayer) and its handoff to the
overlay (pause, skip), every dashboard page, the theme switch, settings guards, exercise filtering,
provider changes, both modal dialogs (location search, ICS subscription), language switching through
the General picker (Bosnian, Arabic RTL, Urdu RTL, German), persistence across a restart, accessibility
names, and tray initialization. The latest run is committed under
`docs/uitest/` with screenshots and `uitest-report.txt`.

Recent UI-test findings that were fixed: the HUD animation set a `RenderTransform` on a `Window`
(throwing before the HUD appeared), and saving preferences replaced the state document without the
calendar integration block, silently dropping ICS subscriptions.

## Platform notes and limits

- **Notifications.** Break and prayer alerts are the app's own WPF HUDs; completion notices use the
  tray balloon. Windows Action Center toasts would require a Start-menu AUMID registration, which a
  portable exe cannot rely on. HUDs are never lost: they are topmost and non-activating.
- **Distribution.** The published exe is unsigned. Windows SmartScreen will warn on first launch
  until you sign it with your own code-signing certificate
  (`signtool sign /fd SHA256 /a Sukun.exe`). Sukun never requests elevation.
- **Self-contained publish** downloads runtime packs from NuGet the first time. If the build machine
  is offline, use the default framework-dependent publish and install the .NET 8 Desktop Runtime.
- ICS recurrence supports DAILY/WEEKLY/MONTHLY/YEARLY with INTERVAL, COUNT, UNTIL, BYDAY (+ordinals),
  BYMONTHDAY, BYMONTH, BYSETPOS, RDATE/EXDATE and RECURRENCE-ID overrides. `BYHOUR`, `BYMINUTE`,
  `BYYEARDAY` and `BYWEEKNO` are parsed but not expanded.
- Microphone/camera detection reads the Windows consent store. Some legacy apps that capture through
  a service are reported as "in use" only while the system records a start without a stop.
- Window titles are never read; only the process name is mapped to a work category.
- The coach's tool protocol is JSON over the OpenAI-compatible chat API. Ollama, llama.cpp and LM
  Studio work; providers that require native function calling are not used.
- Building on a machine with an unusual network policy may require
  `-m:1 -nodeReuse:false` for solution-wide builds; `build.ps1` already disables node reuse.
