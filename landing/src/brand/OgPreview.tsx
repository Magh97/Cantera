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
    kicker: 'SITIO COMUNITARIO',
    title: 'Reclutamiento y selección, con evidencia en cada paso.',
    sub: 'Autoinstalable · Datos en su servidor · Documentación en el repositorio',
    card: 'Recorrido de contratación',
    steps: ['01 / Solicitud', '02 / Aprobación', '03 / Colocación'],
  },
  en: {
    kicker: 'COMMUNITY SITE',
    title: 'Recruiting and selection, with evidence at every step.',
    sub: 'Self-hosted · Data on your server · Docs in the repository',
    card: 'Hiring flow',
    steps: ['01 / Request', '02 / Approval', '03 / Placement'],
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
