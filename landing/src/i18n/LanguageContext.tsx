import {
  createContext,
  useContext,
  useEffect,
  useMemo,
  useState,
  type ReactNode,
} from 'react'
import { copy, type CopyKey } from './copy'

export type Language = 'es' | 'en'

const STORAGE_KEY = 'cantera.landing.language'

function read(): Language {
  try {
    return window.localStorage.getItem(STORAGE_KEY) === 'en' ? 'en' : 'es'
  } catch {
    return 'es'
  }
}

interface LanguageValue {
  lang: Language
  setLang: (next: Language) => void
  t: (key: CopyKey) => string
}

const LanguageContext = createContext<LanguageValue | null>(null)

/**
 * The landing switches language in place, without a reload. The choice is remembered in the
 * browser and the document's lang and metadata follow it, so a screen reader and a crawler see
 * the language that is actually rendered.
 */
export function LanguageProvider({ children }: { children: ReactNode }) {
  const [lang, setLangState] = useState<Language>(read)

  const setLang = (next: Language) => {
    setLangState(next)

    try {
      window.localStorage.setItem(STORAGE_KEY, next)
    } catch {
      // A private window without storage still switches for the session.
    }
  }

  useEffect(() => {
    document.documentElement.lang = lang
    document.title = copy[lang]['meta.title']

    const description = document.querySelector('meta[name="description"]')
    description?.setAttribute('content', copy[lang]['meta.description'])
  }, [lang])

  const value = useMemo<LanguageValue>(
    () => ({
      lang,
      setLang,
      t: (key: CopyKey) => copy[lang][key],
    }),
    [lang],
  )

  return <LanguageContext.Provider value={value}>{children}</LanguageContext.Provider>
}

export function useLanguage(): LanguageValue {
  const value = useContext(LanguageContext)

  if (!value) {
    throw new Error('useLanguage must be used inside a LanguageProvider.')
  }

  return value
}
