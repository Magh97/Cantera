import type { CopyKey } from '../i18n/copy'
import { useLanguage } from '../i18n/LanguageContext'

const limits: { title: CopyKey; body: CopyKey }[] = [
  { title: 'limits.1t', body: 'limits.1d' },
  { title: 'limits.2t', body: 'limits.2d' },
  { title: 'limits.3t', body: 'limits.3d' },
  { title: 'limits.4t', body: 'limits.4d' },
  { title: 'limits.5t', body: 'limits.5d' },
  { title: 'limits.6t', body: 'limits.6d' },
]

/**
 * Scope and limits, stated plainly: no legal e-signature, no job-board push, no payroll or
 * onboarding, no candidate account, no native app and no managed monitoring.
 */
export function Limites() {
  const { t } = useLanguage()

  return (
    <section className="limits" id="limites" aria-labelledby="limites-title">
      <div className="wrap">
        <header className="section-head">
          <p className="section-rail">{t('limits.rail')}</p>
          <h2 className="sec-title" id="limites-title">
            {t('limits.title')}
          </h2>
          <p className="sec-desc">{t('limits.lead')}</p>
        </header>

        <ul className="limits__list">
          {limits.map((limit, index) => (
            <li className="limit-row" key={limit.title}>
              <span className="limit-row__num" aria-hidden="true">
                {String(index + 1).padStart(2, '0')}
              </span>
              <h3 className="limit-row__title">{t(limit.title)}</h3>
              <p className="limit-row__desc">{t(limit.body)}</p>
            </li>
          ))}
        </ul>

        <p className="section-note">{t('limits.note')}</p>
      </div>
    </section>
  )
}
