import { useEffect, useState } from 'react'
import { NavLink, Outlet, Link } from 'react-router'
import { apiRequest } from '../api/client'
import { unreadCount } from '../api/notifications'
import { currentToken, type Profile } from '../api/session'
import { Button } from '../components/Button'
import { LanguageSwitch } from '../components/LanguageSwitch'
import { roleLabel } from '../i18n/labels'
import { t } from '../i18n/language'

const areas = [
  { folio: '01', label: t('Inicio', 'Home'), to: '/' },
  { folio: '02', label: t('Solicitudes', 'Requests'), to: '/solicitudes' },
  { folio: '03', label: t('Vacantes', 'Vacancies'), to: '/vacantes' },
  { folio: '04', label: t('Candidatos', 'Candidates'), to: '/candidatos' },
  { folio: '05', label: t('Entrevistas', 'Interviews'), to: '/entrevistas' },
  { folio: '06', label: t('Catálogos', 'Catalogs'), to: '/catalogos' },
  { folio: '07', label: t('Reportes', 'Reports'), to: '/reportes' },
]

interface Version {
  tenant: string
  version: string
}

interface Branding {
  legalName: string
  logoKey: string | null
}

/**
 * UI.md section 1. The rail is numbered like a table of contents because the number is
 * the folio prefix of the area. Administration only appears when the account can use it:
 * a control the user cannot use is not rendered.
 */
export function AppShell({ profile, onSignedOut }: { profile: Profile; onSignedOut: () => void }) {
  const [version, setVersion] = useState<Version | null>(null)
  const [branding, setBranding] = useState<Branding | null>(null)
  const [unread, setUnread] = useState(0)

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

  return (
    <div className="shell">
      <a className="shell__skip" href="#contenido">
        {t('Saltar al contenido', 'Skip to content')}
      </a>

      <nav className="rail" aria-label={t('Áreas', 'Areas')}>
        {branding?.logoKey ? (
          <img className="rail__logo" src={branding.logoKey} alt="" />
        ) : null}
        <p className="rail__tenant mono">{branding?.legalName ?? version?.tenant ?? 'cantera'}</p>

        <ol className="rail__list">
          {areas.map((area) => (
            <li key={area.to}>
              <NavLink
                to={area.to}
                end={area.to === '/'}
                className={({ isActive }) => (isActive ? 'rail__item rail__item--active' : 'rail__item')}
              >
                <span className="rail__folio mono" aria-hidden="true">
                  {area.folio}
                </span>
                <span>{area.label}</span>
              </NavLink>
            </li>
          ))}

          {canAssign ? (
            <li>
              <NavLink
                to="/asignacion"
                className={({ isActive }) => (isActive ? 'rail__item rail__item--active' : 'rail__item')}
              >
                <span className="rail__folio mono" aria-hidden="true">
                  08
                </span>
                <span>{t('Asignación', 'Assignment')}</span>
              </NavLink>
            </li>
          ) : null}

          {canHealth ? (
            <li>
              <NavLink
                to="/salud"
                className={({ isActive }) => (isActive ? 'rail__item rail__item--active' : 'rail__item')}
              >
                <span className="rail__folio mono" aria-hidden="true">
                  09
                </span>
                <span>{t('Salud', 'Health')}</span>
              </NavLink>
            </li>
          ) : null}

          {canTimes ? (
            <li>
              <NavLink
                to="/tiempos"
                className={({ isActive }) => (isActive ? 'rail__item rail__item--active' : 'rail__item')}
              >
                <span className="rail__folio mono" aria-hidden="true">
                  11
                </span>
                <span>{t('Tiempos', 'Timing')}</span>
              </NavLink>
            </li>
          ) : null}

          {isClient ? (
            <li>
              <NavLink
                to="/clientes"
                className={({ isActive }) => (isActive ? 'rail__item rail__item--active' : 'rail__item')}
              >
                <span className="rail__folio mono" aria-hidden="true">
                  12
                </span>
                <span>{t('Envíos', 'Submissions')}</span>
              </NavLink>
            </li>
          ) : null}

          {canPlace ? (
            <li>
              <NavLink
                to="/colocaciones"
                className={({ isActive }) => (isActive ? 'rail__item rail__item--active' : 'rail__item')}
              >
                <span className="rail__folio mono" aria-hidden="true">
                  13
                </span>
                <span>{t('Colocaciones', 'Placements')}</span>
              </NavLink>
            </li>
          ) : null}

          {isAdministrator ? (
            <li>
              <NavLink
                to="/administracion"
                className={({ isActive }) => (isActive ? 'rail__item rail__item--active' : 'rail__item')}
              >
                <span className="rail__folio mono" aria-hidden="true">
                  10
                </span>
                <span>{t('Administración', 'Administration')}</span>
              </NavLink>
            </li>
          ) : null}
        </ol>

        {version ? <p className="rail__version mono">v{version.version}</p> : null}
      </nav>

      <div className="workspace">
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
          <Outlet />
        </main>
      </div>
    </div>
  )
}
