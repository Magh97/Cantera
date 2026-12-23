import { asset } from '../asset'
import type { CopyKey } from '../i18n/copy'
import { useLanguage } from '../i18n/LanguageContext'

const roles: { name: CopyKey; body: CopyKey }[] = [
  { name: 'roles.1n', body: 'roles.1d' },
  { name: 'roles.2n', body: 'roles.2d' },
  { name: 'roles.3n', body: 'roles.3d' },
  { name: 'roles.4n', body: 'roles.4d' },
  { name: 'roles.5n', body: 'roles.5d' },
  { name: 'roles.6n', body: 'roles.6d' },
]

const modes: { title: CopyKey; body: CopyKey }[] = [
  { title: 'how.companyT', body: 'how.companyD' },
  { title: 'how.agencyT', body: 'how.agencyD' },
  { title: 'how.portalT', body: 'how.portalD' },
]

const shots: { src: string; title: CopyKey; body: CopyKey }[] = [
  { src: '/product/embudo.png', title: 'shots.1t', body: 'shots.1d' },
  { src: '/product/aprobacion.png', title: 'shots.2t', body: 'shots.2d' },
  { src: '/product/candidato.png', title: 'shots.3t', body: 'shots.3d' },
  { src: '/product/colocaciones.png', title: 'shots.4t', body: 'shots.4d' },
]

/**
 * Roles, usage modes and real captures of the application. Only screenshots that exist in
 * `public/product` are referenced; captions and alt text come from the same copy keys.
 */
export function ComoFunciona() {
  const { t } = useLanguage()

  return (
    <section className="how" id="como-funciona" aria-labelledby="como-funciona-title">
      <div className="wrap">
        <header className="section-head">
          <p className="section-rail">{t('how.rail')}</p>
          <h2 className="sec-title" id="como-funciona-title">
            {t('how.title')}
          </h2>
          <p className="sec-desc">{t('how.lead')}</p>
        </header>

        <div className="how__block">
          <h3 className="how__block-title">{t('how.rolesTitle')}</h3>
          <ul className="how__roles">
            {roles.map((role) => (
              <li className="role-card" key={role.name}>
                <h4 className="role-card__name">{t(role.name)}</h4>
                <p className="role-card__desc">{t(role.body)}</p>
              </li>
            ))}
          </ul>
        </div>

        <div className="how__block">
          <h3 className="how__block-title">{t('how.modesTitle')}</h3>
          <div className="how__modes">
            {modes.map((mode) => (
              <article className="mode-card" key={mode.title}>
                <h4 className="mode-card__title">{t(mode.title)}</h4>
                <p className="mode-card__desc">{t(mode.body)}</p>
              </article>
            ))}
          </div>
        </div>

        <div className="how__block">
          <h3 className="how__block-title">{t('how.shotsTitle')}</h3>
          <p className="how__shots-lead">{t('how.shotsLead')}</p>
          <div className="how__shots">
            {shots.map((shot) => (
              <figure className="shot" key={shot.src}>
                <img
                  src={asset(shot.src)}
                  alt={`${t(shot.title)} — ${t(shot.body)}`}
                  width={1440}
                  height={900}
                  loading="lazy"
                />
                <figcaption className="shot__caption">
                  <h4 className="shot__title">{t(shot.title)}</h4>
                  <p className="shot__desc">{t(shot.body)}</p>
                </figcaption>
              </figure>
            ))}
          </div>
        </div>
      </div>
    </section>
  )
}
