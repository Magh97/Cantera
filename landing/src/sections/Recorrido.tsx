import type { CopyKey } from '../i18n/copy'
import { useLanguage } from '../i18n/LanguageContext'

const steps: { title: CopyKey; desc: CopyKey }[] = [
  { title: 'recorrido.s1', desc: 'recorrido.d1' },
  { title: 'recorrido.s2', desc: 'recorrido.d2' },
  { title: 'recorrido.s3', desc: 'recorrido.d3' },
  { title: 'recorrido.s4', desc: 'recorrido.d4' },
  { title: 'recorrido.s5', desc: 'recorrido.d5' },
]

const roles: { title: CopyKey; desc: CopyKey }[] = [
  { title: 'recorrido.role1', desc: 'recorrido.role1d' },
  { title: 'recorrido.role2', desc: 'recorrido.role2d' },
  { title: 'recorrido.role3', desc: 'recorrido.role3d' },
  { title: 'recorrido.role4', desc: 'recorrido.role4d' },
  { title: 'recorrido.role5', desc: 'recorrido.role5d' },
  { title: 'recorrido.role6', desc: 'recorrido.role6d' },
]

const modes: { title: CopyKey; desc: CopyKey }[] = [
  { title: 'recorrido.companyT', desc: 'recorrido.companyD' },
  { title: 'recorrido.agencyT', desc: 'recorrido.agencyD' },
  { title: 'recorrido.portalT', desc: 'recorrido.portalD' },
]

/**
 * The hiring flow end to end, the roles that take part in it and the three ways the product is
 * used. Text only: the flow is an ordered list, not a diagram.
 */
export function Recorrido() {
  const { t } = useLanguage()

  return (
    <section className="recorrido" id="recorrido" aria-labelledby="recorrido-title">
      <div className="wrap">
        <header className="section-head">
          <p className="section-kicker">{t('recorrido.eyebrow')}</p>
          <h2 className="sec-title" id="recorrido-title">
            {t('recorrido.title')}
          </h2>
          <p className="sec-desc">{t('recorrido.lead')}</p>
        </header>

        <ol className="flow">
          {steps.map((step) => (
            <li className="flow__step" key={step.title}>
              <h3>{t(step.title)}</h3>
              <p>{t(step.desc)}</p>
            </li>
          ))}
        </ol>

        <div className="recorrido__grid">
          <div className="recorrido__roles">
            <h3>{t('recorrido.rolesTitle')}</h3>
            <ul className="role-list">
              {roles.map((role) => (
                <li className="role-list__item" key={role.title}>
                  <strong>{t(role.title)}</strong>
                  <span>{t(role.desc)}</span>
                </li>
              ))}
            </ul>
          </div>

          <div className="recorrido__modes">
            {modes.map((mode) => (
              <article className="mode-note" key={mode.title}>
                <h3>{t(mode.title)}</h3>
                <p>{t(mode.desc)}</p>
              </article>
            ))}
          </div>
        </div>
      </div>
    </section>
  )
}
