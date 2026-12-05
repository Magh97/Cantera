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
          <h1>Asignación</h1>
          <p className="meta">
            Las solicitudes aprobadas que esperan reclutador y la carga de cada uno. La fecha
            objetivo marca lo que ya venció.
          </p>
        </div>
      </header>

      {failure ? <ErrorNotice failure={failure} message="No se pudo leer la asignación." /> : null}

      <section className="panel" aria-labelledby="cola-titulo">
        <h2 id="cola-titulo">Sin asignar</h2>

        {queue.length === 0 ? (
          <p className="empty">No hay solicitudes aprobadas esperando reclutador.</p>
        ) : (
          <table className="table">
            <thead>
              <tr>
                <th>Unidad</th>
                <th>Puesto</th>
                <th>Fecha objetivo</th>
                <th>Estado</th>
                <th>Reclutador</th>
              </tr>
            </thead>
            <tbody>
              {queue.map((row) => (
                <tr key={row.requestId}>
                  <td>{row.unitName}</td>
                  <td>{row.positionTitle}</td>
                  <td>{row.targetStartDate ?? 'Sin fecha'}</td>
                  <td>{row.overdue ? <span className="tag">Vencida</span> : 'En tiempo'}</td>
                  <td>
                    <select
                      className="field__input"
                      aria-label={`Asignar ${row.positionTitle}`}
                      defaultValue=""
                      disabled={busy}
                      onChange={(event) => void assign(row, event.target.value)}
                    >
                      <option value="">Elegir reclutador</option>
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
          </table>
        )}
      </section>

      <section className="panel" aria-labelledby="carga-titulo">
        <h2 id="carga-titulo">Carga por reclutador</h2>

        {load.length === 0 ? (
          <p className="empty">Todavía no hay solicitudes asignadas.</p>
        ) : (
          <table className="table">
            <thead>
              <tr>
                <th>Reclutador</th>
                <th>Asignadas</th>
                <th>Vencidas</th>
                <th>Días promedio</th>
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
          </table>
        )}
      </section>
    </article>
  )
}
