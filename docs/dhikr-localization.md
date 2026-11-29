# Dhikr language policy

## Rule

**Dhikr follows the app language. There is no separate Dhikr language picker.**

- **Arabic UI**: show the Arabic script only. No transliteration, no translation, no English
  instruction.
- **Every other app language**: show the Arabic original, its transliteration for readers who do not
  read Arabic script, and the meaning in the current app language.
- The Arabic text is never machine-translated or replaced. The transliteration/meaning are aids; the
  Arabic remains the recited form.

This follows the app-wide single-source-of-truth language model (`AppLanguages`) and avoids a second,
partial language selector that could disagree with the interface.

## Implementation

- `DhikrItem.Translations` is keyed by the same language codes as `AppLanguages` (`en`, `bs`, `de`,
  `sl`, `mk`, `sq`, `ar`, `ur`, `tr`, `fr`).
- `DhikrExtraTranslations` supplies Slovenian, Macedonian, Albanian and Urdu meanings; English,
  Bosnian, German, Turkish and French remain in the curated item data.
- `DhikrPresentation` is the single presentation policy: `ShowTransliteration`, `ShowMeaning` and
  `ShowGuidance` return false only for `ar`.
- `OverlayViewModel` reads `Loc.Current.Code`; the overlay hides the transliteration, meaning and
  breath-guidance blocks for Arabic.
- The old `DhikrLanguage` preference and combo box were removed. Older state files still load; the
  unknown JSON property is ignored.

## Why

- Arabic script is the canonical ritual text; transliteration is a reading aid, not a replacement.
- Showing an English transliteration to an Arabic reader adds noise and can distort pronunciation.
- Showing a meaning only in English to a Bosnian, Slovenian, Macedonian, Albanian, Urdu, Turkish or
  French reader contradicts the app's localization promise.
- One language source prevents the "interface in German, Dhikr in English" inconsistency.

Tests assert that every non-Arabic app language has a meaning, and that all four presentation flags
are false for Arabic while true for Bosnian/Urdu.
