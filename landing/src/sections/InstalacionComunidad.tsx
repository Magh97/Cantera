import { Icon, type Glyph } from '../components/Icon'
import type { CopyKey } from '../i18n/copy'
import { useLanguage } from '../i18n/LanguageContext'

const SOURCE_URL = 'https://github.com/Magh97/Cantera'
const DOCS_URL = 'https://github.com/Magh97/Cantera/tree/master/docs'
const ISSUES_URL = 'https://github.com/Magh97/Cantera/issues'

const parts: { icon: Glyph; title: CopyKey; body: CopyKey }[] = [
  { icon: 'grid', title: 'install.binaryT', body: 'install.binaryD' },
  { icon: 'database', title: 'install.pgT', body: 'install.pgD' },
  { icon: 'check', title: 'install.installersT', body: 'install.installersD' },
]

const links: { icon: Glyph; href: string; label: CopyKey }[] = [
  { icon: 'github', href: SOURCE_URL, label: 'install.ctaSource' },
  { icon: 'external', href: DOCS_URL, label: 'install.ctaDocs' },
  { icon: 'external', href: ISSUES_URL, label: 'install.ctaIssues' },
]

/**
 * Honest installation summary: one self-contained binary, PostgreSQL 18, Windows and Linux
 * installers, and links to the repository. No hosting, demo, pricing or license is promised.
 */
export function InstalacionComunidad() {
  const { t } = useLanguage()

  return (
    <section className="install" id="instalacion" aria-labelledby="instalacion-title">
      <div className="wrap">
        <header className="section-head">
          <p className="section-rail">{t('install.rail')}</p>
          <h2 className="sec-title" id="instalacion-title">
            {t('install.title')}
          </h2>
          <p className="sec-desc">{t('install.lead')}</p>
        </header>

        <ul className="install__parts">
          {parts.map((part) => (
            <li className="install-part" key={part.title}>
              <span className="install-part__icon" aria-hidden="true">
                <Icon name={part.icon} size={20} />
              </span>
              <h3 className="install-part__title">{t(part.title)}</h3>
              <p className="install-part__desc">{t(part.body)}</p>
            </li>
          ))}
        </ul>

        <div className="community">
          <div className="community__text">
            <h3 className="community__title">{t('install.communityT')}</h3>
            <p className="community__desc">{t('install.communityD')}</p>
          </div>
          <div className="community__links">
            {links.map((link) => (
              <a
                className="btn btn--outline"
                key={link.href}
                href={link.href}
                target="_blank"
                rel="noopener noreferrer"
              >
                <Icon name={link.icon} size={16} />
                {t(link.label)}
              </a>
            ))}
          </div>
        </div>

        <p className="section-note">{t('install.note')}</p>
      </div>
    </section>
  )
}
