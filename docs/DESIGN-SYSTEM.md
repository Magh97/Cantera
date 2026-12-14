# Design system — Cantera

The visual law. Derived from the artifacts the product actually handles — the expediente, the stamp, the scorecard, the classified ad with tear-off tabs — and not from a menu of interface trends.

**Related:** [`UI.md`](UI.md) · [`agent-docs/DESIGN.md`](agent-docs/DESIGN.md)

---

## 0 · Domain archaeology and materials (arqueología)

A recruitment process leaves paper behind even when it runs in software. The design is built from those objects, because they carry the meaning the screen has to reproduce.

| Artifact | What it contributes |
| :--- | :--- |
| **El expediente** — a manila folder with a tab and a folio written in the corner | The page is a sheet inside a folder, not a floating card. The folio is always visible |
| **El sello** — a rubber stamp with the date, pressed at an angle | Approval is a mark, not a green check. The stamp is the one loud element |
| **La hoja de evaluación** — ruled lines, five boxes per competency, a signature at the bottom | Scoring is a grid of dots on ruled paper, not a slider |
| **El anuncio clasificado** — a bordered box with tear-off tabs carrying the phone number | Publication per channel is a tear-off strip: each channel is a tab you detach and file |
| **El tablero de candidatos** — index cards pinned in columns | The pipeline is cards in columns, with a visible edge, not rounded bubbles |
| **La máquina de escribir** — the folio and the date in monospace | Numbers and dates are monospaced, tabular, aligned |
| **La carpeta de contratación** — a checklist stapled to the inside cover | Documents are a checklist with a box per type, ticked or empty |

The material is **paper and ink**. Not glass, not neon, not a dashboard of glowing gauges.

## 1 · Design manifesto (manifiesto)

1. **The screen is a document, not a canvas.** Every area has a header with a folio, a state and an owner. If a screen cannot name its folio, the screen is decoration.
2. **One loud element per screen.** The stamp is red, the rest is ink on paper. When everything is highlighted, the approval stops meaning anything.
3. **Numbers are typed, not styled.** Folios, dates, counts and money use tabular monospace. They align because they are compared, not admired.
4. **State is a mark, never a colour alone.** Every status has a word, a shape and a colour, in that order.
5. **The empty state is a sheet of paper with a handwritten instruction.** It says what will appear and what to do. It never reports zero.
6. **No motion that pretends.** Animation exists for one reason: to show that something irreversible happened. A stamp presses; a list does not bounce.
7. **Density is a feature.** A recruiter compares twenty candidates at once. The layout is a form, not a landing page.

## 2 · Colour palette (paleta)

| Token | Value | Use |
| :--- | :--- | :--- |
| `--paper` | `#F4F1EA` | Application background. Bone, never pure white |
| `--surface` | `#FFFDF8` | Sheet and card background |
| `--ink` | `#16202B` | Body text, rules at full strength, primary text on paper |
| `--ink-muted` | `#5A6673` | Secondary text, metadata, placeholder |
| `--ink-faint` | `#8C949E` | Disabled text, timestamps on hover only |
| `--rule` | `#D9D2C3` | 1 px rules, table separators, form underlines |
| `--rule-strong` | `#B9AE99` | Section rules, input borders |
| `--manila` | `#C9A66B` | Folder tab, active area marker, document headers |
| `--manila-soft` | `#EADFC6` | Selected row, hovered card |
| `--folio` | `#24456E` | Links, focus, the folio number, primary action |
| `--folio-deep` | `#16304F` | Pressed state of the primary action |
| `--stamp` | `#B3261E` | The stamp: rejection, knockout, tampered contract, destructive |
| `--approve` | `#1F6F5C` | Approved, hired, verified |
| `--warn` | `#9A5515` | Overdue, red flag, expiring licence |
| `--info` | `#4A5A6A` | Neutral status, paused, informational |

Rules: the accent is `--folio` and it is used for exactly three things — links, focus and the primary action. `--stamp` is never decorative. There is no gradient token, and the vocabulary is closed: a new colour requires an ADR.

Contrast, measured: `--ink` on `--paper` 13.8:1; `--ink-muted` on `--paper` 4.9:1; `--folio` on `--surface` 8.6:1; white on `--stamp` 5.9:1. Every pair used for text meets AA.

