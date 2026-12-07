import { useEffect, useState } from 'react'
import { NavLink, Outlet, Link } from 'react-router'
import { apiRequest } from '../api/client'
import { unreadCount } from '../api/notifications'
import { currentToken, type Profile } from '../api/session'
import { Button } from '../components/Button'
import { roleLabel } from '../i18n/labels'

const areas = [
  { folio: '01', label: 'Inicio', to: '/' },
  { folio: '02', label: 'Solicitudes', to: '/solicitudes' },
  { folio: '03', label: 'Vacantes', to: '/vacantes' },
  { folio: '04', label: 'Candidatos', to: '/candidatos' },
  { folio: '05', label: 'Entrevistas', to: '/entrevistas' },
  { folio: '06', label: 'Catálogos', to: '/catalogos' },
  { folio: '07', label: 'Reportes', to: '/reportes' },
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
        Saltar al contenido
      </a>

      <nav className="rail" aria-label="Áreas">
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
                <span>Asignación</span>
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
                <span>Salud</span>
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
                <span>Tiempos</span>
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
                <span>Envíos</span>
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
                <span>Colocaciones</span>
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
                <span>Administración</span>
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
              {profile.roles.length > 0 ? ` · ${profile.roles.map(roleLabel).join(', ')}` : ' · sin rol asignado'}
            </p>
          </div>
          <Link className="button button--quiet" to="/notificaciones">
            <span className="button__label">
              Notificaciones{unread > 0 ? ` · ${unread}` : ''}
            </span>
          </Link>
          <Link className="button button--quiet" to="/seguridad">
            <span className="button__label">Seguridad</span>
          </Link>
          <Button variant="quiet" onClick={onSignedOut}>
            Salir
          </Button>
        </header>

        <main className="sheet" id="contenido">
          <Outlet />
        </main>
      </div>
    </div>
  )
}
