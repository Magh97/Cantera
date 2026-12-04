import { NavLink } from 'react-router'

/** The two faces of the area: what arrived, and who already exists. */
export function CandidatesNav() {
  return (
    <div className="modes" role="navigation" aria-label="Candidatos">
      <NavLink
        to="/candidatos"
        end
        className={({ isActive }) => (isActive ? 'modes__item modes__item--active' : 'modes__item')}
      >
        Cola de recepciones
      </NavLink>
      <NavLink
        to="/candidatos/buscar"
        className={({ isActive }) => (isActive ? 'modes__item modes__item--active' : 'modes__item')}
      >
        Búsqueda
      </NavLink>
    </div>
  )
}
