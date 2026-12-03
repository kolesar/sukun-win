# HUD design: ambient token and expanded card

Sukun uses a two-state HUD instead of a permanently large notification card:

- **Ambient token** — a 64 px icon with the essential label (prayer time or body region).
- **Expanded card** — the full guidance and actions, opened by clicking the token.
- **Urgent/actionable state** — the expanded card remains the place for explicit actions.

The token is deliberately not a dismiss action. Closing or dismissing the reminder is only
available in the expanded card, so a reminder cannot be lost just because it was moved out of
the way.

## Interaction contract

| Action | Result |
|---|---|
| Click the ambient token | Expands the card |
| Click the collapse chevron | Returns to the ambient token |
| Click outside / change focus | No implicit dismissal |
| `Mark as prayed` / `Start stretch` | Performs the primary action |
| `Remind me in 15 min` / `Dismiss reminder` | Explicit secondary actions, expanded state only |
| Reduced motion | State changes without slide/fade animation |

The compact token carries the full accessible name (prayer name + time, or exercise region +
title), and the expanded card keeps the existing keyboard and screen-reader labels.

## Visual rules

- 64 px token, large glyph, high-contrast accent border.
- Prayer: warm crescent and start time.
- Stretch: mint meditating figure and a short body-region label.
- No badge count, no red alarm color, no duplicate headline.
- Cards remain 430 px wide and preserve the existing content hierarchy.

## Research basis

- Calm technology: information should move between the periphery and the center of attention
  instead of repeatedly demanding the center.
  [Ambient notification research](https://history.siggraph.org/learning/komorebi-mediated-ambient-notifications-for-calm-technology/)
- Progressive disclosure: keep the persistent summary small and reveal detail on demand.
  [Progressive disclosure pattern](https://github.com/Deibler/universal-design-principles/blob/main/plugins/cognition-and-learnability-principles/skills/progressive-disclosure-defaults-and-tucking/SKILL.md)
- Adaptive urgency: low-urgency information stays peripheral; urgent information escalates toward
  the center. [Adaptive notification design](https://www.computer.org/csdl/journal/tg/2026/05/11458051/2fhuvSIdkm4)
- Target size: important controls should remain comfortably clickable; the compact token is the
  largest target in the collapsed state and expands to the full card on contact.
  [W3C target-size discussion](https://www.w3.org/WAI/GL/mobile-a11y-tf/wiki/index.php?title=Proposed_SC_Target_Size&diff=next&oldid=3544)

## Screenshots

- `docs/uitest/23-hud-stretch-preview.png`
- `docs/uitest/24-hud-stretch-collapsed.png`
- `docs/uitest/27-hud-prayer-preview.png`
- `docs/uitest/28-hud-prayer-collapsed.png`
