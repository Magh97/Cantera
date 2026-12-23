import { Icon } from '../components/Icon'
import type { CopyKey } from '../i18n/copy'
import { useLanguage } from '../i18n/LanguageContext'

const ADR_URL = 'https://github.com/Magh97/Cantera/tree/master/docs/adr'
const ISSUES_URL = 'https://github.com/Magh97/Cantera/issues'

interface Decision {
  n: 1 | 2 | 3 | 4 | 5 | 6
}

const decisions: Decision[] = [{ n: 1 }, { n: 2 }, { n: 3 }, { n: 4 }, { n: 5 }, { n: 6 }]

const outcomes: CopyKey[] = ['decisiones.out1', 'decisiones.out2', 'decisiones.out3']

/**
 * What was decided, how it is practiced in the code and where the limit is. Each row is meant to
 * be readable as a sentence: decision, practice, limit.
 */
export function Decisiones() {
  const { t } = useLanguage()

  return (
    <section className="decisions" id="decisiones" aria-labelledby="decisions-title">
      <div className="wrap">
        <header className="section-head">
          <p className="section-kicker">{t('decisiones.eyebrow')}</p>
          <h2 className="sec-title" id="decisions-title">
            {t('decisiones.title')}
          </h2>
          <p className="sec-desc">{t('decisiones.lead')}</p>
        </header>

        <div className="decision-list__head" aria-hidden="true">
          <span>{t('decisiones.colDecision')}</span>
          <span>{t('decisiones.colPractice')}</span>
          <span>{t('decisiones.colLimit')}</span>
        </div>
        <ol className="decision-list">
          {decisions.map(({ n }) => (
            <li className="decision-row" key={n}>
              <span className="decision-row__title">{t(`decisiones.${n}d`)}</span>
              <span>{t(`decisiones.${n}p`)}</span>
              <span>{t(`decisiones.${n}l`)}</span>
            </li>
          ))}
        </ol>

        <div className="decisions__out">
          <h3>{t('decisiones.outTitle')}</h3>
          <ul>
            {outcomes.map((key) => (
              <li key={key}>{t(key)}</li>
            ))}
          </ul>
        </div>

        <p className="section-note">
          {t('decisiones.note')}{' '}
          <a href={ADR_URL} target="_blank" rel="noopener noreferrer">
            ADR <Icon name="external" size={14} />
          </a>{' '}
          <a href={ISSUES_URL} target="_blank" rel="noopener noreferrer">
            issues <Icon name="external" size={14} />
          </a>
        </p>
      </div>
    </section>
  )
}
