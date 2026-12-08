import { Icon } from './Icon'
import { useLanguage } from '../i18n/LanguageContext'

/**
 * The trust bar is honest about being unfinished: six labelled placeholders instead of invented
 * client logos. Replacing them with real marks is a content task, not a code change.
 */
export function TrustBar() {
  const { t } = useLanguage()

  return (
    <section className="trust-bar" aria-label={t('trust.caption')}>
      <div className="wrapper">
        <p className="trust-caption">{t('trust.caption')}</p>
        <ul className="trust-list">
          {Array.from({ length: 6 }, (_, index) => (
            <li className="trust-item" key={index}>
              <span className="trust-mark" aria-hidden="true">
                <Icon name="layers" size={18} />
              </span>
              <span>{t('trust.pending')}</span>
            </li>
          ))}
        </ul>
        <p className="trust-note">{t('trust.note')}</p>
      </div>
    </section>
  )
}
