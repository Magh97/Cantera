import type { CopyKey } from '../i18n/copy'
import { useLanguage } from '../i18n/LanguageContext'
import { Mark } from '../brand/Mark'
import { Icon } from './Icon'

const productLinks: { href: string; key: CopyKey }[] = [
  { href: '#problema', key: 'nav.problem' },
  { href: '#solucion', key: 'nav.solution' },
  { href: '#funcionalidades', key: 'nav.features' },
  { href: '#como-funciona', key: 'nav.how' },
  { href: '#audiencias', key: 'nav.audiences' },
  { href: '#seguridad', key: 'nav.security' },
  { href: '#integraciones', key: 'nav.integrations' },
  { href: '#precios', key: 'nav.pricing' },
]

export function Footer() {
  const { t } = useLanguage()

  return (
    <footer className="site-footer">
      <div className="wrapper">
        <div className="footer-top">
          <div className="footer-brand-col">
            <a href="#top" className="brand" aria-label="Cantera">
              <Mark variant="c" size={24} title={null} />
              <span>cantera</span>
            </a>
            <p className="footer-tagline">{t('hero.title1')} {t('hero.title2')}</p>
          </div>

          <div className="footer-col">
            <h3>{t('foot.product')}</h3>
            <ul>
              {productLinks.map((link) => (
                <li key={link.href}>
                  <a href={link.href}>{t(link.key)}</a>
                </li>
              ))}
            </ul>
          </div>

          <div className="footer-col">
            <h3>{t('foot.resources')}</h3>
            <ul>
              <li><a href="#faq">{t('foot.faq')}</a></li>
              <li>
                <span className="footer-soon">
                  {t('foot.docs')} <span className="soon-tag">{t('foot.soon')}</span>
                </span>
              </li>
              <li>
                <span className="footer-soon">
                  {t('foot.guide')} <span className="soon-tag">{t('foot.soon')}</span>
                </span>
              </li>
              <li>
                <span className="footer-soon">
                  {t('foot.blog')} <span className="soon-tag">{t('foot.soon')}</span>
                </span>
              </li>
            </ul>
          </div>

          <div className="footer-col">
            <h3>{t('foot.legal')}</h3>
            <ul>
              <li><a href="#privacidad">{t('foot.privacy')}</a></li>
              <li><a href="#terminos">{t('foot.terms')}</a></li>
              <li><a href="#transparencia">{t('foot.transparency')}</a></li>
            </ul>
          </div>
        </div>

        <div className="footer-bottom">
          <span>{t('foot.copy')}</span>
          <a href="#top" className="back-to-top">
            <span>{t('foot.backTop')}</span>
            <Icon name="chevronUp" size={14} />
          </a>
        </div>
      </div>
    </footer>
  )
}
