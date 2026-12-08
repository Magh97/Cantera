import { useLanguage } from '../i18n/LanguageContext'

/** ESP / EN as a labelled toggle group; the active option is announced with aria-pressed. */
export function LanguageSwitch() {
  const { lang, setLang, t } = useLanguage()

  return (
    <div className="lang-switch" role="group" aria-label={t('lang.label')}>
      <button
        type="button"
        className={lang === 'es' ? 'lang-btn lang-btn--active' : 'lang-btn'}
        aria-pressed={lang === 'es'}
        onClick={() => setLang('es')}
      >
        ESP
      </button>
      <button
        type="button"
        className={lang === 'en' ? 'lang-btn lang-btn--active' : 'lang-btn'}
        aria-pressed={lang === 'en'}
        onClick={() => setLang('en')}
      >
        EN
      </button>
    </div>
  )
}
