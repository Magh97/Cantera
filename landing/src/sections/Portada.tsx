import { Mark } from '../brand/Mark'
import { Icon } from '../components/Icon'
import type { CopyKey } from '../i18n/copy'
import { useLanguage } from '../i18n/LanguageContext'

const SOURCE_URL = 'https://github.com/Magh97/Cantera'

const specs: { label: CopyKey; value: CopyKey }[] = [
  { label: 'cover.spec1Label', value: 'cover.spec1Value' },
  { label: 'cover.spec2Label', value: 'cover.spec2Value' },
  { label: 'cover.spec3Label', value: 'cover.spec3Value' },
]

const indexItems: { href: string; num: string; title: CopyKey; desc: CopyKey }[] = [
  { href: '#que-es', num: '01', title: 'index.1Title', desc: 'index.1Desc' },
  { href: '#principios', num: '02', title: 'index.2Title', desc: 'index.2Desc' },
  { href: '#como-funciona', num: '03', title: 'index.3Title', desc: 'index.3Desc' },
  { href: '#limites', num: '04', title: 'index.4Title', desc: 'index.4Desc' },
  { href: '#instalacion', num: '05', title: 'index.5Title', desc: 'index.5Desc' },
]

/**
 * Editorial cover: brand and tagline on the left, page index on the right. Every claim in the
 * spec strip is a fact of the installation (self-hosted, data on the server, docs in the repo).
 */
export function Portada() {
  const { t } = useLanguage()

  return (
    <section className="cover" id="portada" aria-labelledby="cover-tagline">
      <div className="wrap cover__inner">
        <div className="cover__main">
          <p className="cover__kicker">
            <span>{t('cover.kicker')}</span>
            <span className="cover__version">{t('cover.version')}</span>
          </p>

          <div className="cover__brand">
            <Mark size={40} title={null} />
            <span className="cover__wordmark">Cantera</span>
          </div>

          <p className="cover__descriptor">{t('cover.descriptor')}</p>
          <h1 className="cover__tagline" id="cover-tagline">
            {t('cover.tagline')}
          </h1>
          <p className="cover__lead">{t('cover.lead')}</p>

          <div className="cover__actions">
            <a
              className="btn btn--primary"
              href={SOURCE_URL}
              target="_blank"
              rel="noopener noreferrer"
            >
              <Icon name="github" size={16} />
              {t('cover.ctaSource')}
            </a>
            <a className="btn btn--outline" href="#instalacion">
              {t('cover.ctaInstall')}
              <Icon name="arrow" size={14} />
            </a>
          </div>

          <dl className="cover__specs">
            {specs.map((spec) => (
              <div className="cover__spec" key={spec.label}>
                <dt>{t(spec.label)}</dt>
                <dd>{t(spec.value)}</dd>
              </div>
            ))}
          </dl>
        </div>

        <nav className="page-index" aria-label={t('index.label')}>
          <div className="page-index__head">
            <span className="page-index__label">{t('index.label')}</span>
            <span className="page-index__range">{t('index.range')}</span>
          </div>

          <ol className="page-index__list">
            {indexItems.map((item) => (
              <li key={item.href}>
                <a className="page-index__item" href={item.href}>
                  <span className="page-index__num" aria-hidden="true">
                    {item.num}
                  </span>
                  <span className="page-index__text">
                    <span className="page-index__title">{t(item.title)}</span>
                    <span className="page-index__desc">{t(item.desc)}</span>
                  </span>
                  <Icon name="arrow" size={14} />
                </a>
              </li>
            ))}
          </ol>

          <div className="page-index__foot">
            <span>{t('index.footLeft')}</span>
            <span>{t('index.footRight')}</span>
          </div>
        </nav>
      </div>
    </section>
  )
}
