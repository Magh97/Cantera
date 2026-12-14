import { useEffect, useState } from 'react'
import { Link, useParams } from 'react-router'
import { ApiFailure } from '../../api/client'
import { getEmployee, listEmployees, type Employee } from '../../api/employees'
import { listActivePositions, type PositionOption } from '../../api/catalogs'
import { currentToken } from '../../api/session'
import { ErrorNotice } from '../../components/ErrorNotice'
import { Table } from '../../components/Table'
import { dateTime } from '../../i18n/labels'
import { t } from '../../i18n/language'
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
        <ErrorNotice
          failure={failure}
          message={t('No se pudo leer el registro del empleado.', 'The employee record could not be read.')}
        />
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
          <span className="button__label">{t('Volver al personal', 'Back to staff')}</span>
        </Link>
      </header>

      <CatalogsNav />

      {employee.status === 'terminated' ? (
        <p className="note">
          {t(
            `Baja registrada el ${employee.terminationDate}. El puesto quedó libre y el histórico de sus aprobaciones se conserva.`,
            `Termination recorded on ${employee.terminationDate}. The position was left open and the history of its approvals is kept.`,
          )}
        </p>
      ) : null}

      <dl className="facts">
        <div>
          <dt>{t('Puesto', 'Position')}</dt>
          <dd>{position?.title ?? '—'}</dd>
        </div>
        <div>
          <dt>{t('Jefe directo', 'Direct manager')}</dt>
          <dd>{manager?.fullName ?? t('Se deriva de la línea de reporte', 'Derived from the reporting line')}</dd>
        </div>
        <div>
          <dt>{t('Correo', 'Email')}</dt>
          <dd>{employee.workEmail ?? '—'}</dd>
        </div>
        <div>
          <dt>{t('Fecha de alta', 'Hire date')}</dt>
          <dd className="mono">{employee.hireDate}</dd>
        </div>
        <div>
          <dt>{t('Estado', 'Status')}</dt>
          <dd>{employee.status === 'active' ? t('Activo', 'Active') : t('Baja', 'Terminated')}</dd>
        </div>
      </dl>

      {employee.history.length > 0 ? (
        <section className="panel" aria-labelledby="history-title">
          <h2 id="history-title">{t('Historial de puesto y unidad', 'Position and unit history')}</h2>
          <Table>
            <caption className="visually-hidden">
              {t('Cambios de puesto y unidad del empleado', "The employee's position and unit changes")}
            </caption>
            <thead>
              <tr>
                <th scope="col">{t('Fecha', 'Date')}</th>
                <th scope="col">{t('Puesto anterior', 'Previous position')}</th>
                <th scope="col">{t('Puesto nuevo', 'New position')}</th>
                <th scope="col">{t('Unidad anterior', 'Previous unit')}</th>
                <th scope="col">{t('Unidad nueva', 'New unit')}</th>
                <th scope="col">{t('Actor', 'Actor')}</th>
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
          </Table>
        </section>
      ) : null}
    </article>
  )
}
