import { Icon } from '../components/Icon'
import { Mark } from './Mark'
import './og.css'

type Lang = 'es' | 'en'

const copy: Record<Lang, {
  kicker: string
  title: string
  sub: string
  card: string
  steps: string[]
}> = {
  es: {
    kicker: 'RECLUTAMIENTO Y SELECCIÓN AUTOINSTALABLE',
    title: 'Cada contratación deja un expediente.',
    sub: 'Solicitud, aprobaciones, vacante, entrevistas, oferta y contrato registrado. PostgreSQL 18 en tu servidor.',
    card: 'Recorrido de contratación',
    steps: ['01 / Solicitud', '02 / Aprobación', '03 / Contrato y colocación'],
  },
  en: {
    kicker: 'SELF-HOSTED RECRUITING AND HIRING',
    title: 'Every hire leaves a record.',
    sub: 'Request, approvals, vacancy, interviews, offer and registered contract. PostgreSQL 18 on your server.',
    card: 'Hiring flow',
    steps: ['01 / Request', '02 / Approval', '03 / Contract and placement'],
  },
}

/**
 * A dev-only page at /og (Spanish) and /og/en (English), sized exactly 1200x630. It is rendered
 * to PNG for the social card, so the type is the real IBM Plex and the mark is the site's own.
 */
export function OgPreview({ lang = 'es' }: { lang?: Lang }) {
  const text = copy[lang]

  return (
    <div className="og" lang={lang}>
      <div className="og__strata" aria-hidden="true" />

      <header className="og__top">
        <div className="og__lockup">
          <Mark size={30} title={null} />
          <span className="og__wordmark">cantera</span>
        </div>
        <span className="og__kicker">{text.kicker}</span>
      </header>

      <div className="og__main">
        <div className="og__left">
          <h1>{text.title}</h1>
          <p className="og__sub">{text.sub}</p>
        </div>

        <div className="og__card">
          <p className="og__card-kicker">{text.card}</p>
          {text.steps.map((step, index) => (
            <div key={step}>
              <div className="og__step">
                <span className="og__dot">
                  <Icon name="check" size={15} />
                </span>
                <span className="og__step-label">{step}</span>
              </div>
              {index < text.steps.length - 1 ? <div className="og__line" /> : null}
            </div>
          ))}
        </div>
      </div>
    </div>
  )
}
