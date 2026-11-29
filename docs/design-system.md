# Design system, color, and UX rationale

This document records the research behind the Windows design refresh and the concrete tokens and
behaviours that follow from it. It is a working reference: if a visual decision is not traceable to a
principle here, it should be challenged.

## Scope and method

1. Audited every palette, style, window, and page in the Windows app for color contrast, typography,
   focus, target size, motion, theme switching, and information hierarchy.
2. Compared the audit against **Windows 11 / Fluent 2** guidance, **WCAG 2.2**, and published
   human-factors research on attention and light/dark polarity.
3. Changed the design system first (tokens and primitives), then the surfaces that use it.
4. Added automated contrast/token tests and UI screenshots so the decisions cannot silently regress.

## Sources

- Windows 11 design principles — effortless, calm, personal, familiar, complete + coherent:
  <https://learn.microsoft.com/en-us/windows/apps/design/design-principles>
- Color in Windows — a calming foundation; accent used sparingly; contrast, ambient lighting, and
  color-vision deficiency guidance: <https://learn.microsoft.com/en-us/windows/apps/design/signature-experiences/color>
- Typography in Windows — Segoe UI Variable, the Windows type ramp, 12 px regular / 14 px semibold
  minimums, sentence case, and 50–60 characters per line:
  <https://learn.microsoft.com/en-us/windows/apps/design/signature-experiences/typography>
- Elevation and layering — base vs content layer, 1 px contour, elevation values, shadows only where
  they clarify depth: <https://learn.microsoft.com/en-us/windows/apps/design/signature-experiences/layering>
- Motion in Windows — reactive/direct/context-appropriate motion, durations and easing:
  <https://learn.microsoft.com/en-us/windows/apps/design/signature-experiences/motion>
- Fluent 2 accessibility — 4.5:1 for standard text, 3:1 for large text:
  <https://fluent2.microsoft.design/accessibility>
- WCAG 2.2 SC 2.4.13 Focus Appearance — 2 px perimeter and 3:1 change of contrast:
  <https://www.w3.org/WAI/WCAG22/Understanding/focus-appearance.html>
- WCAG 2.2 SC 2.5.8 Target Size (Minimum) — 24 × 24 CSS px:
  <https://www.w3.org/WAI/WCAG22/Understanding/target-size-minimum.html>
- WCAG 2.2 SC 1.4.11 Non-text Contrast — 3:1 for control boundaries and focus indicators:
  <https://www.w3.org/WAI/WCAG22/Understanding/non-text-contrast.html>
- NN/g, *Dark Mode vs. Light Mode: Which Is Better?* — light mode generally gives better visual
  performance for normal/corrected vision, especially at small sizes; dark mode can help with glare
  and some low-vision conditions:
  <https://www.nngroup.com/articles/dark-mode/>
- Weiser & Brown, *The Coming Age of Calm Technology* — technology should move between the center
  and the periphery of attention and inform without overburdening:
  <https://calmtech.com/papers/coming-age-calm-technology.html>
- NN/g, *Proximity Principle in Visual Design* — spacing communicates grouping and chunking:
  <https://www.nngroup.com/articles/gestalt-proximity/>
- Microsoft Inclusive Design, *Respecting Focus*:
  <https://inclusive.microsoft.design/tools-and-activities/RespectingFocus.pdf>

## Audit findings and changes

