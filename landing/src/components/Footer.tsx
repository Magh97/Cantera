import { useLanguage } from '../i18n/LanguageContext'
import { Mark } from '../brand/Mark'
import { Icon } from './Icon'
import { REPO_URL } from './Header'

const DOCS_URL = 'https://github.com/Magh97/Cantera/tree/master/docs'
const ISSUES_URL = 'https://github.com/Magh97/Cantera/issues'

const links = [
  { href: REPO_URL, key: 'foot.source' as const },
  { href: DOCS_URL, key: 'foot.docs' as const },
  { href: ISSUES_URL, key: 'foot.issues' as const },
]

export function Footer() {
  const { t } = useLanguage()

  return (
    <footer className="site-footer">
      <div className="wrap">
        <div className="footer-top">
          <div className="footer-brand-col">
            <a href="#top" className="brand" aria-label="Cantera">
              <Mark size={24} title={null} />
              <span>Cantera</span>
            </a>
            <p className="footer-tagline">{t('foot.tagline')}</p>
          </div>

          <nav className="footer-nav" aria-label={t('foot.label')}>
            {links.map((link) => (
              <a key={link.href} href={link.href} target="_blank" rel="noopener noreferrer">
                {t(link.key)}
                <Icon name="external" size={13} />
              </a>
            ))}
          </nav>
        </div>

        <div className="footer-bottom">
          <span>{t('foot.note')}</span>
          <a href="#top" className="back-to-top">
            <span>{t('foot.backTop')}</span>
            <Icon name="chevronUp" size={14} />
          </a>
        </div>
      </div>
    </footer>
  )
}
