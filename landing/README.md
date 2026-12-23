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

## GitHub Pages

`https://magh97.github.io/Cantera/` is published by `.github/workflows/pages.yml` on every push to
`master` that touches `landing/`. The workflow builds the Vite site with `VITE_BASE_PATH=/Cantera/`,
audits dependencies, uploads `landing/dist` with `actions/upload-pages-artifact` and deploys it with
`actions/deploy-pages`.

To reproduce the Pages build locally:

```bash
cd landing
VITE_BASE_PATH=/Cantera/ npm run build
```

In PowerShell: `$env:VITE_BASE_PATH = '/Cantera/'; npm run build; Remove-Item Env:VITE_BASE_PATH`.
Without `VITE_BASE_PATH` the build keeps `/`, which is what local preview and the Docker image use.

## Containers

The site is static, so the image is a Vite build followed by nginx; nothing else runs in it.

```bash
# From the repository root, next to the rest of the stack:
docker compose --profile landing up -d --build landing   # http://localhost:8080
docker compose --profile landing logs -f landing
docker compose --profile landing down

# Or the image alone:
docker build -t cantera-landing ./landing
docker run --rm -p 8080:8080 cantera-landing
```

- **The profile keeps `docker compose up` unchanged.** The landing is outside the product
  boundary (ADR-0001): it depends on no service and no normal `up` starts it.
- **`VITE_DEMO_ENDPOINT` is a build argument**, because Vite inlines it at build time.
  `VITE_DEMO_ENDPOINT=https://forms.example/api/demo docker compose --profile landing build landing`
  produces an image that posts; leaving it empty produces the simulated success with its note.
- **The port is yours**: `LANDING_PORT=8090 docker compose --profile landing up -d landing`.
- **nginx runs unprivileged** (uid 101, port 8080) and serves `/healthz` for the healthcheck.
  Fingerprinted files under `/assets/` are cached for a year; `index.html` is not cached.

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

The mark is **direction C**, the mirrored quarry step. Sources:

- `public/favicon.svg` — the C mark on a paper tile; `favicon-16/32/48.png` are the raster fallbacks and `apple-touch-icon.png` the 180 px touch icon.
- `public/brand/mark-c.svg` and `mark-c-inverted.svg` — the mark, in ink and in white.
- `public/brand/mark-c-small.svg` — a thicker-bar variant for the 16 px favicon.
- `public/brand/lockup-c.svg` — the horizontal lockup.
- `public/brand/app-icon-c.svg` and `public/brand/export/` — the app icon at 1024/512/256/128/32/16.
- `public/og.png` — the 1200×630 social card, rendered from the real IBM Plex at `/og`.
- `public/og-en.png` — the English card, rendered from `/og/en`.

`npm run dev` serves the brand page at `/brand` and the OG source at `/og` (`/og/en` in English).

## Product screenshots

`public/product/` holds real captures of the running app at 1440×900 (2×), used in the
"See it from the inside" section: `embudo.png`, `candidato.png`, `tiempos.png`,
`aprobacion.png` and `colocaciones.png`. Also kept for other uses: `aprobaciones.png`,
`vacante.png`, `vacantes.png`, `busqueda.png` and `entrevistas.png`. They show the Spanish
interface, the demo tenant (Acme) and realistic demo names; no customer data is shown. The
approval shot is a pending replacement with a fixed approver, and the placements belong to the
demo client Norte Sur; both are seeded demo rows, not real records.

## Honest placeholders (replace before launch)

The page says what is not real yet instead of inventing it:

- **Client logos**: six labelled "Logo de cliente (pendiente)" slots in the trust bar.
- **Testimonials**: three cards marked "Ejemplo" plus a visible note.
- **Pricing**: "A consultar" / "A medida", no invented figures.
- **Legal**: real `#privacidad`, `#terminos` and `#transparencia` sections that state the text is
  in preparation. They are anchors, not dead links to `#demo`.
- **OG image**: generated from `/og`; regenerate `public/og.png` after copy changes.

## Configure the demo endpoint

Create `landing/.env.local`:

```bash
VITE_DEMO_ENDPOINT=https://example.com/api/demo
```

Without it, the form validates and shows a success message with a "demo mode" note.

## Not included yet

Analytics, a CRM integration, and the final legal text. These are content or backend tasks, not
layout.