| Finding | Why it matters | Change |
| --- | --- | --- |
| Light-mode tertiary text was **4.02:1** on the page background and white text on the light accent gradient was **2.96:1**. | Fails WCAG AA 4.5:1 for the 11.5 px captions and primary buttons. | Retuned light palette; tertiary is now **5.09:1** on background, on-accent is **6.37:1**; gradient endpoints both pass. |
| Input borders were decorative-only (`#DFDACD` ≈ 1.4:1 on white). | WCAG 1.4.11 requires 3:1 when a border is the only thing identifying a control. | Added semantic `ControlBorder` (`#8A8478` light / `#63766F` dark) — **3.7:1 / 3.9:1** on the input fill. |
| Every custom control set `FocusVisualStyle="{x:Null}"`. | Keyboard users had no visible focus; fails 2.4.7 and 2.4.13. | Added a two-layer **2 px focus ring** with a 1 px offset and **6.7:1 / 13.4:1** contrast against the page. TextBox gets an inner + outer focus ring. |
| Text as small as **9.5–11.5 px** (chart labels, eyebrows, captions, app version, tips). | Windows sets 12 px regular as the floor; smaller text is illegible for many users and in many scripts. | Adopted the Windows type ramp; chart labels are 12 px, captions/eyebrows 12 px, body 14/20, and the 10 px version label was removed from the sidebar. |
| Hover and press were implemented by lowering the whole button opacity. | Opacity fades the text as well as the surface and can drop below contrast in the pressed state. | Replaced with a **translucent state layer** (hover `#14FFFFFF` dark / `#0A000000` light, pressed stronger) so text keeps its contrast. |
| Primary/secondary/input corners were 9–14 px. | Windows 11 geometry uses 4 px controls and 8 px containers; over-rounding reads as web UI, not Windows. | Standardised controls at **4 px**, cards/flyouts at **8 px**, pills at 12 px, full-screen overlay at 16 px. |
| Theme was computed once at startup; the dashboard toggle did not persist. | The app could silently disagree with Windows Settings; a restart reverted the choice. | Theme is now resolved through one service, **persisted** in `AppTheme`, and refreshed live on `UserPreferenceChanged` when set to *Follow system*. |
| No High Contrast support and no reduced-motion handling. | Accessibility settings were ignored. | Added a **High Contrast palette** (black/white/yellow/cyan) and a **Motion** policy that skips decorative transitions when Windows animations are off or High Contrast is on. |
| Long paragraphs ran ~95–100 characters per line. | Windows typography guidance recommends 50–60 characters; longer measures slow reading. | `Text.Body` is capped at 640 px; About/Onboarding prose at 600–640 px. |
| Overview had three stat cards, a chart, four quick actions, prayer, and a fact with no clear separation; quick actions used multicolour emoji. | Gestalt proximity and chunking: too many equal-weight clusters raises scanning cost. | Reworked Overview into explicit groups (state/today/schedule → weekly rhythm → quick resets → Prayer First → daily fact), with consistent 8/16 px gaps and text-first quick actions instead of multicolour emoji. |
| Native **NavigationView** affordances were missing. | Windows users expect a 3 px selection indicator and 40 px nav rows. | Nav rows are 40 px, use a 3 px accent indicator, a selection surface, and a visible keyboard focus ring. |

## Design principles

### 1. Calm by default

The product exists to reduce interruption, so the interface must practise what it preaches:

- The Tier-1 HUD remains **non-activating**; the full-screen overlay is opt-in.
- The popover is **glanceable**: one countdown, one sitting signal, one action.
- Status language is **descriptive, not scolding** (*"No breaks yet today"*, never *"You failed"*).
- Motion is short and purposeful; when Windows animations are disabled, transitions are removed.
- No badges, streaks, or red-dot pressure. Warm color is reserved for prayer; mint for interaction.

This follows Weiser & Brown's centre/periphery model: the app should be attunable without being
attended to, and easy to bring to the centre when the user chooses.

### 2. Windows 11 coherence without losing Sukun's identity

- **Two layers**: a calm base (`Background`/`Surface`) and a content layer (`Card`) with 1 px contour.
  Cards are flat; shadows are reserved for floating surfaces (HUD, popover) where depth communicates
  layering.
- **Segoe UI Variable** for UI and display, with optical sizing left to Windows. Arabic uses Segoe UI,
  Urdu prefers Urdu Typesetting/Nirmala UI.
