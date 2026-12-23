import type { CopyKey } from '../i18n/copy'
import { useLanguage } from '../i18n/LanguageContext'
import { Mark } from '../brand/Mark'
import { Icon } from './Icon'
import { REPO_URL } from './Header'

const DOCS_URL = 'https://github.com/Magh97/Cantera/tree/master/docs'
const ISSUES_URL = 'https://github.com/Magh97/Cantera/issues'
const CHANGELOG_URL = 'https://github.com/Magh97/Cantera/blob/master/CHANGELOG.md'

const links: { href: string; key: CopyKey }[] = [
  { href: REPO_URL, key: 'footer.source' },
  { href: DOCS_URL, key: 'footer.docs' },
  { href: ISSUES_URL, key: 'footer.issues' },
  { href: CHANGELOG_URL, key: 'footer.changelog' },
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
            <p className="footer-tagline">{t('footer.tagline')}</p>
          </div>

          <nav className="footer-nav" aria-label={t('nav.label')}>
            {links.map((link) => (
              <a key={link.href} href={link.href} target="_blank" rel="noopener noreferrer">
                {t(link.key)}
                <Icon name="external" size={13} />
              </a>
            ))}
          </nav>
        </div>

        <div className="footer-bottom">
          <span>{t('footer.note')}</span>
          <a href="#top" className="back-to-top">
            <span>{t('footer.backTop')}</span>
            <Icon name="chevronUp" size={14} />
          </a>
        </div>
      </div>
    </footer>
  )
}