## 3 · Typography as architecture (tipografía)

| Role | Family | Size / line | Weight | Case |
| :--- | :--- | :--- | :--- | :--- |
| Screen title | IBM Plex Serif | 28 / 34 | 600 | Sentence |
| Section title | IBM Plex Sans | 20 / 26 | 600 | Sentence |
| Body | IBM Plex Sans | 15 / 23 | 400 | Sentence |
| Table body | IBM Plex Sans | 14 / 20 | 400 | Sentence |
| Metadata | IBM Plex Sans | 12 / 16 | 500 | Sentence |
| Folio, date, money | IBM Plex Mono | 13 / 18 | 500 | Uppercase for folio prefixes |
| Button | IBM Plex Sans | 14 / 20 | 600 | Sentence |

**Why Plex and not Inter.** IBM Plex was drawn for technical documentation: its forms carry the geometry of a form and the warmth of a printed manual. It has a real monospace sibling, so the folio and the body are the same family, not a pasted second voice. Inter is the default of every generated interface, and it would erase the one signal that this is a document system.

**Numerals.** All figures use tabular numerals (`font-variant-numeric: tabular-nums`), because a column of salaries that does not align is a column nobody scans.

**Scale.** Seven sizes only: 12, 13, 14, 15, 20, 28, 40. A new size is a new decision, not a style. No text below 12 px, ever.

## 4 · Spacing system (spacing)

Base 4 px, with one deliberate exception.

| Token | Value | Use |
| :--- | :--- | :--- |
| `--s1` | 4 px | Icon to label, chip padding vertical |
| `--s2` | 8 px | Related fields, table cell vertical |
| `--s3` | 12 px | Form rows |
| `--s4` | 16 px | Card padding on mobile, list gaps |
| `--s6` | 24 px | Card padding, section inner |
| `--s8` | 32 px | Document margin on mobile |
| `--s12` | 48 px | Document margin on desktop, section separation |
| `--s16` | 64 px | Only between major regions in a report |

The **document margin** is the exception that makes the system: 32 px on narrow screens and 48 px on wide ones, echoing a printed sheet. Content never touches the viewport edge, because paper does not.

## 5 · Borders, radii and textures (bordes)

| Token | Value | Use |
| :--- | :--- | :--- |
| `--b-rule` | 1 px solid `--rule` | Table separators, section breaks |
| `--b-field` | 1 px solid `--rule-strong` | Inputs, unfocused |
| `--b-focus` | 2 px solid `--folio` with 2 px offset | Focus ring, always visible |
| `--r-sheet` | 2 px | Sheets and cards. Paper has a corner, not a pill |
| `--r-tab` | 6 px 6 px 0 0 | Folder tab and channel tab only |
| `--r-zero` | 0 | Tables, status chips, buttons |

Textures: one, optional, and only on the login sheet — a 2% ink speckle that reads as paper grain at 100% zoom and disappears at a distance. No noise on working screens.

## 6 · Shadows, depth and glows (sombras)

There is one light source and it is above the desk.

| Token | Value | Use |
| :--- | :--- | :--- |
| `--e-sheet` | `0 1px 0 var(--rule)` | A sheet resting on the desk |
| `--e-lift` | `0 2px 0 var(--rule), 0 8px 24px rgb(22 32 43 / 0.06)` | Modal, drawer, dragged card |
| `--e-stamp` | `inset 0 -2px 0 rgb(0 0 0 / 0.12)` | The stamp's pressed edge |

No inner glow, no coloured shadow, no neumorphism. Depth exists to separate a sheet from the desk, and nothing else.

## 7 · Motion, animation and physics (motion)

| Token | Duration | Easing | Use |
| :--- | :--- | :--- | :--- |
| `--m-instant` | 0 ms | — | Focus, hover, selection |
| `--m-state` | 120 ms | `cubic-bezier(0.2, 0, 0, 1)` | Chip change, row highlight, disclosure |
| `--m-panel` | 200 ms | `cubic-bezier(0.2, 0, 0, 1)` | Drawer and modal, translate plus fade |
| `--m-stamp` | 320 ms | `cubic-bezier(0.34, 1.2, 0.64, 1)` | The approval stamp: scale 1.06, settle to 1, edge shadow appears |

