import { Icon } from '../components/Icon'
import { Mark } from './Mark'
import './og.css'

const steps = [
  { n: '01', label: 'Solicitud' },
  { n: '02', label: 'Evaluación' },
  { n: '03', label: 'Contratación' },
]

/**
 * A dev-only page at /og, sized exactly 1200x630. It is rendered to PNG for the social card, so
 * the type is the real IBM Plex and the mark is the same component the site uses.
 */
export function OgPreview() {
  return (
    <div className="og">
      <div className="og__strata" aria-hidden="true" />

      <header className="og__top">
        <div className="og__lockup">
          <Mark size={30} title={null} />
          <span className="og__wordmark">cantera</span>
        </div>
        <span className="og__kicker">SISTEMA DE RECLUTAMIENTO Y SELECCIÓN</span>
      </header>

      <div className="og__main">
        <div className="og__left">
          <h1>Software de reclutamiento y selección para empresas y agencias.</h1>
          <p className="og__sub">Modular. Sistemático. De la base al talento seleccionado.</p>
        </div>

        <div className="og__card">
          <p className="og__card-kicker">Flujo de contratación</p>
          {steps.map((step, index) => (
            <div key={step.n}>
              <div className="og__step">
                <span className="og__dot">
                  <Icon name="check" size={15} />
                </span>
                <span className="og__step-label">
                  {step.n} / {step.label}
                </span>
              </div>
              {index < steps.length - 1 ? <div className="og__line" /> : null}
            </div>
          ))}
        </div>
      </div>
    </div>
  )
}
