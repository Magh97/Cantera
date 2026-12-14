import { Suspense, useCallback, useEffect, useRef, useState } from 'react'
import { Link, NavLink, Outlet, useLocation, useSearchParams } from 'react-router'
import { apiRequest } from '../api/client'
import { unreadCount } from '../api/notifications'
import { currentToken, type Profile } from '../api/session'
import { Button } from '../components/Button'
import { GlobalSearch } from '../components/GlobalSearch'
import { LanguageSwitch } from '../components/LanguageSwitch'
import { roleLabel } from '../i18n/labels'
import { t } from '../i18n/language'

interface Version {
  tenant: string
  version: string
}

interface Branding {
  legalName: string
  logoKey: string | null
}

interface NavArea {
  folio: string
  label: string
  to: string
  exact?: boolean
  primary?: boolean
  rail?: boolean
}

interface NavGroup {
  title: string
  folios: string[]
}

function initials(fullName: string): string {
  const parts = fullName.trim().split(/\s+/).filter(Boolean)

  return parts.slice(0, 2).map((part) => part[0]?.toUpperCase() ?? '').join('') || '·'
}

function isAreaActive(pathname: string, area: NavArea): boolean {
  return area.exact
    ? pathname === area.to
    : pathname === area.to || pathname.startsWith(`${area.to}/`)
}

/**
 * UI.md section 1. The rail is numbered like a table of contents because the number is the folio
 * prefix of the area. Under 760 px the four daily destinations stay in a fixed tab bar and the
 * rest live in the Más sheet; both read the same navigation list, so a role never sees an area it
 * cannot open. Administration only appears when the account can use it.
 */