Only `opacity` and `transform` are animated. Never `transition: all`. Under `prefers-reduced-motion`, `--m-stamp` becomes a 0 ms opacity change and nothing else moves.

## 8 · Navigation and layout (navegación)

```
+--------+------------------------------------------------------+
| rail   | top bar: tenant · search · user                      |
| 240 px +------------------------------------------------------+
| 01 Inicio                                                   |
| 02 Solicitudes   |  sheet: max 1200 px, margin 48 px          |
| 03 Vacantes      |  +---------------------+  +-------------+  |
| 04 Candidatos    |  | main column         |  | ficha 320px |  |
| 05 Catálogos     |  | tables, forms       |  | estado,     |  |
|                  |  |                     |  | folio,      |  |
|                  |  |                     |  | historial   |  |
+--------+---------+--+---------------------+--+-------------+--+
```

- The rail is numbered like a table of contents. The number is the folio prefix of the area.
- A detail screen is two columns: main content and a 320 px **ficha** (status, folio, owner, dates, next action). The ficha is what a folder tab is in paper.
- On narrow screens the rail becomes a fixed bottom tab bar with four daily destinations (Inicio, Solicitudes, Vacantes, Candidatos) and a **Más** sheet. The sheet is the area index and the account menu; the bar keeps the current area visible and the sheet does not cover it. The ficha moves below the main content.
- Tables are full width inside the sheet, with the first column frozen on horizontal scroll.
- Under 760 px a table that lists records becomes a card list: the header row disappears and each cell prints its column name in mono uppercase before the value. A table that is a matrix — a comparison read down its columns — keeps the grid and scrolls inside its own viewport, with a printed line saying it moves; the viewport is focusable so the keyboard reaches the overflow.

## 9 · Base components (componentes)

| Component | States | Notes |
| :--- | :--- | :--- |
| `Button` | default · hover · active · focus · disabled · loading | Square corners, 1 px border, label only. Loading keeps the label and disables, with a 320 ms progress bar under it |
| `StampChip` | pending · approved · rejected · hired · paused · overdue | A 1 px border, 2 px radius, uppercase 11 px mono label. The approved chip is green with a double border, like a stamp pressed twice |
| `Field` | default · focus · invalid · disabled · read-only | Label above, help below, error replaces help. Never a placeholder as label |
| `Sheet` | — | `--paper` background, `--surface` inner, 1 px rule |
| `Table` | default · hover row · selected · empty · narrow (cards) · matrix (scroll) | Header in mono uppercase 11 px; zebra absent, rules only |
| `MobileTabBar` | default · active · more open | Four daily destinations plus Más; 58 px + safe area; active = 3 px ink rule, printed folio and semibold label; 44 px targets |
| `MoreSheet` | closed · open · current area | Bottom sheet above the bar; groups operation, catalogs, administration and account; the current row says Actual; Escape closes and focus returns to the opener |
| `StageCard` | default · dragging · overdue · red flag | 1 px border, left edge 3 px in the stage colour, folio in mono |
| `ScoreDots` | empty · 1–5 · read-only | Five 10 px squares, filled left to right. Keyboard: arrow keys |
| `Checklist` | pending · present · optional · rejected file | A printed checkbox, not a toggle |
| `Timeline` | — | Vertical rule with 6 px square markers, not circles |
| `Diff` | — | Two columns, removed in `--stamp` at 40% background, added in `--approve` at 15% |
| `OrgNode` | default · selected · vacant · has-reports · collapsed with hidden count | 1 px `--rule-strong` border, 3 px left edge in `--manila` when selected, title in body size and holder in mono; a collapsed node carries the hidden count in `--ink-muted` mono; edges are 1 px `--rule-strong` straight lines, never curved |
| `Empty` | — | A sheet with one sentence of instruction and one action |
| `Toast` | info · success · error | Bottom right, 1 px border, no shadow beyond `--e-lift` |

Every interactive component is reachable by keyboard, has a visible focus ring and a name a screen reader can read.

## 11 · Explicit prohibitions (prohibiciones)

