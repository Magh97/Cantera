import { asset } from '../asset'
import { Icon } from '../components/Icon'
import type { CopyKey } from '../i18n/copy'
import { useLanguage } from '../i18n/LanguageContext'

const SOURCE_URL = 'https://github.com/Magh97/Cantera'

const facts: { label: CopyKey; value: CopyKey }[] = [
  { label: 'hero.fact1Label', value: 'hero.fact1Value' },
  { label: 'hero.fact2Label', value: 'hero.fact2Value' },
  { label: 'hero.fact3Label', value: 'hero.fact3Value' },
]

/**
 * Opening section: claim, two actions and the real candidate screenshot. The facts strip only
 * states what the installation actually is.
 */
export function Hero() {
  const { t } = useLanguage()
  const shot = asset('/product/candidato.png')

  return (
    <section className="hero" id="inicio" aria-labelledby="hero-title">
      <div className="wrap hero__grid">
        <div className="hero__copy">
          <h1 className="hero__title" id="hero-title">
            {t('hero.title')}
          </h1>
          <p className="hero__lead">{t('hero.lead')}</p>

          <div className="hero__actions">
            <a className="btn btn--primary" href={SOURCE_URL} target="_blank" rel="noopener noreferrer">
              <Icon name="github" size={16} />
              {t('hero.ctaCode')}
            </a>
            <a className="btn btn--outline" href="#instalacion">
              {t('hero.ctaInstall')}
              <Icon name="arrow" size={14} />
            </a>
          </div>

          <dl className="hero__facts">
            {facts.map((fact) => (
              <div className="hero__fact" key={fact.label}>
                <dt>{t(fact.label)}</dt>
                <dd>{t(fact.value)}</dd>
              </div>
            ))}
          </dl>
        </div>

        <figure className="hero__media">
          <a
            className="hero__shot"
            href={shot}
            target="_blank"
            rel="noopener noreferrer"
            aria-label={t('hero.shotLink')}
          >
            <img src={shot} alt={t('hero.shotAlt')} width={1440} height={900} />
          </a>
          <figcaption className="hero__caption">
            <span>{t('hero.shotCaption')}</span>
            <a href={shot} target="_blank" rel="noopener noreferrer">
              {t('hero.shotLink')} <Icon name="external" size={14} />
            </a>
          </figcaption>
        </figure>
      </div>
    </section>
  )
}