export function AppShell({ profile, onSignedOut }: { profile: Profile; onSignedOut: () => void }) {
  const [version, setVersion] = useState<Version | null>(null)
  const [branding, setBranding] = useState<Branding | null>(null)
  const [unread, setUnread] = useState(0)
  const location = useLocation()
  const [params, setParams] = useSearchParams()
  const moreOpen = params.get('panel') === 'mas'
  const closeRef = useRef<HTMLButtonElement>(null)
  const previousPath = useRef(location.pathname)

  const openMore = useCallback(() => {
    setParams((current) => {
      const next = new URLSearchParams(current)
      next.set('panel', 'mas')
      return next
    })
  }, [setParams])

  const closeMore = useCallback(() => {
    setParams((current) => {
      const next = new URLSearchParams(current)
      next.delete('panel')
      return next
    }, { replace: true })
  }, [setParams])

  // A link inside the sheet navigates to a route without the query; the effect covers a programmatic
  // navigation that kept it, so the sheet never stays open over a different page.
  useEffect(() => {
    if (previousPath.current !== location.pathname) {
      previousPath.current = location.pathname

      if (moreOpen) {
        closeMore()
      }
    }
  }, [location.pathname, moreOpen, closeMore])

  // The sheet is modal: focus starts on its close button, Escape closes it, and the page behind
  // does not scroll while it is open.
  useEffect(() => {
    if (!moreOpen) {
      return
    }

    const previous = document.activeElement instanceof HTMLElement ? document.activeElement : null
    closeRef.current?.focus()

    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        closeMore()
        return
      }

      if (event.key !== 'Tab') {
        return
      }

      const sheet = document.getElementById('more-sheet')
      const focusable = sheet
        ? Array.from(sheet.querySelectorAll<HTMLElement>(
            'a[href], button:not([disabled]), select, input, textarea, [tabindex]:not([tabindex="-1"])',
          )).filter((element) => element.offsetParent !== null)
        : []

      if (focusable.length === 0) {
        return
      }

      const first = focusable[0]
      const last = focusable[focusable.length - 1]

      if (event.shiftKey && document.activeElement === first) {
        event.preventDefault()
        last.focus()
      } else if (!event.shiftKey && document.activeElement === last) {
        event.preventDefault()
        first.focus()
      }
    }

    document.addEventListener('keydown', onKeyDown)
    const previousOverflow = document.body.style.overflow
    document.body.style.overflow = 'hidden'

    return () => {
      document.removeEventListener('keydown', onKeyDown)
      document.body.style.overflow = previousOverflow
      previous?.focus()
    }
  }, [moreOpen, closeMore])

  useEffect(() => {
    apiRequest<Version>('/health/version')
      .then(setVersion)
      .catch(() => setVersion(null))

    // TEN-02: the tenant's legal name and logo are read settings, not a build-time asset.
    // The read is authenticated: the settings endpoint is not public just because the rail is.
    apiRequest<Branding>('/settings', { token: currentToken() })
      .then((settings) => setBranding({ legalName: settings.legalName, logoKey: settings.logoKey }))
      .catch(() => setBranding(null))

    const loadUnread = () =>
      unreadCount(currentToken())
        .then((body) => setUnread(body.count))
        .catch(() => setUnread(0))

    void loadUnread()
    const timer = window.setInterval(() => void loadUnread(), 60_000)

    return () => window.clearInterval(timer)
  }, [])

  const isAdministrator = profile.roles.includes('administrator')
  const canAssign = profile.roles.some((role) =>
    role === 'rh_manager' || role === 'direction' || role === 'administrator',
  )
  const canHealth = profile.roles.some((role) =>
    role === 'rh_manager' || role === 'administrator',
  )
  const canTimes = profile.roles.some((role) =>
    role === 'recruiter' ||
    role === 'rh_manager' ||
    role === 'direction' ||
    role === 'administrator',
  )
  const isClient = profile.roles.includes('client')
  const canPlace = isClient || canTimes

  const navigation: NavArea[] = [
    { folio: '01', label: t('Inicio', 'Home'), to: '/', exact: true, primary: true },
    { folio: '02', label: t('Solicitudes', 'Requests'), to: '/solicitudes', primary: true },
    { folio: '03', label: t('Vacantes', 'Vacancies'), to: '/vacantes', primary: true },
    { folio: '04', label: t('Candidatos', 'Candidates'), to: '/candidatos', primary: true },
    { folio: '05', label: t('Entrevistas', 'Interviews'), to: '/entrevistas' },
    { folio: '06', label: t('Catálogos', 'Catalogs'), to: '/catalogos' },
    { folio: '07', label: t('Reportes', 'Reports'), to: '/reportes' },
  ]

  if (canAssign) {
    navigation.push({ folio: '08', label: t('Asignación', 'Assignment'), to: '/asignacion' })
  }

  if (canHealth) {
    navigation.push({ folio: '09', label: t('Salud', 'Health'), to: '/salud' })
  }

  if (canTimes) {
    navigation.push({ folio: '11', label: t('Tiempos', 'Timing'), to: '/tiempos' })
  }

  if (isClient) {
    navigation.push({ folio: '12', label: t('Envíos', 'Submissions'), to: '/clientes' })
  }

  if (canPlace) {
    navigation.push({ folio: '13', label: t('Colocaciones', 'Placements'), to: '/colocaciones' })
  }

  if (isAdministrator) {
    navigation.push({ folio: '10', label: t('Administración', 'Administration'), to: '/administracion' })
  }

  navigation.push(
    { folio: '', label: t('Notificaciones', 'Notifications'), to: '/notificaciones', rail: false },
    { folio: '', label: t('Seguridad', 'Security'), to: '/seguridad', rail: false },
  )

  const primaryAreas = navigation.filter((area) => area.primary)
  const railAreas = navigation.filter((area) => area.rail !== false)
  const activeArea = navigation
    .filter((area) => isAreaActive(location.pathname, area))
    .sort((left, right) => right.to.length - left.to.length)[0] ?? null
  const moreActive = activeArea === null || !activeArea.primary
  const appbarFolio = activeArea?.folio || '05'
  const appbarTitle = activeArea?.label ?? t('Más', 'More')
  const tenantName = branding?.legalName ?? version?.tenant ?? 'cantera'

  const moreGroups: NavGroup[] = [
    { title: t('Operación', 'Operation'), folios: ['05', '07', '11', '08', '13', '12'] },
    { title: t('Catálogos', 'Catalogs'), folios: ['06'] },
    { title: t('Administración', 'Administration'), folios: ['10', '09'] },
  ]

  return (
    <div className="shell">
      <a className="shell__skip" href="#contenido">
        {t('Saltar al contenido', 'Skip to content')}
      </a>

      <nav className="rail" aria-label={t('Áreas', 'Areas')}>
        {branding?.logoKey ? (
          <img className="rail__logo" src={branding.logoKey} alt="" />
        ) : null}
        <p className="rail__tenant mono">{tenantName}</p>

        <ol className="rail__list">
          {railAreas.map((area) => (
            <li key={area.to}>
              <NavLink
                to={area.to}
                end={area.exact}
                className={({ isActive }) => (isActive ? 'rail__item rail__item--active' : 'rail__item')}
              >
                <span className="rail__folio mono" aria-hidden="true">
                  {area.folio}
                </span>
                <span>{area.label}</span>
              </NavLink>
            </li>
          ))}
        </ol>

        {version ? <p className="rail__version mono">v{version.version}</p> : null}
      </nav>

      <div className="workspace">
        <header className="mobilebar">
          <div className="mobilebar__top">
            <span className="mobilebar__folio mono" aria-hidden="true">
              {appbarFolio}
            </span>
            <div className="mobilebar__id">
              <p className="mobilebar__title">{appbarTitle}</p>
              <p className="mobilebar__sub">{tenantName}</p>
            </div>
            <button
              type="button"
              className="mobilebar__account"
              onClick={moreOpen ? closeMore : openMore}
              aria-label={t('Abrir el índice de áreas', 'Open the area index')}
              aria-expanded={moreOpen}
              aria-haspopup="dialog"
              aria-controls={moreOpen ? 'more-sheet' : undefined}
            >
              <span className="mobilebar__initials mono">{initials(profile.fullName)}</span>
              {unread > 0 ? <span className="mobilebar__badge mono">{unread}</span> : null}
            </button>
          </div>
          <GlobalSearch
            id="mobile-search"
            placeholder={t('Buscar folio, persona o vacante', 'Search reference, person or vacancy')}
          />
        </header>

        <header className="topbar">
          <div className="topbar__identity">
            <p className="topbar__name">{profile.fullName}</p>
            <p className="meta">
              {profile.email}
              {profile.roles.length > 0
                ? ` · ${profile.roles.map(roleLabel).join(', ')}`
                : ` · ${t('sin rol asignado', 'no role assigned')}`}
            </p>
          </div>
          <GlobalSearch />
          <LanguageSwitch />
          <Link className="button button--quiet" to="/notificaciones">
            <span className="button__label">
              {t('Notificaciones', 'Notifications')}
              {unread > 0 ? ` · ${unread}` : ''}
            </span>
          </Link>
          <Link className="button button--quiet" to="/seguridad">
            <span className="button__label">{t('Seguridad', 'Security')}</span>
          </Link>
          <Button variant="quiet" onClick={onSignedOut}>
            {t('Salir', 'Sign out')}
          </Button>
        </header>

        <main className="sheet" id="contenido">
          <Suspense
            fallback={
              <div className="sheet-loading" aria-busy="true">
                <span className="skeleton skeleton--field" />
                <span className="skeleton skeleton--field" />
              </div>
            }
          >
            <Outlet />
          </Suspense>
        </main>
      </div>

      <nav className="tabbar" aria-label={t('Destinos principales', 'Primary destinations')}>
        {primaryAreas.map((area) => (
          <NavLink
            key={area.to}
            to={area.to}
            end={area.exact}
            className={({ isActive }) => (isActive ? 'tabbar__item tabbar__item--active' : 'tabbar__item')}
          >
            <span className="tabbar__folio mono" aria-hidden="true">
              {area.folio}
            </span>
            <span className="tabbar__label">{area.label}</span>
          </NavLink>
        ))}
        <button
          type="button"
          className={moreActive ? 'tabbar__item tabbar__item--active' : 'tabbar__item'}
          onClick={moreOpen ? closeMore : openMore}
          aria-expanded={moreOpen}
          aria-haspopup="dialog"
          aria-controls={moreOpen ? 'more-sheet' : undefined}
        >
          <span className="tabbar__folio mono" aria-hidden="true">
            {moreActive ? appbarFolio : '05'}
          </span>
          <span className="tabbar__label">{t('Más', 'More')}</span>
        </button>
      </nav>

      {moreOpen ? (
        <div className="more-overlay" role="presentation" onClick={closeMore}>
          <section
            className="more"
            id="more-sheet"
            role="dialog"
            aria-modal="true"
            aria-labelledby="more-title"
            onClick={(event) => event.stopPropagation()}
          >
            <header className="more__head">
              <div>
                <p className="more__eyebrow">{t('Índice de áreas', 'Area index')}</p>
                <h2 id="more-title">{t('Más', 'More')}</h2>
              </div>
              <button ref={closeRef} type="button" className="more__close" onClick={closeMore}>
                {t('Cerrar', 'Close')}
              </button>
            </header>

            {moreGroups.map((group) => {
              const rows = group.folios
                .map((folio) => navigation.find((area) => area.folio === folio))
                .filter((area): area is NavArea => Boolean(area))

              if (rows.length === 0) {
                return null
              }

              return (
                <div className="more__group" key={group.title}>
                  <p className="more__group-title">{group.title}</p>
                  {rows.map((area) => {
                    const current = isAreaActive(location.pathname, area)

                    return (
                      <Link
                        key={area.to}
                        to={area.to}
                        className={current ? 'more__row more__row--current' : 'more__row'}
                      >
                        <span className="more__folio mono" aria-hidden="true">
                          {area.folio}
                        </span>
                        <span className="more__label">{area.label}</span>
                        {current ? (
                          <span className="more__flag">{t('Actual', 'Current')}</span>
                        ) : (
                          <span className="more__chev" aria-hidden="true" />
                        )}
                      </Link>
                    )
                  })}
                </div>
              )
            })}

            <div className="more__group">
              <p className="more__group-title">{t('Cuenta', 'Account')}</p>
              <p className="more__who mono">{profile.fullName} · {profile.email}</p>
              <div className="more__account">
                <Link to="/notificaciones" className="more__cell">
                  <span>{t('Notificaciones', 'Notifications')}</span>
                  {unread > 0 ? <span className="more__count mono">{unread}</span> : null}
                </Link>
                <Link to="/seguridad" className="more__cell">
                  <span>{t('Seguridad', 'Security')}</span>
                </Link>
                <div className="more__cell more__cell--lang">
                  <LanguageSwitch />
                </div>
                <button
                  type="button"
                  className="more__cell more__cell--sign"
                  onClick={() => {
                    closeMore()
                    onSignedOut()
                  }}
                >
                  {t('Salir', 'Sign out')}
                </button>
              </div>
            </div>
          </section>
        </div>
      ) : null}
    </div>
  )
}