| Prohibited | Because |
| :--- | :--- |
| Gradients of any kind | Paper and ink do not gradient. The purple-to-blue gradient is the signature of generated UI |
| Purple, violet or indigo as an accent | Not in the vocabulary; the accent is `--folio` |
| Glassmorphism, blur, translucent panels | The material is paper |
| `border-radius` above 8 px, except the folder tab | A pill button reads as a consumer app |
| Emoji as icons | A system font is not an icon language |
| Drop shadows on cards | A sheet rests, it does not float |
| Spinner animations | Loading is a skeleton shaped like the content |
| Animated number counters | The number is the point, not the transition |
| "No hay datos", "Algo salió mal", "Oops" | Every empty and error state names the object and the next step |
| Confirmation dialogs that only say "¿Estás seguro?" | Name what will change and what will not |
| All-caps body text | Uppercase is reserved for the folio prefix and table headers |
| A marketing hero on any internal screen | This is a form, not a landing page |
| Decorative illustrations of people | The product has real people; drawn ones add noise |
| Colour as the only carrier of state | Every state has a word and a shape |

## 12 · References and moodboard (referencia)

| Reference | What is taken |
| :--- | :--- |
| Mexican expediente and folio practice | The tab, the consecutive folio, the sheet margin |
| Rubber stamps on official documents | The one loud mark, the date inside the mark |
| Swiss forms and railway timetables | Tabular numerals, rules, density without decoration |
| IBM Plex specimen book | The family's own proportions and its technical voice |
| Newspaper classifieds with tear-off tabs | The per-channel publication strip |
| Library index cards | Card edge, stage column, folio in the corner |

Explicitly not referenced: SaaS dashboards, crypto products, "AI assistant" chat interfaces.

## 13 · Technical notes for implementation (notas técnicas)

```css
:root {
  --paper:#F4F1EA; --surface:#FFFDF8; --ink:#16202B; --ink-muted:#5A6673;
  --ink-faint:#8C949E; --rule:#D9D2C3; --rule-strong:#B9AE99;
  --manila:#C9A66B; --manila-soft:#EADFC6; --folio:#24456E; --folio-deep:#16304F;
  --stamp:#B3261E; --approve:#1F6F5C; --warn:#9A5515; --info:#4A5A6A;
  --s1:4px; --s2:8px; --s3:12px; --s4:16px; --s6:24px; --s8:32px; --s12:48px; --s16:64px;
  --r-sheet:2px; --r-tab:6px 6px 0 0;
  --m-state:120ms; --m-panel:200ms; --m-stamp:320ms;
  --ease:cubic-bezier(0.2,0,0,1);
}
```

- Tokens live in one CSS file and one Tailwind theme mapping; components never hardcode a hex value.
- Icons are an inline SVG sprite of 24 glyphs, 1.5 px stroke, square joins. No icon font, no icon package.
- Fonts are self-hosted, subset to Latin plus the accented characters used: three files (Sans, Serif, Mono).
- The spreadsheet-style tables use `font-variant-numeric: tabular-nums` and a fixed row height of 40 px.
- `prefers-color-scheme: dark` is not implemented in v1.0. A half-done dark mode is worse than none.

## 14 · Sound and audio (sonido)

None. The product makes no sound, plays no notification chime and has no audio feedback. A recruiter works in an open office and a telephone call; a sound is an interruption they did not ask for. This is a declared absence, not an omission.

## 15 · Lighting (iluminación)

Flat. One implied light source, directly above the desk, used only to justify `--e-sheet` and `--e-lift`. There is no glow, no rim light, no coloured ambient light, and no highlight that suggests a material other than paper and ink.

## 16 · Tempo system (tempo)

| Tempo | Duration | Applied to |
| :--- | :--- | :--- |
| Instant | 0 ms | Hover, focus, selection, typing |
| Confirm | 120 ms | A state that the user caused and expects |
| Deliberate | 320 ms | An irreversible action: approval stamp, contract registration, termination |
| Settle | 600 ms | A toast leaving, a completed checklist row |

The tempo is a hierarchy of consequence, not of taste: the more irreversible the action, the slower the acknowledgement, so the user can see that it happened.

## 17 · Cursor (cursor)

| Context | Cursor |
| :--- | :--- |
| Default | System arrow. No custom cursor image |
| Interactive element | `pointer` |
| Text and data cells | `text` on selectable data, `default` on chrome |
| Dragging a stage card | `grabbing` |
| Disabled control | `not-allowed` |

No custom cursor art. A drawn cursor is a costume, and the system is already dressed.

