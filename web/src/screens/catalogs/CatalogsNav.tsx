import { NavLink } from 'react-router'

const catalogs = [
  { to: '/catalogos', label: 'Plantillas de puesto', end: true },
  { to: '/catalogos/canales', label: 'Canales', end: false },
  { to: '/catalogos/publicacion', label: 'Publicación', end: false },
  { to: '/catalogos/documentos', label: 'Tipos de documento', end: false },
  { to: '/catalogos/contratos', label: 'Contratos', end: false },
  { to: '/catalogos/cuestionarios', label: 'Cuestionarios', end: false },
  { to: '/catalogos/personal', label: 'Personal', end: false },
  { to: '/catalogos/organizacion', label: 'Organización', end: false },
  { to: '/catalogos/organigrama', label: 'Organigrama', end: false },
  { to: '/catalogos/aprobadores', label: 'Aprobadores', end: false },
]

/** The six catalogues share one area; this strip is how a person moves between them. */
export function CatalogsNav() {
  return (
    <nav className="tabs" aria-label="Catálogos">
      {catalogs.map((catalog) => (
        <NavLink
          key={catalog.to}
          to={catalog.to}
          end={catalog.end}
          className={({ isActive }) => (isActive ? 'tabs__item tabs__item--active' : 'tabs__item')}
        >
          {catalog.label}
        </NavLink>
      ))}
    </nav>
  )
}

