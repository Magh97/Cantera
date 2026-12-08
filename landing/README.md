# Cantera landing

A standalone React 19 + TypeScript + Vite marketing site for Cantera. It has no CMS and no
backend: the demo form posts to `VITE_DEMO_ENDPOINT` when it is set and simulates success when it
is not, and says so on screen.

```bash
cd landing
npm install
npm run dev      # http://localhost:5174
npm run build    # type-check and bundle to dist/
npm run preview  # serve dist/ on http://localhost:4174
```

## What is deliberate in this v1

- **Bilingual ES / EN in place**, remembered in `localStorage`, no reload. The document `lang`
  and the meta description follow the language. Copy lives in `src/i18n/copy.ts`; a missing
  translation is a compile error.
- **Decorative mocks are `aria-hidden`** and their labels are translated, so switching language
  never leaves half a screen in Spanish and a screen reader is not flooded with fake data.
- **No external assets**: fonts are self-hosted (`@fontsource` IBM Plex, same family as the
  product) and the hero is a CSS quarry texture, not a hotlinked stock photo.
- **Accessible by default**: AA contrast tokens, a real mobile menu, a disclosure FAQ that hides
  closed answers from the accessibility tree, and a form with inline errors linked through
  `aria-describedby` / `aria-invalid` and focus moved to the first invalid field.

## Brand

The chosen mark is **direction C**, the mirrored quarry step. Sources:

- `public/favicon.svg` — the C mark on a paper tile.
- `public/brand/mark-c.svg` and `mark-c-inverted.svg` — the mark, in ink and in white.
- `public/brand/lockup-c.svg` — the horizontal lockup.
- `public/brand/app-icon-c.svg` and `public/brand/export/` — the app icon at 1024/512/256/128/32/16.

The three explored directions (A ramp, B step, C mirrored step) stay in `public/brand/` for
reference, and `npm run dev` serves a comparison page at `/brand`.

## Honest placeholders (replace before launch)

The page says what is not real yet instead of inventing it:

- **Client logos**: six labelled "Logo de cliente (pendiente)" slots in the trust bar.
- **Testimonials**: three cards marked "Ejemplo" plus a visible note.
- **Pricing**: "A consultar" / "A medida", no invented figures.
- **Legal**: real `#privacidad`, `#terminos` and `#transparencia` sections that state the text is
  in preparation. They are anchors, not dead links to `#demo`.
- **OG image**: still missing; add a 1200×630 asset and `og:image` in `index.html`.

## Configure the demo endpoint

Create `landing/.env.local`:

```bash
VITE_DEMO_ENDPOINT=https://example.com/api/demo
```

Without it, the form validates and shows a success message with a "demo mode" note.

## Not included yet

Analytics, a CRM integration, a real OG image, and the final legal text. These are content or
backend tasks, not layout.
