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
import { Table } from '../../components/Table'
import { t } from '../../i18n/language'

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
          <h1>{t('Tablero de salud', 'Health dashboard')}</h1>
          <p className="meta">
            {dashboard?.questionnaireId
              ? t(
                  `Versión ${dashboard.version} del cuestionario publicado.`,
                  `Version ${dashboard.version} of the published questionnaire.`,
                )
              : t('Sin cuestionario publicado todavía.', 'No published questionnaire yet.')}
          </p>
        </div>
        <div className="row-actions">
          <Link className="link" to="/salud">
            {t('Cuestionario y reglas', 'Questionnaire and rules')}
          </Link>
          <Button variant="quiet" loading={exporting} onClick={exportWorkbook}>
            {t('Exportar Excel', 'Export Excel')}
          </Button>
        </div>
      </header>

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'NETWORK_UNREACHABLE'
              ? t('Sin conexión con el servidor.', 'No connection to the server.')
              : t('No se pudo leer el tablero de salud.', 'Could not read the health dashboard.')
          }
        />
      ) : null}

      <div className="inline-fields">
        <div className="field">
          <label className="field__label" htmlFor="health-status">
            {t('Estado del procedimiento', 'Procedure status')}
          </label>
          <select
            id="health-status"
            className="field__input"
            value={status}
            onChange={(event) => setStatus(event.target.value)}
          >
            <option value="">{t('Todos', 'All')}</option>
            <option value="open">{t('Pendiente', 'Pending')}</option>
            <option value="attended">{t('Atendido', 'Attended')}</option>
          </select>
        </div>
        <div className="field">
          <label className="field__label" htmlFor="health-rule">
            {t('Regla', 'Rule')}
          </label>
          <select
            id="health-rule"
            className="field__input"
            value={ruleId}
            onChange={(event) => setRuleId(event.target.value)}
          >
            <option value="">{t('Todas', 'All')}</option>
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
          <section className="stats" aria-label={t('Indicadores de salud', 'Health indicators')}>
            <Stat label={t('Candidatos', 'Candidates')} value={dashboard.totals.candidates} />
            <Stat label={t('Enviados', 'Submitted')} value={dashboard.totals.submitted} />
            <Stat label={t('Borradores', 'Drafts')} value={dashboard.totals.drafts} />
            <Stat label={t('Completos', 'Complete')} value={dashboard.totals.complete} />
            <Stat label={t('Procedimientos abiertos', 'Open procedures')} value={dashboard.totals.openProcedures} />
            <Stat label={t('Procedimientos atendidos', 'Attended procedures')} value={dashboard.totals.attendedProcedures} />
          </section>

          <section className="panel" aria-labelledby="health-candidates-title">
            <h2 id="health-candidates-title">{t('Progreso por candidato', 'Progress by candidate')}</h2>

            {dashboard.candidates.length === 0 ? (
              <p className="empty">{t('Ningún candidato ha contestado el cuestionario.', 'No candidate has answered the questionnaire.')}</p>
            ) : (
              <Table>
                <thead>
                  <tr>
                    <th scope="col">{t('Candidato', 'Candidate')}</th>
                    <th scope="col">{t('Estado', 'Status')}</th>
                    <th scope="col">{t('Contestadas', 'Answered')}</th>
                    <th scope="col">{t('Obligatorias', 'Required')}</th>
                    <th scope="col">{t('Faltantes', 'Missing')}</th>
                    <th scope="col">{t('Completo', 'Complete')}</th>
                    <th scope="col">{t('Abiertos', 'Open')}</th>
                    <th scope="col">{t('Atendidos', 'Attended')}</th>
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
                      <td>{candidate.status === 'submitted' ? t('Enviado', 'Submitted') : t('Borrador', 'Draft')}</td>
                      <td className="mono">{candidate.answered}</td>
                      <td className="mono">{candidate.required}</td>
                      <td className="mono">{candidate.missing}</td>
                      <td>{candidate.complete ? t('Sí', 'Yes') : t('No', 'No')}</td>
                      <td className="mono">{candidate.openProcedures}</td>
                      <td className="mono">{candidate.attendedProcedures}</td>
                    </tr>
                  ))}
                </tbody>
              </Table>
            )}
          </section>

          <section className="panel" aria-labelledby="health-questions-title">
            <h2 id="health-questions-title">{t('Distribución por pregunta', 'Distribution per question')}</h2>

            {dashboard.questions.length === 0 ? (
              <p className="empty">{t('El cuestionario publicado no tiene preguntas.', 'The published questionnaire has no questions.')}</p>
            ) : (
              <div className="health-distribution">
                {dashboard.questions.map((question) => (
                  <div key={question.questionId}>
                    <p>
                      {question.text} <span className="meta">· {question.answered} {t('respuestas', 'answers')}</span>
                    </p>
                    {question.distribution.map((option) => {
                      const percent =
                        question.answered === 0
                          ? 0
                          : Math.round((option.count * 100) / question.answered)

                      return (
                        <div className="health-bar" key={option.optionId}>
                          <span className="health-bar__label">{option.label}</span>
                          <progress
                            className="health-bar__track"
                            max={100}
                            value={percent}
                            aria-label={option.label}
                          />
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
            <h2 id="health-rules-title">{t('Reglas y procedimientos', 'Rules and procedures')}</h2>

            {dashboard.rules.length === 0 ? (
              <p className="empty">{t('No hay reglas configuradas.', 'No rules are configured.')}</p>
            ) : (
              <Table>
                <thead>
                  <tr>
                    <th scope="col">{t('Regla', 'Rule')}</th>
                    <th scope="col">{t('Procedimiento', 'Procedure')}</th>
                    <th scope="col">{t('Prioridad', 'Priority')}</th>
                    <th scope="col">{t('Abiertos', 'Open')}</th>
                    <th scope="col">{t('Atendidos', 'Attended')}</th>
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
              </Table>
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
      return t('Alta', 'High')
    case 'low':
      return t('Baja', 'Low')
    default:
      return t('Media', 'Medium')
  }
}
