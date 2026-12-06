import { useCallback, useEffect, useState } from 'react'
import { Link } from 'react-router'
import { ApiFailure } from '../../api/client'
import {
  attendHealthProcedure,
  candidateHealth,
  downloadHealthExport,
  healthAccessLog,
  listHealthProcedures,
  updateHealthProcedure,
  type CandidateHealth,
  type HealthAccessEntry,
  type HealthProcedureView,
} from '../../api/health'
import { currentToken, signedInProfile } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { dateTime } from '../../i18n/labels'

/**
 * V2-039. The Salud tab of the candidate: the answers, the procedures the rules opened, the
 * attention with its note and the access log. Opening the tab is itself a read, so the log shows it
 * as soon as the answer list loads; the dashboard and the export live one click away.
 */
export function CandidateHealthPanel({ candidateId }: { candidateId: string }) {
  const [health, setHealth] = useState<CandidateHealth | null>(null)
  const [procedures, setProcedures] = useState<HealthProcedureView[]>([])
  const [log, setLog] = useState<HealthAccessEntry[]>([])
  const [notes, setNotes] = useState<Record<string, string>>({})
  const [failure, setFailure] = useState<ApiFailure | null>(null)
  const [busy, setBusy] = useState<string | null>(null)

  const refresh = useCallback(async () => {
    const token = currentToken()
    const [nextHealth, nextProcedures, nextLog] = await Promise.all([
      candidateHealth(token, candidateId, 'Salud en la ficha del candidato'),
      listHealthProcedures(token, { candidateId }),
      healthAccessLog(token, candidateId),
    ])

    setHealth(nextHealth)
    setProcedures(nextProcedures)
    setLog(nextLog)
  }, [candidateId])

  useEffect(() => {
    let alive = true

    refresh().catch((error) => alive && setFailure(error instanceof ApiFailure ? error : null))

    return () => {
      alive = false
    }
  }, [refresh])

  async function run(id: string, action: () => Promise<unknown>) {
    setBusy(id)
    setFailure(null)

    try {
      await action()
      await refresh()
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    } finally {
      setBusy(null)
    }
  }

  function assign(id: string) {
    const profile = signedInProfile()

    if (!profile) {
      return
    }

    void run(id, () => updateHealthProcedure(currentToken(), id, { assignedTo: profile.id }))
  }

  function note(id: string) {
    const text = notes[id]?.trim() ?? ''

    if (text.length === 0) {
      return
    }

    void run(id, async () => {
      await updateHealthProcedure(currentToken(), id, { notes: text })
      setNotes((current) => ({ ...current, [id]: '' }))
    })
  }

  function attend(id: string) {
    const text = notes[id]?.trim() ?? ''

    if (text.length === 0) {
      return
    }

    void run(id, async () => {
      await attendHealthProcedure(currentToken(), id, text)
      setNotes((current) => ({ ...current, [id]: '' }))
    })
  }

  function exportWorkbook() {
    void run('export', () => downloadHealthExport(currentToken()))
  }

  return (
    <>
      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'VALIDATION_FAILED'
              ? 'La nota es obligatoria para atender o registrar el avance.'
              : 'No se pudo completar la operación de salud.'
          }
        />
      ) : null}

      <section className="panel" aria-labelledby="candidate-health-title">
        <div className="page__head">
          <div>
            <h2 id="candidate-health-title">Salud</h2>
            <p className="meta">
              {health?.questionnaireId
                ? `Versión ${health.version} · ${health.submitted ? 'Enviado' : 'Borrador'} · ${
                    health.complete ? 'Completo' : `${health.missingRequired.length} pendientes`
                  }`
                : 'Cargando el expediente de salud…'}
            </p>
          </div>
          <div className="row-actions">
            <Link className="link" to="/salud/tablero">
              Abrir tablero
            </Link>
            <Button variant="quiet" loading={busy === 'export'} onClick={exportWorkbook}>
              Exportar Excel
            </Button>
          </div>
        </div>

        {health && !health.questionnaireId ? (
          <p className="empty">Recursos Humanos no ha publicado el cuestionario de salud.</p>
        ) : null}

        {health?.questionnaireId ? (
          <dl className="facts">
            {health.questions
              .filter((row) => row.visible)
              .map((row) => (
                <div className="facts__row" key={row.question.id}>
                  <dt className="meta">{row.question.text}</dt>
                  <dd>{AnswerText(row)}</dd>
                </div>
              ))}
          </dl>
        ) : null}
      </section>

      <section className="panel" aria-labelledby="candidate-procedures-title">
        <h2 id="candidate-procedures-title">Procedimientos</h2>

        {procedures.length === 0 ? (
          <p className="meta">Una respuesta no ha abierto procedimientos.</p>
        ) : (
          <table className="table">
            <thead>
              <tr>
                <th scope="col">Regla</th>
                <th scope="col">Prioridad</th>
                <th scope="col">Estado</th>
                <th scope="col">Responsable</th>
                <th scope="col">Nota y acciones</th>
              </tr>
            </thead>
            <tbody>
              {procedures.map((procedure) => (
                <tr key={procedure.id}>
                  <td>
                    <p>{procedure.ruleName}</p>
                    <p className="meta">{procedure.alertText ?? procedure.procedureKey}</p>
                  </td>
                  <td>
                    <span className={procedure.priority === 'high' ? 'chip chip--paused' : 'chip'}>
                      {priority(procedure.priority)}
                    </span>
                  </td>
                  <td>
                    {procedure.status === 'attended' ? (
                      <>
                        <span className="chip chip--open">Atendido</span>
                        <p className="meta">
                          {procedure.attendedByName ?? 'RH'} ·{' '}
                          {procedure.attendedAt ? dateTime(procedure.attendedAt) : ''}
                        </p>
                      </>
                    ) : (
                      <span className="chip chip--paused">Pendiente</span>
                    )}
                  </td>
                  <td>{procedure.assignedToName ?? 'Sin asignar'}</td>
                  <td>
                    {procedure.notes ? <p className="meta">{procedure.notes}</p> : null}
                    {procedure.status === 'open' ? (
                      <div className="health-attend">
                        <label className="field__label" htmlFor={`note-${procedure.id}`}>
                          Nota de atención
                        </label>
                        <input
                          id={`note-${procedure.id}`}
                          className="field__input"
                          value={notes[procedure.id] ?? ''}
                          onChange={(event) =>
                            setNotes((current) => ({ ...current, [procedure.id]: event.target.value }))
                          }
                          disabled={busy === procedure.id}
                        />
                        <div className="row-actions">
                          <button
                            type="button"
                            className="link"
                            disabled={busy === procedure.id}
                            onClick={() => assign(procedure.id)}
                          >
                            Asignarme
                          </button>
                          <button
                            type="button"
                            className="link"
                            disabled={busy === procedure.id}
                            onClick={() => note(procedure.id)}
                          >
                            Guardar nota
                          </button>
                          <Button
                            loading={busy === procedure.id}
                            disabled={(notes[procedure.id]?.trim() ?? '').length === 0}
                            onClick={() => attend(procedure.id)}
                          >
                            Atender
                          </Button>
                        </div>
                      </div>
                    ) : null}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </section>

      <section className="panel" aria-labelledby="candidate-access-title">
        <h2 id="candidate-access-title">Bitácora de lectura</h2>
        <p className="meta">Cada consulta de salud deja quién, con qué motivo y cuándo.</p>

        {log.length === 0 ? (
          <p className="empty">Todavía no hay lecturas registradas.</p>
        ) : (
          <table className="table">
            <thead>
              <tr>
                <th scope="col">Actor</th>
                <th scope="col">Motivo</th>
                <th scope="col">Cuándo</th>
              </tr>
            </thead>
            <tbody>
              {log.map((entry) => (
                <tr key={entry.id}>
                  <td>{entry.actorName ?? 'Sistema'}</td>
                  <td>{entry.purpose}</td>
                  <td className="mono">{dateTime(entry.occurredAt)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </section>
    </>
  )
}

function AnswerText(row: CandidateHealth['questions'][number]): string {
  const draft = row.answer

  if (!draft) {
    return 'Sin respuesta'
  }

  if (row.question.kind === 'single_choice') {
    return row.question.options.find((option) => option.id === draft.optionId)?.label ?? 'Sin respuesta'
  }

  if (row.question.kind === 'boolean') {
    return draft.booleanValue === true ? 'Sí' : draft.booleanValue === false ? 'No' : 'Sin respuesta'
  }

  if (row.question.kind === 'number') {
    return draft.numberValue != null ? String(draft.numberValue) : 'Sin respuesta'
  }

  return draft.textValue?.trim() || 'Sin respuesta'
}

function priority(value: string): string {
  switch (value) {
    case 'high':
      return 'Alta'
    case 'low':
      return 'Baja'
    default:
      return 'Media'
  }
}
