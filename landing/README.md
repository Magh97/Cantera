# Cantera landing

The community site for Cantera: a standalone React 19 + TypeScript + Vite site, bilingual
Spanish / English, with no CMS and no backend. It does not sell software and has no demo
request form; it is a static page that explains the project and points to the repository.

```bash
cd landing
npm install
npm run dev      # http://localhost:5174
npm run build    # type-check and bundle to dist/
npm run preview  # serve dist/ on http://localhost:4174
```

## GitHub Pages

`https://magh97.github.io/Cantera/` is published by `.github/workflows/pages.yml` on every push to
`master` that touches `landing/` (and on manual dispatch). The workflow builds the Vite site with
`VITE_BASE_PATH=/Cantera/`, runs `npm audit --omit=dev`, uploads `landing/dist` with
`actions/upload-pages-artifact` and deploys it with `actions/deploy-pages`.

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
- **The port is yours**: `LANDING_PORT=8090 docker compose --profile landing up -d landing`.
- **nginx runs unprivileged** (uid 101, port 8080) and serves `/healthz` for the healthcheck.
  Fingerprinted files under `/assets/` are cached for a year; `index.html` is not cached.
- **The image is static**: no environment variables are needed at build or run time, and there is
  no form or backend to configure.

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
After copy changes, regenerate `public/og.png` and `public/og-en.png` from those routes.

## Product screenshots

`public/product/` holds real captures of the running app at 1440×900 (2×):
`embudo.png`, `candidato.png`, `tiempos.png`, `aprobacion.png`, `colocaciones.png`,
`aprobaciones.png`, `vacante.png`, `vacantes.png`, `busqueda.png` and `entrevistas.png`. They
show the Spanish interface and seeded demo data (the Acme tenant); no customer data is shown.

## Project links

- Repository: <https://github.com/Magh97/Cantera>
- Documentation: <https://github.com/Magh97/Cantera/tree/master/docs>
- Issues: <https://github.com/Magh97/Cantera/issues>
