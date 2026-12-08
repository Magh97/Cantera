import { NavLink } from 'react-router'
import { t } from '../../i18n/language'

const catalogs = [
  { to: '/catalogos', label: t('Plantillas de puesto', 'Job templates'), end: true },
  { to: '/catalogos/canales', label: t('Canales', 'Channels'), end: false },
  { to: '/catalogos/publicacion', label: t('Publicación', 'Publication'), end: false },
  { to: '/catalogos/documentos', label: t('Tipos de documento', 'Document types'), end: false },
  { to: '/catalogos/contratos', label: t('Contratos', 'Contracts'), end: false },
  { to: '/catalogos/cuestionarios', label: t('Cuestionarios', 'Questionnaires'), end: false },
  { to: '/catalogos/personal', label: t('Personal', 'Staff'), end: false },
  { to: '/catalogos/organizacion', label: t('Organización', 'Organization'), end: false },
  { to: '/catalogos/organigrama', label: t('Organigrama', 'Org chart'), end: false },
  { to: '/catalogos/aprobadores', label: t('Aprobadores', 'Approvers'), end: false },
]

/** The six catalogues share one area; this strip is how a person moves between them. */
export function CatalogsNav() {
  return (
    <nav className="tabs" aria-label={t('Catálogos', 'Catalogs')}>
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
