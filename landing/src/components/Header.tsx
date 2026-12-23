import { useState } from 'react'
import type { CopyKey } from '../i18n/copy'
import { useLanguage } from '../i18n/LanguageContext'
import { Mark } from '../brand/Mark'
import { Icon } from './Icon'
import { LanguageSwitch } from './LanguageSwitch'

export const REPO_URL = 'https://github.com/Magh97/Cantera'

const navItems: { href: string; num: string; key: CopyKey }[] = [
  { href: '#que-es', num: '01', key: 'nav.what' },
  { href: '#principios', num: '02', key: 'nav.principles' },
  { href: '#como-funciona', num: '03', key: 'nav.how' },
  { href: '#limites', num: '04', key: 'nav.limits' },
  { href: '#instalacion', num: '05', key: 'nav.install' },
]

export function Header() {
  const { t } = useLanguage()
  const [open, setOpen] = useState(false)

  const close = () => setOpen(false)

  return (
    <header className="site-header">
      <div className="wrap site-header__inner">
        <a href="#top" className="brand" aria-label="Cantera">
          <Mark size={24} title={null} />
          <span>Cantera</span>
        </a>

        <nav className="header-nav" aria-label={t('nav.label')}>
          {navItems.map((item) => (
            <a key={item.href} href={item.href}>
              <span className="header-nav__num" aria-hidden="true">
                {item.num}
              </span>
              {t(item.key)}
            </a>
          ))}
        </nav>

        <div className="header-right">
          <LanguageSwitch />
          <a
            href={REPO_URL}
            className="btn btn--sm header-repo"
            target="_blank"
            rel="noopener noreferrer"
            aria-label={t('nav.github')}
          >
            <Icon name="github" size={16} />
            <span>GitHub</span>
          </a>
          <button
            type="button"
            className="nav-toggle"
            aria-expanded={open}
            aria-controls="mobile-menu"
            aria-label={open ? t('menu.close') : t('menu.open')}
            onClick={() => setOpen((value) => !value)}
          >
            <Icon name={open ? 'close' : 'menu'} />
          </button>
        </div>
      </div>

      <div id="mobile-menu" className="mobile-menu" hidden={!open}>
        <nav className="wrap mobile-menu__nav" aria-label={t('nav.label')}>
          {navItems.map((item) => (
            <a key={item.href} href={item.href} onClick={close}>
              <span className="header-nav__num" aria-hidden="true">
                {item.num}
              </span>
              {t(item.key)}
            </a>
          ))}
          <a href={REPO_URL} target="_blank" rel="noopener noreferrer" onClick={close}>
            <Icon name="github" size={16} />
            {t('nav.github')}
          </a>
        </nav>
      </div>
    </header>
  )
}
