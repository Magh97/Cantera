import type { CopyKey } from '../i18n/copy'
import { useLanguage } from '../i18n/LanguageContext'

const steps: { step: CopyKey; desc: CopyKey }[] = [
  { step: 'flow.s1', desc: 'flow.d1' },
  { step: 'flow.s2', desc: 'flow.d2' },
  { step: 'flow.s3', desc: 'flow.d3' },
  { step: 'flow.s4', desc: 'flow.d4' },
  { step: 'flow.s5', desc: 'flow.d5' },
  { step: 'flow.s6', desc: 'flow.d6' },
  { step: 'flow.s7', desc: 'flow.d7' },
  { step: 'flow.s8', desc: 'flow.d8' },
  { step: 'flow.s9', desc: 'flow.d9' },
  { step: 'flow.s10', desc: 'flow.d10' },
]

const audiences: { title: CopyKey; body: CopyKey }[] = [
  { title: 'quees.companyT', body: 'quees.companyD' },
  { title: 'quees.agencyT', body: 'quees.agencyD' },
  { title: 'quees.portalT', body: 'quees.portalD' },
]

/**
 * What Cantera is: the ten-step hiring flow from request to placement, plus the two ways it is
 * used (company and agency) and the candidate portal that needs no account.
 */
export function QueEs() {
  const { t } = useLanguage()

  return (
    <section className="what" id="que-es" aria-labelledby="que-es-title">
      <div className="wrap">
        <header className="section-head">
          <p className="section-rail">{t('quees.rail')}</p>
          <h2 className="sec-title" id="que-es-title">
            {t('quees.title')}
          </h2>
          <p className="sec-desc">{t('quees.lead')}</p>
        </header>

        <div className="what__flow-block">
          <h3 className="what__flow-label">{t('quees.flowLabel')}</h3>
          <ol className="what__flow">
            {steps.map((entry, index) => (
              <li className="what__step" key={entry.step}>
                <span className="what__step-num" aria-hidden="true">
                  {String(index + 1).padStart(2, '0')}
                </span>
                <h4 className="what__step-title">{t(entry.step)}</h4>
                <p className="what__step-desc">{t(entry.desc)}</p>
              </li>
            ))}
          </ol>
        </div>

        <div className="what__audiences">
          {audiences.map((audience) => (
            <article className="what__card" key={audience.title}>
              <h3 className="what__card-title">{t(audience.title)}</h3>
              <p className="what__card-desc">{t(audience.body)}</p>
            </article>
          ))}
        </div>

        <p className="section-note">{t('quees.note')}</p>
      </div>
    </section>
  )
}
