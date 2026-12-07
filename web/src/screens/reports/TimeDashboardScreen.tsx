import { useEffect, useState } from 'react'
import { ApiFailure } from '../../api/client'
import { recruiterOptions, type RecruiterOption } from '../../api/assignments'
import { listOrganizations, type OrganizationSummary } from '../../api/org'
import { timeMetrics, type TimeMetricsReport } from '../../api/reports'
import { currentToken, signedInProfile } from '../../api/session'
import { ErrorNotice } from '../../components/ErrorNotice'
import { dateOnly } from '../../i18n/labels'

/** V2-095. The time dashboard: response, aging, stage duration and SLA, time to fill and the team. */
export function TimeDashboardScreen() {
  const today = new Date()
  const [from, setFrom] = useState(isoDay(new Date(Date.now() - 29 * 86400000)))
  const [to, setTo] = useState(isoDay(today))
  const [report, setReport] = useState<TimeMetricsReport | null>(null)
  const [loading, setLoading] = useState(true)
  const [failure, setFailure] = useState<ApiFailure | null>(null)
  const [organizations, setOrganizations] = useState<OrganizationSummary[]>([])
  const [recruiters, setRecruiters] = useState<RecruiterOption[]>([])
  const [organizationId, setOrganizationId] = useState('')
  const [recruiterId, setRecruiterId] = useState('')

  const canFilter = signedInProfile()?.roles.some(
    (role) => role === 'rh_manager' || role === 'direction' || role === 'administrator',
  ) ?? false

  useEffect(() => {
    if (!canFilter) {
      return
    }

    Promise.all([listOrganizations(currentToken()), recruiterOptions(currentToken())])
      .then(([loadedOrganizations, loadedRecruiters]) => {
        setOrganizations(loadedOrganizations)
        setRecruiters(loadedRecruiters)
      })
      .catch(() => {
        setOrganizations([])
        setRecruiters([])
      })
  }, [canFilter])

  useEffect(() => {
    let alive = true
    setLoading(true)
    setFailure(null)

    timeMetrics(
      currentToken(),
      { from, to },
      organizationId || undefined,
      recruiterId || undefined,
    )
      .then((loaded) => {
        if (alive) {
          setReport(loaded)
          setLoading(false)
        }
      })
      .catch((error) => {
        if (alive) {
          setFailure(error instanceof ApiFailure ? error : null)
          setLoading(false)
        }
      })

    return () => {
      alive = false
    }
  }, [from, to, organizationId, recruiterId])

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>Tiempos del equipo</h1>
          <p className="meta">
            Respuesta, aging, duración de etapa, SLA y tiempo de cobertura en días hábiles.
          </p>
        </div>
        <div className="row-actions">
          {canFilter ? (
            <label className="portal__choice">
              <span>Organización</span>
              <select
                className="field__input"
                value={organizationId}
                onChange={(event) => setOrganizationId(event.target.value)}
              >
                <option value="">Todas</option>
                {organizations.map((organization) => (
                  <option key={organization.id} value={organization.id}>
                    {organization.name}
                  </option>
                ))}
              </select>
            </label>
          ) : null}
          {canFilter ? (
            <label className="portal__choice">
              <span>Reclutador</span>
              <select
                className="field__input"
                value={recruiterId}
                onChange={(event) => setRecruiterId(event.target.value)}
              >
                <option value="">Todos</option>
                {recruiters.map((recruiter) => (
                  <option key={recruiter.id} value={recruiter.id}>
                    {recruiter.fullName}
                  </option>
                ))}
              </select>
            </label>
          ) : null}
          <label className="portal__choice">
            <span>Desde</span>
            <input
              className="field__input"
              type="date"
              value={from}
              max={to}
              onChange={(event) => setFrom(event.target.value)}
            />
          </label>
          <label className="portal__choice">
            <span>Hasta</span>
            <input
              className="field__input"
              type="date"
              value={to}
              min={from}
              onChange={(event) => setTo(event.target.value)}
            />
          </label>
        </div>
      </header>

      {failure ? (
        <ErrorNotice failure={failure} message="No se pudieron leer los tiempos del equipo." />
      ) : null}

      {loading ? (
        <div className="sheet-loading" aria-busy="true">
          <span className="skeleton skeleton--field" />
          <span className="skeleton skeleton--field" />
        </div>
      ) : null}

      {!loading && report ? (
        <>
          <dl className="summary">
            <div>
              <dt>Respuesta promedio</dt>
              <dd className="mono">{report.response.averageDays.toFixed(1)} días hábiles</dd>
            </div>
            <div>
              <dt>Mediana de respuesta</dt>
              <dd className="mono">{report.response.medianDays} días</dd>
            </div>
            <div>
              <dt>Time to fill</dt>
              <dd className="mono">{report.timeToFill.averageDays.toFixed(1)} días</dd>
            </div>
            <div>
              <dt>Contrataciones</dt>
              <dd className="mono">{report.timeToFill.hires}</dd>
            </div>
          </dl>

          <section className="panel" aria-labelledby="aging-title">
            <h2 id="aging-title">Aging por etapa</h2>
            <table className="table">
              <caption className="visually-hidden">Aging de las postulaciones activas</caption>
              <thead>
                <tr>
                  <th scope="col">Etapa</th>
                  <th scope="col">Activas</th>
                  <th scope="col">Promedio</th>
                  <th scope="col">Mediana</th>
                  <th scope="col">Vencidas</th>
                </tr>
              </thead>
              <tbody>
                {report.aging.map((row) => (
                  <tr key={row.stageKey}>
                    <td>{row.stageName}</td>
                    <td className="mono">{row.count}</td>
                    <td className="mono">{row.averageDays.toFixed(1)}</td>
                    <td className="mono">{row.medianDays}</td>
                    <td className="mono">{row.overdue}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </section>

          <section className="panel" aria-labelledby="stage-title">
            <h2 id="stage-title">Duración y SLA por etapa</h2>
            <table className="table">
              <caption className="visually-hidden">Duración de cada etapa contra su objetivo</caption>
              <thead>
                <tr>
                  <th scope="col">Etapa</th>
                  <th scope="col">Salidas</th>
                  <th scope="col">Promedio</th>
                  <th scope="col">Mediana</th>
                  <th scope="col">En objetivo</th>
                  <th scope="col">Objetivo</th>
                </tr>
              </thead>
              <tbody>
                {report.stages.map((row) => (
                  <tr key={row.stageKey}>
                    <td>{row.stageName}</td>
                    <td className="mono">{row.count}</td>
                    <td className="mono">{row.averageDays.toFixed(1)}</td>
                    <td className="mono">{row.medianDays}</td>
                    <td className="mono">
                      {row.count === 0 ? '—' : `${Math.round((row.withinSla / row.count) * 100)}%`}
                    </td>
                    <td className="mono">{row.slaDays}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </section>

          <section className="panel" aria-labelledby="recruiters-title">
            <h2 id="recruiters-title">SLA por reclutador</h2>
            <table className="table">
              <caption className="visually-hidden">Cumplimiento del SLA por reclutador</caption>
              <thead>
                <tr>
                  <th scope="col">Reclutador</th>
                  <th scope="col">Salidas</th>
                  <th scope="col">En objetivo</th>
                  <th scope="col">Vencidas</th>
                </tr>
              </thead>
              <tbody>
                {report.recruiters.map((row) => (
                  <tr key={row.recruiterId}>
                    <td>{row.recruiterName}</td>
                    <td className="mono">{row.exits}</td>
                    <td className="mono">{row.withinSla}</td>
                    <td className="mono">{row.overdue}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </section>

          <p className="meta">
            Periodo {dateOnly(report.from)} a {dateOnly(report.to)}.
          </p>
        </>
      ) : null}
    </article>
  )
}

function isoDay(value: Date): string {
  const month = String(value.getMonth() + 1).padStart(2, '0')
  const day = String(value.getDate()).padStart(2, '0')
  return `${value.getFullYear()}-${month}-${day}`
}
