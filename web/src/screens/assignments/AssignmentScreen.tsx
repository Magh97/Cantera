import { useEffect, useState } from 'react'
import {
  assignRequest,
  assignmentLoad,
  assignmentQueue,
  recruiterOptions,
  type RecruiterLoad,
  type RecruiterOption,
  type UnassignedRequest,
} from '../../api/assignments'
import { ApiFailure } from '../../api/client'
import { currentToken } from '../../api/session'
import { ErrorNotice } from '../../components/ErrorNotice'
import { Table } from '../../components/Table'
import { t } from '../../i18n/language'

/**
 * V2-008. The Gerente de RH sees the approved requests without a recruiter, assigns one from the
 * row, and reads the load per recruiter. The assignment endpoint is the same one the API exposes;
 * this screen does not invent a second path.
 */
export function AssignmentScreen() {
  const [queue, setQueue] = useState<UnassignedRequest[]>([])
  const [load, setLoad] = useState<RecruiterLoad[]>([])
  const [recruiters, setRecruiters] = useState<RecruiterOption[]>([])
  const [failure, setFailure] = useState<ApiFailure | null>(null)
  const [busy, setBusy] = useState(false)

  function refresh() {
    Promise.all([
      assignmentQueue(currentToken()),
      assignmentLoad(currentToken()),
      recruiterOptions(currentToken()),
    ])
      .then(([nextQueue, nextLoad, nextRecruiters]) => {
        setQueue(nextQueue)
        setLoad(nextLoad)
        setRecruiters(nextRecruiters)
      })
      .catch((error) => setFailure(error instanceof ApiFailure ? error : null))
  }

  useEffect(refresh, [])

  async function assign(row: UnassignedRequest, recruiterUserId: string) {
    if (!recruiterUserId) {
      return
    }

    setBusy(true)
    setFailure(null)

    try {
      await assignRequest(currentToken(), row.requestId, recruiterUserId, 'Asignada desde la cola')
      refresh()
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    } finally {
      setBusy(false)
    }
  }

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>{t('Asignación', 'Assignment')}</h1>
          <p className="meta">
            {t(
              'Las solicitudes aprobadas que esperan reclutador y la carga de cada uno. La fecha objetivo marca lo que ya venció.',
              'The approved requests awaiting a recruiter and each one’s load. The target date marks what is already overdue.',
            )}
          </p>
        </div>
      </header>

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={t('No se pudo leer la asignación.', 'The assignment could not be read.')}
        />
      ) : null}

      <section className="panel" aria-labelledby="cola-titulo">
        <h2 id="cola-titulo">{t('Sin asignar', 'Unassigned')}</h2>

        {queue.length === 0 ? (
          <p className="empty">
            {t('No hay solicitudes aprobadas esperando reclutador.', 'There are no approved requests awaiting a recruiter.')}
          </p>
        ) : (
          <Table>
            <thead>
              <tr>
                <th>{t('Unidad', 'Unit')}</th>
                <th>{t('Puesto', 'Position')}</th>
                <th>{t('Fecha objetivo', 'Target date')}</th>
                <th>{t('Estado', 'Status')}</th>
                <th>{t('Reclutador', 'Recruiter')}</th>
              </tr>
            </thead>
            <tbody>
              {queue.map((row) => (
                <tr key={row.requestId}>
                  <td>{row.unitName}</td>
                  <td>{row.positionTitle}</td>
                  <td>{row.targetStartDate ?? t('Sin fecha', 'No date')}</td>
                  <td>
                    {row.overdue ? (
                      <span className="tag">{t('Vencida', 'Overdue')}</span>
                    ) : (
                      t('En tiempo', 'On time')
                    )}
                  </td>
                  <td>
                    <select
                      className="field__input"
                      aria-label={t(`Asignar ${row.positionTitle}`, `Assign ${row.positionTitle}`)}
                      defaultValue=""
                      disabled={busy}
                      onChange={(event) => void assign(row, event.target.value)}
                    >
                      <option value="">{t('Elegir reclutador', 'Choose recruiter')}</option>
                      {recruiters.map((recruiter) => (
                        <option key={recruiter.id} value={recruiter.id}>
                          {recruiter.fullName}
                        </option>
                      ))}
                    </select>
                  </td>
                </tr>
              ))}
            </tbody>
          </Table>
        )}
      </section>

      <section className="panel" aria-labelledby="carga-titulo">
        <h2 id="carga-titulo">{t('Carga por reclutador', 'Load per recruiter')}</h2>

        {load.length === 0 ? (
          <p className="empty">{t('Todavía no hay solicitudes asignadas.', 'There are no assigned requests yet.')}</p>
        ) : (
          <Table>
            <thead>
              <tr>
                <th>{t('Reclutador', 'Recruiter')}</th>
                <th>{t('Asignadas', 'Assigned')}</th>
                <th>{t('Vencidas', 'Overdue')}</th>
                <th>{t('Días promedio', 'Average days')}</th>
              </tr>
            </thead>
            <tbody>
              {load.map((row) => (
                <tr key={row.userId}>
                  <td>
                    {row.fullName}
                    <span className="meta"> · {row.email}</span>
                  </td>
                  <td>{row.assigned}</td>
                  <td>{row.overdue}</td>
                  <td>{row.averageDays}</td>
                </tr>
              ))}
            </tbody>
          </Table>
        )}
      </section>
    </article>
  )
}
