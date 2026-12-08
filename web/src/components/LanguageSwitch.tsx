import { language, setLanguage, t } from '../i18n/language'

/**
 * The ESP / EN selector. It sits in the topbar and on the sign-in sheet; changing it stores the
 * choice in the browser and reloads the surface, so every screen renders in the new language.
 */
export function LanguageSwitch() {
  const label = t('Idioma', 'Language')

  return (
    <label className="language-switch">
      <span className="language-switch__label">{label}</span>
      <select
        className="language-switch__select"
        aria-label={label}
        value={language}
        onChange={(event) => setLanguage(event.target.value === 'en' ? 'en' : 'es')}
      >
        <option value="es">ESP</option>
        <option value="en">EN</option>
      </select>
    </label>
  )
}
