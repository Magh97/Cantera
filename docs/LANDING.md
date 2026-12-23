# Landing site — Corte de cantera

- **Status:** Accepted (design note; not a numbered ADR)
- **Date:** 2026-12-23
- **Deciders:** Magh97 (maintainer), architecture role
- **Scope:** `landing/` public community site at <https://magh97.github.io/Cantera/>

## Context

The community landing is a static React 19 + Vite site published to GitHub Pages. The previous
version was an editorial archive: numbered index `01–05`, numbered rails on every section, six
principle panels, six role cards, three mode cards and a repeated "Sitio comunitario" framing.
It used the Cantera identity correctly (paper, stone, ink, olive; IBM Plex; direction C mark) and
showed real application screenshots, but readers perceived it as a generated template:

- the template was visible before the product: the hero was a wordmark plus an index and the
  first real screenshot appeared behind several blocks of cards;
- the same numbered/uppercase mono treatment repeated in nav, rails, panels and cards;
- copy used manifest and defensive statements ("this page does not sell", "the system records what
  happened") instead of facts, and repeated the same framing several times;
- the community area was one sentence with three repeated buttons: no maintainer, no way to take
  part, no map of the repository, no real install command.

Constraints that do not change: the site is static and has no backend, no CMS, no analytics, no
demo form and no software sales; it must stay bilingual ES/EN, accessible, responsive, build with
base `/` locally and `/Cantera/` on GitHub Pages, and keep the Cantera palette, IBM Plex
self-hosted and the direction C mark. The change adds no service and no runtime outside the
existing static build.

The maintainer cannot be represented with invented data: there is currently no `LICENSE`,
`CONTRIBUTING.md`, releases, Discussions, or a contributor list beyond `@Magh97`. The site must
link only to paths that exist in <https://github.com/Magh97/Cantera>.

## Decision

Adopt the direction **Corte de cantera** for the landing: the page is a sequence of cuts of the
real system at different scales, not a numbered editorial template.

1. **Hero 7/5 with a real screenshot.** Left: H1 "Cada contratación deja un expediente." /
   "Every hire leaves a record.", short lead, CTAs "Ver el código en GitHub" and "Instalar en tu
   servidor", and three verifiable facts (installation, data, code). Right: a real detail of
   `public/product/candidato.png` with caption "Captura real · datos de demostración" and a link
   to the full image. No kicker, no index, no `01–05`, no "Sitio comunitario".
2. **El recorrido.** Five steps from request to placement, the six roles that take part, and
   three short notes for company, agency and candidate portal. Text only; no decorative cards.
3. **Por dentro.** One full-bleed stone band with `aprobacion.png` (8 columns) and `embudo.png` /
   `colocaciones.png` (4 columns). Clicking opens a native `<dialog>` with the full capture;
   Escape, the close button and the backdrop close it.
4. **Decisiones y límites.** One honest table (Decisión · En la práctica · Límite) covering
   approvals, questionnaires, audit, recorded contract, portal without account and on-premise
   operation, plus a short "Fuera del alcance" list and links to the ADRs and issues.
5. **Instalación.** Four real steps, the tested times already recorded in `CHANGELOG.md`, links
   to `docs/OPERATIONS.md`, and two real command blocks (PowerShell and bash) with a per-block
   copy button and visible copied/error states.
6. **Comunidad.** Maintainer `@Magh97`, three concrete ways to take part (issue, local setup,
   ADR discussion) and a repository map linking Roadmap, V2, Changelog, Releases, ADR,
   Onboarding, Operations and Actions. No invented contributors, stars or Discussions; the
   Releases row links to the published `v2.2.0` release.
7. **Footer.** Brand, tagline, links Código / Documentación / Issues / Cambios and back to top,
   without repeating "Sitio comunitario".

Visual system: Plex Serif 600 only in the H1; Plex Sans 600 in H2/H3 and body 17/27; Plex Mono
only for commands, paths, dates and versions. 12-column asymmetric grid
`7/5 → 5/7 → 8/4 → 4/8`; 1 px borders, 2 px radius, no shadows or gradients; one 16 px step notch
motif derived from the C mark on two non-interactive figures. Copy is in `tú`/`you`, short and
factual, with no meta-discourse or defensive negations.

## Alternatives considered and rejected

| Alternative | Why rejected |
| :--- | :--- |
| Keep the numbered editorial archive and only rewrite the copy | The template is the problem: index, rails, numbered cards and repeated labels stay visible before any product screenshot, so the page still reads as a generated layout. |
| A SaaS-style landing with pricing, plans, demo form and testimonials | Outside the product boundary: it implies sales, licensing and support commitments the repository does not make, and the form would require a backend service that does not exist. |
| "Plano de cantera": an interactive technical blueprint with ADR annotations on the flow | Denser and slower to answer what Cantera is; it favours a technical reader over the general community and adds interaction and maintenance weight to a static site. |
| "Libro de obra": a dated construction log as the main narrative | Requires continuous editorial upkeep to stay credible and pushes the product and its real screenshots into the background. |

## Consequences

- **Documents that change:** `landing/src/i18n/copy.ts` (153 keys ES/EN), six section components
  under `landing/src/sections/`, `Header.tsx`, `Footer.tsx`, `App.tsx`, `Icon.tsx`, the styles under
  `landing/src/styles/` (`tokens.css`, `base.css`, `app.css`), `landing/index.html` metadata and
  JSON-LD, `landing/src/brand/OgPreview.tsx`, `landing/README.md`, and `CHANGELOG.md`. This note is
  the design record for the reasoning.
- **Unchanged product documents:** `docs/REQUIREMENTS.md`, `docs/NFR.md`, `docs/SCHEMA.md` and
  `docs/adr/0001`–`0009` do not change; no requirement ID is added, removed or renumbered. The
  landing remains outside the product boundary, as in ADR-0001.
- **Copy maintenance:** every visible string lives in two maps in `copy.ts`; a new section or
  wording must be updated in both languages or the type check fails.
- **Social cards:** `public/og.png` and `public/og-en.png` are still the previous renders. The
  `/og` source in `OgPreview.tsx` now carries the new copy, so the PNGs need regeneration before a
  release is announced; until then the metadata still points to an existing image.
- **No new runtime:** no service, container, database or external host is added; the build stays
  static, fonts stay self-hosted, and the existing Pages workflow and nginx image keep serving the
  same artifacts. No impact on worker memory, the shared Go quota, LAN-only exposure or the pinned
  OpenCode version.
- **Accessibility debt is now explicit:** the dialog uses `showModal()`, Escape handling and
  focus return; large screenshots and 44 px targets must be checked in a real browser, not only in
  the build.
- **Releases:** the repository had no tags or releases when the redesign was published. A
  `v2.2.0` tag and GitHub Release were then created on the existing commit (no binaries attached),
  and the community map links to `https://github.com/Magh97/Cantera/releases`.
- **Reversibility:** high. The change is static content and styles; reverting the commit restores
  the previous site with no data migration.

## Acceptance criteria

A reviewer can assert each item true or false:

- [ ] `cd landing && npm run build` exits 0 with base `/`, and exits 0 with
      `VITE_BASE_PATH=/Cantera/`, producing `dist/index.html` that references `/Cantera/assets/`.
- [ ] In `landing/src`, `grep -r "foot\\."` returns no match, and `footer.` keys resolve in
      `copy.ts`; `tsc -b` reports no errors.
- [ ] The built page has exactly one `<h1>`, the ES text "Cada contratación deja un expediente."
      (and EN "Every hire leaves a record."), and sections with ids `recorrido`, `por-dentro`,
      `decisiones`, `instalacion` and `comunidad`.
- [ ] The hero renders `public/product/candidato.png` (HTTP 200), and the "Por dentro" buttons open
      a native `<dialog>`; Escape, the close button and a backdrop click each close it and return
      focus.
- [ ] `landing/src` and `landing/index.html` contain none of: "Solicitar demo", "Precios",
      "VITE_DEMO_ENDPOINT", "Sitio comunitario", "no vende", "no pretende", "no son eslóganes".
- [ ] Every external link in the community section resolves to an existing path in
      `github.com/Magh97/Cantera` or `Magh97`; no link points to a non-existent LICENSE, release,
      discussion or contributor page, and the Releases row opens the published `v2.2.0` release.
- [ ] `python scripts/check-slop.py .` reports 0 gate errors, and `git diff --check` is clean.
- [ ] The diff adds no service or container and no runtime dependency beyond the existing static
      build; the Pages workflow still publishes `landing/dist` on push to `master`.
- [ ] After deploy, `https://magh97.github.io/Cantera/` serves the new title
      "Cantera — Reclutamiento y selección en tu servidor" and the new hero copy; the old
      "Sitio comunitario" string is absent from the served bundle.

## Documents affected

- `landing/src/i18n/copy.ts`
- `landing/src/sections/{Hero,Recorrido,PorDentro,Decisiones,Instalacion,Comunidad}.tsx`
- `landing/src/components/{Header,Footer,Icon}.tsx`, `landing/src/App.tsx`
- `landing/src/styles/{tokens,base,app}.css`
- `landing/index.html`, `landing/src/brand/OgPreview.tsx`
- `landing/README.md`, `CHANGELOG.md`
- this note: `docs/LANDING.md`
