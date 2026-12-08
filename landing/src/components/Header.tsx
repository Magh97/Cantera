import { useState } from 'react'
import type { CopyKey } from '../i18n/copy'
import { useLanguage } from '../i18n/LanguageContext'
import { Mark } from '../brand/Mark'
import { Icon } from './Icon'
import { LanguageSwitch } from './LanguageSwitch'

const navItems: { href: string; key: CopyKey }[] = [
  { href: '#problema', key: 'nav.problem' },
  { href: '#solucion', key: 'nav.solution' },
  { href: '#funcionalidades', key: 'nav.features' },
  { href: '#como-funciona', key: 'nav.how' },
  { href: '#audiencias', key: 'nav.audiences' },
  { href: '#precios', key: 'nav.pricing' },
  { href: '#faq', key: 'nav.faq' },
]

export function Header() {
  const { t } = useLanguage()
  const [open, setOpen] = useState(false)

  const close = () => setOpen(false)

  return (
    <header className="site-header">
      <a href="#top" className="brand" aria-label="Cantera">
        <Mark variant="c" size={24} title={null} />
        <span>cantera</span>
      </a>

      <nav className="header-nav" aria-label={t('nav.label')}>
        {navItems.map((item) => (
          <a key={item.href} href={item.href}>
            {t(item.key)}
          </a>
        ))}
      </nav>

      <div className="header-right">
        <LanguageSwitch />
        <a href="#demo" className="btn btn-dark header-cta">
          {t('cta.demo')}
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

      <div id="mobile-menu" className="mobile-menu" hidden={!open}>
        <nav aria-label={t('nav.label')}>
          {navItems.map((item) => (
            <a key={item.href} href={item.href} onClick={close}>
              {t(item.key)}
            </a>
          ))}
        </nav>
        <a href="#demo" className="btn btn-dark" onClick={close}>
          {t('cta.demo')}
        </a>
      </div>
    </header>
  )
}