## 18 · Accessibility — non-negotiable floor (accesibilidad)

| Requirement | Implementation |
| :--- | :--- |
| Contrast | AA minimum for text, 3:1 for UI boundaries; every pair documented |
| Keyboard | Every action reachable; the full request-to-contract flow completes without a pointer (NFR-7.2) |
| Focus | 2 px `--folio` ring with 2 px offset, never `outline: none` without a replacement |
| Targets | 44 × 44 px minimum for pointer targets, 24 px exempt for dense table actions with a keyboard equivalent |
| Forms | Label associated, error linked with `aria-describedby`, `aria-invalid` set |
| Status | `role="status"` for toasts, `aria-live="polite"` for asynchronous counts |
| Tables | `scope` on headers, caption on every data table |
| Motion | `prefers-reduced-motion` honoured everywhere |
| Language | `lang="es-MX"` on the document, `lang` switched for any English fragment |
| Zoom | Usable at 200% without horizontal scroll on the main content |
| Graph views | Never the only representation: the table mode carries the same data in text, and the graph is operable with arrow keys and announced as a tree |

## 19 · Degradation modes (degradación)

| Condition | Behaviour |
| :--- | :--- |
| No JavaScript after load | The shell renders a sheet that says the interface needs JavaScript and offers the last printed report link. No blank page |
| API unreachable | Every screen shows the last successfully loaded data greyed with a banner "Sin conexión con el servidor desde las HH:MM", and disables writes |
| SMTP down | Notifications show as pending in the log; nothing in the UI claims they were sent |
| Storage unreachable | Uploads fail with a specific message; the CV or contract is not lost from the form, which keeps the file selected |
| Print | A print stylesheet renders the offer letter, the document checklist and the pipeline as a ruled sheet with the folio in the header |
| Slow network | Skeleton first, data second, never a blank screen longer than 300 ms |

## 20 · Performance budget (performance)

| Item | Budget |
| :--- | :--- |
| Initial JS, gzipped | ≤ 180 KB |
| CSS, gzipped | ≤ 30 KB |
| Fonts | 3 files, ≤ 120 KB total, `font-display: swap`, preloaded |
| LCP on the install LAN | ≤ 1.5 s (NFR-1.6) |
| Interaction to next paint | ≤ 200 ms on a 4-year-old laptop |
| Icons | One SVG sprite, no per-icon request |
| Images | None in the working interface; the logo is an SVG under 8 KB |

## 21 · Voice and microcopy (voz)

The interface speaks as a colleague who has the file in front of them: specific, calm, never congratulatory.

| Do | Do not |
| :--- | :--- |
| "Faltan dos documentos obligatorios: constancia fiscal y título." | "No se puede continuar." |
| "La solicitud espera la decisión de Dirección desde el 12 de noviembre." | "Pendiente." |
| "El CV llegó dos veces. Se conservó un solo archivo." | "Duplicado." |
| "No hay vacantes abiertas. Crea una desde una solicitud aprobada." | "Sin datos." |
| "La oferta venció el 18 de noviembre. Puedes extenderla de nuevo." | "Oferta inválida." |

Rules: no exclamation marks, no "¡Listo!", no "Oops", no jargon the recruiter would not use. Buttons say the verb and the object ("Registrar contrato", not "Aceptar"). Dates are absolute on documents and relative only in lists, with the absolute date on hover. The internal UI addresses the user as **tú**; anything the candidate reads is written in **usted**, because it is a formal communication from the company.

## 22 · Delivery and artifacts (entrega)

| Artifact | Content |
| :--- | :--- |
| `web/src/styles/tokens.css` | The custom properties above, the only source of colour and spacing |
| `tailwind.config.ts` | Theme mapping to the same tokens; no raw hex in components |
| `web/src/components/` | The twelve base components, each with its states and an accessibility note |
| `web/src/icons/sprite.svg` | 24 glyphs, 1.5 px stroke |
| `docs/DESIGN-SYSTEM.md` | This document; the audit anchor set lives in its section titles |
| `docs/prohibitions.lint.json` | The machine-checked subset of section 11: gradients, emoji icons, spinner classes, generic empty copy |
| Review checklist | Contrast pairs measured, keyboard walkthrough recorded, axe run green |

The design system is done when the audit passes and when a screen built from it cannot be mistaken for a component library default.
