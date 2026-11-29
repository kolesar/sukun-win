# Localization architecture

Sukun for Windows ships an interface in **Bosnian, English, German, Slovenian, Macedonian, Albanian,
Arabic, Urdu, Turkish, and French**, with right-to-left layout for Arabic and Urdu.

The design keeps one source of truth, lets language change at runtime without a restart, and adds a
language without touching views.

## Principles → implementation

| Principle | How it is honoured |
| --- | --- |
| **SSOT** | Every interface string lives in exactly one key space, authored in `Sukun.Core/Localization/strings.en.json`. The same keys are used by XAML, view models, and domain types. English is the fallback language and the reference for placeholders. |
| **SRP** | `LanguageInfo` only describes a language (code, native name, direction, fonts). `Localizer` only resolves and formats strings. `LocalizationService` only applies a language to the shell (fonts, direction, persistence). `ContentText` only resolves exercise/fact content. Views contain no culture branching. |
| **OCP** | Adding a language is additive: drop `strings.xx.json` beside the built-ins, register it in `AppLanguages.All`, and the picker, RTL, fonts, and tests pick it up. Adding a translation for clinical content is additive too — no code change. |
| **DRY** | One `{loc:Tr key}` markup extension and one `Loc.T(key, args)` facade; status titles, labels, and notices are shared keys (`common.*`, `status.*`) rather than per-view duplicates. |
| **KISS** | Flat JSON key→string catalogs, a string.Format-style placeholder model, and a three-step fallback chain (current → English → key). No code generation step, no satellite assemblies, no build-time culture list. |
| **DIP** | Domain display text depends on the `Loc` facade, not on WPF. Content lookups (`ContentText`) take a fallback source string, so the core never needs a view. |
| **SCOUT** (single source, consistency, openness, unambiguous keys, testability) | Keys are namespaced by area (`nav.`, `popover.`, `general.`), placeholders are validated, XAML and C# key usage is audited by tests, and partial translations can never blank the UI. |

## Layout

```
Sukun.Core/Localization/
├─ strings.en.json      # reference catalog: UI + labels + status text
├─ strings.<code>.json  # one per language (embedded resources)
├─ strings.en.json content keys (exercise.*, fact.*) are optional; source text lives in code
└─ Localizer.cs         # languages, catalogs, fallback, formatting, RTL metadata

Sukun.App/Localization/
├─ TrExtension.cs       # {loc:Tr key} → live binding, updates on language change
└─ LocalizationService  # apply language: catalog, fonts, FlowDirection, all open windows
```

User-supplied catalogs may override or extend the built-ins by placing
`strings.<code>.json` in `%LOCALAPPDATA%\Sukun\locales`. This is the intended route for community
translations: the embedded file stays authoritative, and a newer pack can be dropped in without
rebuilding the app.

## Runtime behaviour

- The chosen code is persisted as `AppLanguage` (`"system"` follows the Windows UI language).
- Changing language immediately raises `Localizer.PropertyChanged("Item[]")`; every XAML `{loc:Tr}`
  binding re-resolves, and `AppHost.SetLanguage` refreshes view-model text in place.
- `LocalizationService.Apply` swaps the `Font.UI`/`Font.Display` resources (Arabic uses Segoe UI,
  Urdu prefers Urdu Typesetting/Nirmala UI), sets each window's `FlowDirection`, and a class handler
  applies the same to windows opened later.
- Numbers, percentages, and day names use the active culture (`Loc.Culture`); charts use the active
  UI font so Arabic/Urdu labels render.
- The fallback chain is: active catalog → English catalog → the key itself. `ContentText.TOr` adds a
  source-text fallback for long-form content, so an untranslated exercise still reads in English
  rather than showing a key.

## Coverage

| Surface | en | bs | de | sl | mk | sq | ar | ur | tr | fr |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Interface, settings, onboarding, dialogs | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ |
| Status/domain labels, prayer names, alerts | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ |
| Exercise names/instructions/phases, health facts | ✅ | ✅ | fallback | fallback | fallback | fallback | fallback | fallback | fallback | fallback |
| Coach prose (deterministic answers) | ✅ | ✅ | fallback | fallback | fallback | fallback | fallback | fallback | fallback | fallback |
| Dhikr meanings | ✅ | ✅ | ✅ | — | — | — | ✅ (Arabic only) | — | ✅ | ✅ |

Long-form clinical content and coach prose are translated through **content packs** (`exercise.<id>.*`,
`fact.<id>.*` keys in a language catalog). Bosnian ships a complete pack, including a Bosnian
adaptation that uses local Islamic vocabulary (namaz, abdest, ikindija, akšam, džemat, takvim). Other
languages fall back to English for that content until a verified pack is contributed; the interface
itself is fully translated.

## Bosnian cultural choices

- Salah is always **namaz**, never *molitva*.
- Prayer names: Fajr, Podne (Dhuhr), Ikindija (Asr), Akšam (Maghrib), Jacija (Isha); sunrise is
  *izlazak sunca*.
- Wudu → **abdest**, dhikr → **zikr**, timetable → **takvim**, congregation → **džemat**.
- Tone avoids guilt and urgency; "Prayer First" is **Namaz prvo**, and the prayer window is **vakt**.

## Adding or extending a language

1. Copy `strings.en.json` to `strings.<code>.json` and translate the values. Never change keys.
2. Keep placeholders identical (`{0}`, `{1:P0}`, `{0:00}` …); the test suite compares them.
3. Register the language in `AppLanguages.All` with native name, English name, direction, and fonts.
4. Optional: add `exercise.*` and `fact.*` content keys for a full content pack.
5. Run `dotnet run --project tests/Sukun.Tests`; then `Sukun.exe --uitest` for screenshots.

## Testing

- `LocalizationTests` verifies every language covers every key, placeholders match English, Arabic/
  Urdu are marked RTL, and every key used in XAML or `Loc.T(...)` exists.
- `Sukun.exe --uitest` adds language-switch steps: Bosnian (LTR), Arabic (RTL), Urdu (RTL), German
  (persistence), and English restore, with screenshots in `docs/uitest`.
