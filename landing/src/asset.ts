/**
 * Resolves a file under `public/` against the Vite base path. Local dev and the container use
 * `/`; the GitHub Pages project site uses `/Cantera/`.
 */
export function asset(path: string): string {
  const base = import.meta.env.BASE_URL.endsWith('/')
    ? import.meta.env.BASE_URL
    : `${import.meta.env.BASE_URL}/`

  return `${base}${path.replace(/^\/+/, '')}`
}
