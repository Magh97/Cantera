# DESIGN

Token sheet. Full document: `docs/DESIGN-SYSTEM.md`. If this file disagrees with that one, that one wins and this file is stale.

## Direction
Paper and ink. Derived from the expediente, the rubber stamp, the scorecard, the classified ad with tear-off tabs. Flat, dense, no gradients.

## Colour
| Token | Value | Use |
|-------|-------|-----|
| `--paper` | `#F4F1EA` | App background |
| `--surface` | `#FFFDF8` | Sheet |
| `--ink` | `#16202B` | Text, rules |
| `--ink-muted` | `#5A6673` | Metadata |
| `--rule` | `#D9D2C3` | 1 px separators |
| `--rule-strong` | `#B9AE99` | Input border |
| `--manila` | `#C9A66B` | Folder tab, document header |
| `--folio` | `#24456E` | Link, focus, primary action |
| `--stamp` | `#B3261E` | Rejection, knockout, tampered |
| `--approve` | `#1F6F5C` | Approved, hired |
| `--warn` | `#A9601A` | Overdue, red flag |
| `--info` | `#4A5A6A` | Paused, neutral |

## Type
IBM Plex Serif 28/34 titles · Plex Sans 20/26 sections, 15/23 body, 14/20 table, 12/16 metadata · Plex Mono 13/18 folio, date, money. Tabular numerals everywhere a number is compared.

## Space
4 · 8 · 12 · 16 · 24 · 32 · 48 · 64. Document margin 32 mobile, 48 desktop.

## Shape
Radius 2 px sheets, square tables and chips, 6 px top-only for tabs. Focus ring 2 px `--folio` with 2 px offset. No shadow on cards; `0 1px 0 --rule` only.

## Motion
120 ms state, 200 ms panel, 320 ms stamp, easing `cubic-bezier(0.2,0,0,1)`. Opacity and transform only. Reduced motion: opacity only.

## Prohibited
Gradients · purple · glassmorphism · radius > 8 (except tab) · emoji icons · shadows on cards · spinners · animated counters · "no hay datos" / "algo salió mal" · all-caps body · people illustrations · colour as the only state signal.

## Voice
Spanish Mexico. "Tú" internally, "usted" to candidates. Name the object and the next step. No exclamation. Buttons are verb + object.
