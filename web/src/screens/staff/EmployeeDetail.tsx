import { useEffect, useState } from 'react'
import { Link, useParams } from 'react-router'
import { ApiFailure } from '../../api/client'
import { getEmployee, listEmployees, type Employee } from '../../api/employees'
import { listActivePositions, type PositionOption } from '../../api/catalogs'
import { currentToken } from '../../api/session'
import { ErrorNotice } from '../../components/ErrorNotice'
import { dateTime } from '../../i18n/labels'
import { CatalogsNav } from '../catalogs/CatalogsNav'

/**
 * UI.md section 6: assignment, manager and status. A terminated employee shows the banner the
 * specification asks for; the replacement-request link belongs to 0.1.2, when a request exists.
 */
export function EmployeeDetail() {
  const { id } = useParams()
  const [employee, setEmployee] = useState<Employee | null>(null)
  const [roster, setRoster] = useState<Employee[]>([])
  const [positions, setPositions] = useState<PositionOption[]>([])
  const [failure, setFailure] = useState<ApiFailure | null>(null)

  useEffect(() => {
    if (!id) {
      return
    }

    Promise.all([getEmployee(currentToken(), id), listEmployees(currentToken()), listActivePositions(currentToken())])
      .then(([loaded, all, available]) => {
        setEmployee(loaded)
        setRoster(all)
        setPositions(available)
      })
      .catch((error) => setFailure(error instanceof ApiFailure ? error : null))
  }, [id])

  if (failure) {
    return (
      <article className="page">
        <CatalogsNav />
        <ErrorNotice failure={failure} message="No se pudo leer el registro del empleado." />
      </article>
    )
  }

  if (!employee) {
    return (
      <article className="page" aria-busy="true">
        <CatalogsNav />
        <span className="skeleton skeleton--title" />
        <span className="skeleton skeleton--field" />
      </article>
    )
  }

  const manager = roster.find((candidate) => candidate.id === employee.managerId)
  const position = positions.find((candidate) => candidate.id === employee.positionId)

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>{employee.fullName}</h1>
          <p className="mono meta">{employee.employeeNumber}</p>
        </div>
        <Link className="button button--quiet" to="/catalogos/personal">
          <span className="button__label">Volver al personal</span>
        </Link>
      </header>

      <CatalogsNav />

      {employee.status === 'terminated' ? (
        <p className="note">
          Baja registrada el {employee.terminationDate}. El puesto quedó libre y el histórico de sus
          aprobaciones se conserva.
        </p>
      ) : null}

      <dl className="facts">
        <div>
          <dt>Puesto</dt>
          <dd>{position?.title ?? '—'}</dd>
        </div>
        <div>
          <dt>Jefe directo</dt>
          <dd>{manager?.fullName ?? 'Se deriva de la línea de reporte'}</dd>
        </div>
        <div>
          <dt>Correo</dt>
          <dd>{employee.workEmail ?? '—'}</dd>
        </div>
        <div>
          <dt>Fecha de alta</dt>
          <dd className="mono">{employee.hireDate}</dd>
        </div>
        <div>
          <dt>Estado</dt>
          <dd>{employee.status === 'active' ? 'Activo' : 'Baja'}</dd>
        </div>
      </dl>

      {employee.history.length > 0 ? (
        <section className="panel" aria-labelledby="history-title">
          <h2 id="history-title">Historial de puesto y unidad</h2>
          <table className="table">
            <caption className="visually-hidden">Cambios de puesto y unidad del empleado</caption>
            <thead>
              <tr>
                <th scope="col">Fecha</th>
                <th scope="col">Puesto anterior</th>
                <th scope="col">Puesto nuevo</th>
                <th scope="col">Unidad anterior</th>
                <th scope="col">Unidad nueva</th>
                <th scope="col">Actor</th>
              </tr>
            </thead>
            <tbody>
              {employee.history.map((entry) => (
                <tr key={entry.id}>
                  <td className="mono">{dateTime(entry.occurredAt)}</td>
                  <td>{entry.fromPosition ?? '—'}</td>
                  <td>{entry.toPosition ?? '—'}</td>
                  <td>{entry.fromUnit ?? '—'}</td>
                  <td>{entry.toUnit ?? '—'}</td>
                  <td>{entry.actorName ?? entry.actorRole ?? '—'}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </section>
      ) : null}
    </article>
  )
}