- **4/8 px geometry** and the Windows type ramp.
- The mint accent and warm paper neutrals are intentional brand choices, but every pair is validated
  against WCAG. The accent is **not** taken from the Windows accent color: a user-chosen accent could
  fail contrast on our surfaces. A future "use Windows accent" option must re-run the contrast audit.

Mica/Acrylic are deliberately not used in this pass. WPF's custom chrome plus per-window transparency
would make contrast and performance unpredictable; the layered opaque surfaces are a faithful
Windows 11 hierarchy without that risk. This is documented as a future option, not an oversight.

### 3. Accessibility is part of the definition of done

- Text: 4.5:1; large text and essential non-text: 3:1.
- Focus: 2 px ring, 3:1 change, visible on buttons, inputs, combos, switches, checkboxes, sliders,
  nav rows, and chips.
- Targets: icon buttons 32 px, inputs/combos 36 px, nav rows 40 px, switch 44 × 24 px, all ≥ the
  24 × 24 WCAG minimum.
- High Contrast is a first-class palette, not an afterthought.
- Reduced motion is honoured, not merely documented.
- Color is never the only cue: prayer state pairs warm border with a text label; completed prayers
  add a check glyph; errors pair red with text.

### 4. Readability

- 12 px regular floor, 14/20 body, 20/28 subtitles, 28/36 page titles, 40/52 display.
- 50–60 character measure via `MaxWidth` (600–640 px at 14 px).
- Sentence case in prose; uppercase is kept only for short eyebrow labels, where it acts as a
  wayfinding cue rather than running text.

### 5. Light and dark are both first-class

Research on contrast polarity does **not** support forcing dark mode. Light mode generally produces
better visual performance for people with normal or corrected vision, especially for small text,
while dark mode can reduce glare and help some users with cataract or light sensitivity. The right
answer is therefore:

- **Follow the Windows theme by default**, live.
- Fall back to **light** if the system preference cannot be read (rather than dark).
- Offer explicit **Light**, **Dark**, and **Follow system** choices and persist them.
- Use a soft charcoal dark base (`#141816`), not pure black, to reduce halation and keep layering
  visible; use off-white (`#F4F2ED`), not pure white, for light mode to reduce glare.

## Tokens

### Surfaces and text

| Token | Light | Dark | High Contrast |
| --- | --- | --- | --- |
| Background | `#F4F2ED` | `#141816` | `#000000` |
| Surface (base layer) | `#FAF9F6` | `#191E1C` | `#000000` |
| Card (content layer) | `#FFFFFF` | `#1E2523` | `#000000` |
| Border (contour) | `#D9D4C9` | `#33403B` | `#FFFFFF` |
| Control border (3:1) | `#8A8478` | `#63766F` | `#FFFFFF` |
| Text primary | `#1B1B1B` | `#F2F5F3` | `#FFFFFF` |
| Text secondary | `#4A4A4A` | `#C2CEC8` | `#FFFFFF` |
| Text tertiary | `#5B6A63` | `#9AAEA6` | `#E6E6E6` |
| Accent | `#0B6B63` | `#5EEAD4` | `#FFFF00` |
| Accent hover | `#095C55` | `#7DF3DC` | `#FFFF66` |
| On accent | `#FFFFFF` | `#04211D` | `#000000` |
| Warm (prayer) | `#8A5A00` | `#F2C879` | `#00FFFF` |
| Danger | `#A62A1E` | `#FF9B8F` | `#FF8080` |
| Success | `#0E6B47` | `#8BEBB6` | `#00FF00` |
| Focus ring | `#0B5F58` | `#8CF0DF` | `#FFFF00` |

### Measured contrast (selected pairs)

| Pair | Light | Dark |
| --- | ---: | ---: |
| Primary text / background | 15.4:1 | 16.3:1 |
| Secondary text / background | 7.9:1 | 11.1:1 |
| Tertiary text / background | 5.1:1 | 7.7:1 |
| Tertiary text / card | 5.7:1 | 6.7:1 |
| Accent / background | 5.7:1 | 12.1:1 |
| On accent / accent | 6.4:1 | 11.4:1 |
| Control border / input fill | 3.7:1 | 3.9:1 |
| Focus ring / background | 6.7:1 | 13.4:1 |
| Accent gradient endpoints (white text) | 5.2:1 → 6.4:1 | 12.7:1 → 9.1:1 |

