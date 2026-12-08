export type Language = 'es' | 'en'

const KEY = 'cantera.language'

function read(): Language {
  try {
    return window.localStorage.getItem(KEY) === 'en' ? 'en' : 'es'
  } catch {
    return 'es'
  }
}

export const language: Language = read()

// The document announces the language it is actually rendered in, so a screen reader pronounces
// the whole surface in the chosen tongue from the first paint.
if (typeof document !== 'undefined') {
  document.documentElement.lang = language
}

/** V3. The whole interface switches at once: the choice is stored and the surface reloads. */
export function setLanguage(next: Language): void {
  try {
    window.localStorage.setItem(KEY, next)
  } catch {
    // A private window without storage still switches for the tab.
  }

  document.documentElement.lang = next
  window.location.reload()
}

export function t(es: string, en: string): string {
  return language === 'en' ? en : es
}

/** A label that changes with the language, for the maps in labels.ts. */
export function pick(es: string, en: string): string {
  return language === 'en' ? en : es
}
