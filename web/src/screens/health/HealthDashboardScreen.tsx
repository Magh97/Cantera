import { useCallback, useEffect, useState } from 'react'
import { Link } from 'react-router'
import { ApiFailure } from '../../api/client'
import {
  downloadHealthExport,
  healthDashboard,
  listHealthRules,
  type HealthDashboard,
  type HealthRule,
} from '../../api/health'
import { currentToken } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'

/**
 * V2-039. The dashboard the Salud tab links to: the totals, the progress per candidate, the answer
 * distribution per question and the rules, with the filters the export repeats. Every number comes
 * from the one snapshot the API computes.
 */
export function HealthDashboardScreen() {
  const [dashboard, setDashboard] = useState<HealthDashboard | null>(null)
  const [rules, setRules] = useState<HealthRule[]>([])
  const [status, setStatus] = useState('')
  const [ruleId, setRuleId] = useState('')
  const [failure, setFailure] = useState<ApiFailure | null>(null)
  const [exporting, setExporting] = useState(false)

  const refresh = useCallback(async () => {
    setDashboard(await healthDashboard(currentToken(), {
      status: status || undefined,
      ruleId: ruleId || undefined,
    }))
  }, [status, ruleId])

  useEffect(() => {
    listHealthRules(currentToken())
      .then(setRules)
      .catch((error) => setFailure(error instanceof ApiFailure ? error : null))
  }, [])

  useEffect(() => {
    let alive = true

    refresh().catch((error) => alive && setFailure(error instanceof ApiFailure ? error : null))

    return () => {
      alive = false
    }
  }, [refresh])

  async function exportWorkbook() {
    setExporting(true)
    setFailure(null)

    try {
      await downloadHealthExport(currentToken(), {
        status: status || undefined,
        ruleId: ruleId || undefined,
      })
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    } finally {
      setExporting(false)
    }
  }

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>Tablero de salud</h1>
          <p className="meta">
            {dashboard?.questionnaireId
              ? `Versión ${dashboard.version} del cuestionario publicado.`
              : 'Sin cuestionario publicado todavía.'}
          </p>
        </div>
        <div className="row-actions">
          <Link className="link" to="/salud">
            Cuestionario y reglas
          </Link>
          <Button variant="quiet" loading={exporting} onClick={exportWorkbook}>
            Exportar Excel
          </Button>
        </div>
      </header>

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'NETWORK_UNREACHABLE'
              ? 'Sin conexión con el servidor.'
              : 'No se pudo leer el tablero de salud.'
          }
        />
      ) : null}

      <div className="inline-fields">
        <div className="field">
          <label className="field__label" htmlFor="health-status">
            Estado del procedimiento
          </label>
          <select
            id="health-status"
            className="field__input"
            value={status}
            onChange={(event) => setStatus(event.target.value)}
          >
            <option value="">Todos</option>
            <option value="open">Pendiente</option>
            <option value="attended">Atendido</option>
          </select>
        </div>
        <div className="field">
          <label className="field__label" htmlFor="health-rule">
            Regla
          </label>
          <select
            id="health-rule"
            className="field__input"
            value={ruleId}
            onChange={(event) => setRuleId(event.target.value)}
          >
            <option value="">Todas</option>
            {rules.map((rule) => (
              <option key={rule.id} value={rule.id}>
                {rule.name}
              </option>
            ))}
          </select>
        </div>
      </div>

      {dashboard ? (
        <>
          <section className="stats" aria-label="Indicadores de salud">
            <Stat label="Candidatos" value={dashboard.totals.candidates} />
            <Stat label="Enviados" value={dashboard.totals.submitted} />
            <Stat label="Borradores" value={dashboard.totals.drafts} />
            <Stat label="Completos" value={dashboard.totals.complete} />
            <Stat label="Procedimientos abiertos" value={dashboard.totals.openProcedures} />
            <Stat label="Procedimientos atendidos" value={dashboard.totals.attendedProcedures} />
          </section>

          <section className="panel" aria-labelledby="health-candidates-title">
            <h2 id="health-candidates-title">Progreso por candidato</h2>

            {dashboard.candidates.length === 0 ? (
              <p className="empty">Ningún candidato ha contestado el cuestionario.</p>
            ) : (
              <table className="table">
                <thead>
                  <tr>
                    <th scope="col">Candidato</th>
                    <th scope="col">Estado</th>
                    <th scope="col">Contestadas</th>
                    <th scope="col">Obligatorias</th>
                    <th scope="col">Faltantes</th>
                    <th scope="col">Completo</th>
                    <th scope="col">Abiertos</th>
                    <th scope="col">Atendidos</th>
                  </tr>
                </thead>
                <tbody>
                  {dashboard.candidates.map((candidate) => (
                    <tr key={candidate.candidateId}>
                      <td>
                        <Link className="link" to={`/candidatos/${candidate.candidateId}`}>
                          {candidate.candidateName}
                        </Link>
                      </td>
                      <td>{candidate.status === 'submitted' ? 'Enviado' : 'Borrador'}</td>
                      <td className="mono">{candidate.answered}</td>
                      <td className="mono">{candidate.required}</td>
                      <td className="mono">{candidate.missing}</td>
                      <td>{candidate.complete ? 'Sí' : 'No'}</td>
                      <td className="mono">{candidate.openProcedures}</td>
                      <td className="mono">{candidate.attendedProcedures}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            )}
          </section>

          <section className="panel" aria-labelledby="health-questions-title">
            <h2 id="health-questions-title">Distribución por pregunta</h2>

            {dashboard.questions.length === 0 ? (
              <p className="empty">El cuestionario publicado no tiene preguntas.</p>
            ) : (
              <div className="health-distribution">
                {dashboard.questions.map((question) => (
                  <div key={question.questionId}>
                    <p>
                      {question.text} <span className="meta">· {question.answered} respuestas</span>
                    </p>
                    {question.distribution.map((option) => {
                      const percent =
                        question.answered === 0
                          ? 0
                          : Math.round((option.count * 100) / question.answered)

                      return (
                        <div className="health-bar" key={option.optionId}>
                          <span className="health-bar__label">{option.label}</span>
                          <span className="health-bar__track">
                            <span style={{ width: `${percent}%` }} />
                          </span>
                          <span className="mono">{option.count}</span>
                        </div>
                      )
                    })}
                  </div>
                ))}
              </div>
            )}
          </section>

          <section className="panel" aria-labelledby="health-rules-title">
            <h2 id="health-rules-title">Reglas y procedimientos</h2>

            {dashboard.rules.length === 0 ? (
              <p className="empty">No hay reglas configuradas.</p>
            ) : (
              <table className="table">
                <thead>
                  <tr>
                    <th scope="col">Regla</th>
                    <th scope="col">Procedimiento</th>
                    <th scope="col">Prioridad</th>
                    <th scope="col">Abiertos</th>
                    <th scope="col">Atendidos</th>
                  </tr>
                </thead>
                <tbody>
                  {dashboard.rules.map((rule) => (
                    <tr key={rule.ruleId}>
                      <td>{rule.name}</td>
                      <td className="mono">{rule.procedureKey}</td>
                      <td>{priority(rule.priority)}</td>
                      <td className="mono">{rule.open}</td>
                      <td className="mono">{rule.attended}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            )}
          </section>
        </>
      ) : null}
    </article>
  )
}

function Stat({ label, value }: { label: string; value: number }) {
  return (
    <div className="stat">
      <p className="stat__value mono">{value}</p>
      <p className="meta">{label}</p>
    </div>
  )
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
