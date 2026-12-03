import { useEffect, useMemo, useState } from 'react'
import { Link } from 'react-router'
import { ApiFailure } from '../../api/client'
import { listEmployees, type Employee } from '../../api/employees'
import { listActivePositions, type PositionOption } from '../../api/catalogs'
import { currentToken } from '../../api/session'
import { ErrorNotice } from '../../components/ErrorNotice'
import { CatalogsNav } from '../catalogs/CatalogsNav'

/**
 * UI.md section 6. The search is over the loaded roster: the list is a catalogue, not a feed, and
 * filtering the page the person already has is faster than a round trip per keystroke. The API's
 * own filters (position, unit, status) arrive with the screens that need them.
 */
export function StaffList() {
  const [employees, setEmployees] = useState<Employee[]>([])
  const [positions, setPositions] = useState<PositionOption[]>([])
  const [query, setQuery] = useState('')
  const [failure, setFailure] = useState<ApiFailure | null>(null)
  const [loading, setLoading] = useState(true)

  useEffect(() => {
    Promise.all([listEmployees(currentToken()), listActivePositions(currentToken())])
      .then(([roster, available]) => {
        setEmployees(roster)
        setPositions(available)
      })
      .catch((error) => setFailure(error instanceof ApiFailure ? error : null))
      .finally(() => setLoading(false))
  }, [])

  const byId = useMemo(() => new Map(employees.map((employee) => [employee.id, employee])), [employees])
  const titles = useMemo(() => new Map(positions.map((position) => [position.id, position.title])), [positions])

  const visible = useMemo(() => {
    const needle = query.trim().toLowerCase()

    if (!needle) {
      return employees
    }

    return employees.filter(
      (employee) =>
        employee.fullName.toLowerCase().includes(needle) ||
        employee.employeeNumber.toLowerCase().includes(needle),
    )
  }, [employees, query])

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>Personal</h1>
          <p className="meta">
            Quién trabaja aquí, en qué puesto y de quién depende. Es el roster, no el expediente: no
            guarda sueldos ni identificaciones.
          </p>
        </div>
        <Link className="button button--primary" to="/catalogos/personal/importar">
          <span className="button__label">Importar desde CSV</span>
        </Link>
      </header>

      <CatalogsNav />

      {failure ? <ErrorNotice failure={failure} message="No se pudo leer el personal." /> : null}

      <div className="field">
        <label className="field__label" htmlFor="buscar">
          Buscar por nombre o número
        </label>
        <input
          id="buscar"
          className="field__input"
          value={query}
          onChange={(event) => setQuery(event.target.value)}
          autoComplete="off"
        />
      </div>

      {loading ? (
        <div className="sheet-loading" aria-busy="true">
          <span className="skeleton skeleton--field" />
          <span className="skeleton skeleton--field" />
        </div>
      ) : null}

      {!loading && visible.length === 0 ? (
        <div className="empty">
          <p>
            {employees.length === 0
              ? 'Todavía no hay personal. Importa la plantilla desde un CSV o agrega a la primera persona.'
              : 'Ningún nombre o número coincide con la búsqueda.'}
          </p>
          {employees.length === 0 ? (
            <Link className="button button--quiet" to="/catalogos/personal/importar">
              <span className="button__label">Importar desde CSV</span>
            </Link>
          ) : null}
        </div>
      ) : null}

      {visible.length > 0 ? (
        <table className="table">
          <caption className="visually-hidden">Personal registrado</caption>
          <thead>
            <tr>
              <th scope="col" className="table__number">Número</th>
              <th scope="col">Nombre</th>
              <th scope="col">Puesto</th>
              <th scope="col">Jefe</th>
              <th scope="col">Estado</th>
            </tr>
          </thead>
          <tbody>
            {visible.map((employee) => (
              <tr key={employee.id}>
                <td className="table__number mono">{employee.employeeNumber}</td>
                <td>
                  <Link to={`/catalogos/personal/${employee.id}`}>{employee.fullName}</Link>
                </td>
                <td>{titles.get(employee.positionId) ?? '—'}</td>
                <td>{employee.managerId ? (byId.get(employee.managerId)?.fullName ?? '—') : '—'}</td>
                <td>{employee.status === 'active' ? 'Activo' : 'Baja'}</td>
              </tr>
            ))}
          </tbody>
        </table>
      ) : null}
    </article>
  )
}
