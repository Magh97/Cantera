import { NavLink } from 'react-router'
import { t } from '../../i18n/language'

/** The two faces of the area: what arrived, and who already exists. */
export function CandidatesNav() {
  return (
    <div className="modes" role="navigation" aria-label={t('Candidatos', 'Candidates')}>
      <NavLink
        to="/candidatos"
        end
        className={({ isActive }) => (isActive ? 'modes__item modes__item--active' : 'modes__item')}
      >
        {t('Cola de recepciones', 'Intake queue')}
      </NavLink>
      <NavLink
        to="/candidatos/buscar"
        className={({ isActive }) => (isActive ? 'modes__item modes__item--active' : 'modes__item')}
      >
        {t('Búsqueda', 'Search')}
      </NavLink>
    </div>
  )
}