High Contrast is at least 8:1 for all text pairs and 21:1 for primary text.

### Type ramp

| Style | Size / line height | Weight |
| --- | --- | --- |
| Display | 40 / 52 | Semibold |
| H1 (page title) | 28 / 36 | Semibold |
| H2 (section title) | 20 / 28 | Semibold |
| Body | 14 / 20 | Regular, max 640 px measure |
| Body strong | 14 / 20 | Semibold |
| Caption / eyebrow | 12 / 16 | Regular / Semibold |
| Numeric | 44 / 52 | Light (the single expressive exception) |

### Spacing and geometry

- **8 px** between related controls, **12 px** between label and control or between cards,
  **16 px** between content areas and window edge, **20 px** card padding.
- **4 px** control radius, **8 px** card/flyout radius, **12 px** pill, **16 px** full-screen overlay.
- **1 px contour** on cards and floating surfaces. No decorative drop shadows on cards.

### State layers

| State | Light | Dark |
| --- | --- | --- |
| Hover overlay | `#0A000000` | `#14FFFFFF` |
| Pressed overlay | `#16000000` | `#24FFFFFF` |

State layers are drawn **above** the control fill but **below** the text, preserving text contrast.

### Motion

| Purpose | Duration | Easing |
| --- | ---: | --- |
| Popover fade | 110–140 ms | cubic ease-out |
| HUD fade / slide | 220 / 240 ms | cubic ease-out |
| Overlay fade | 280 ms | cubic ease-out |
| Dismiss | 150–220 ms | ease-out |

These sit inside Fluent's fast/gentle ranges (150–250 ms). `Motion.Enabled` returns false when
`SystemParameters.ClientAreaAnimation` is off or High Contrast is active; the final state is applied
immediately instead of animating.

## Theme engine behaviour

- `AppTheme` accepts `system`, `light`, `dark`; default `system`.
- On startup, the service resolves the preference and loads the matching dictionary.
- `SystemEvents.UserPreferenceChanged` (General/VisualStyle/Accessibility) and
  `SystemParameters.StaticPropertyChanged` refresh the palette when the preference is *system* or when
  High Contrast changes.
- High Contrast always wins over light/dark, including over an explicit user choice.
- The dictionary is swapped in place; because views use `DynamicResource`, every open window updates
  without reopening.
- Window title bars are re-applied to the same light/dark state; HUD/overlay/popover have no title
  bar and are skipped.
- If the registry value is missing, the app starts in **light**, not dark, matching the readability
  evidence and Windows' own default.

## Verification

- **116 unit tests**, including:
  - palette token parity across light/dark/high-contrast;
  - WCAG AA checks for 18 foreground/background pairs per palette;
  - accent gradient endpoint checks;
  - type-ramp floor (12 px);
  - focus-ring presence and no `{x:Null}` focus visuals.
- **45-step UI test**, including city search with diacritics, light/dark switch with persistence, Bosnian/Arabic/Urdu/German
  switching, RTL, and screenshots of every major surface.
- Screenshots: `docs/screenshots` and `docs/uitest`.

## Known limits and next steps

- Mica/Acrylic would require a carefully scoped window-chrome change and a contrast re-audit; not
  attempted here.
- A "use Windows accent color" option would need automatic shade generation and contrast validation
  before it can be exposed.
- APCA (the WCAG 3 candidate) was not used; WCAG 2.2 AA ratios remain the shipped contract.
- Uppercase eyebrows are a deliberate brand/wayfinding exception to Windows' sentence-case guidance;
  they are short labels, never running text.
- Long-form exercise/health content and coach prose remain English unless a content pack exists;
  the design system does not change that localization boundary.
