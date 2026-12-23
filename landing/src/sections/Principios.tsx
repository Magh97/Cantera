import type { CopyKey } from '../i18n/copy'
import { useLanguage } from '../i18n/LanguageContext'

const principles: { title: CopyKey; body: CopyKey }[] = [
  { title: 'principles.1t', body: 'principles.1d' },
  { title: 'principles.2t', body: 'principles.2d' },
  { title: 'principles.3t', body: 'principles.3d' },
  { title: 'principles.4t', body: 'principles.4d' },
  { title: 'principles.5t', body: 'principles.5d' },
  { title: 'principles.6t', body: 'principles.6d' },
]

/**
 * Six numbered panels, one per design rule: multi-level approvals, tree questionnaires,
 * audit evidence, hashed contract, account-less portal and on-premise operation.
 */
export function Principios() {
  const { t } = useLanguage()

  return (
    <section className="principles" id="principios" aria-labelledby="principios-title">
      <div className="wrap">
        <header className="section-head">
          <p className="section-rail">{t('principles.rail')}</p>
          <h2 className="sec-title" id="principios-title">
            {t('principles.title')}
          </h2>
          <p className="sec-desc">{t('principles.lead')}</p>
        </header>

        <ol className="principles__grid">
          {principles.map((principle, index) => (
            <li className="principle-panel" key={principle.title}>
              <span className="principle-panel__num" aria-hidden="true">
                {String(index + 1).padStart(2, '0')}
              </span>
              <h3 className="principle-panel__title">{t(principle.title)}</h3>
              <p className="principle-panel__desc">{t(principle.body)}</p>
            </li>
          ))}
        </ol>

        <p className="section-note">{t('principles.note')}</p>
      </div>
    </section>
  )
}
