import { useEffect, useState } from 'react'
import { ApiFailure } from '../../api/client'
import { recruiterOptions, type RecruiterOption } from '../../api/assignments'
import { listOrganizations, type OrganizationSummary } from '../../api/org'
import { timeMetrics, type TimeMetricsReport } from '../../api/reports'
import { currentToken, signedInProfile } from '../../api/session'
import { ErrorNotice } from '../../components/ErrorNotice'
import { dateOnly } from '../../i18n/labels'
import { t } from '../../i18n/language'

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
          <h1>{t('Tiempos del equipo', 'Team times')}</h1>
          <p className="meta">
            {t('Respuesta, aging, duración de etapa, SLA y tiempo de cobertura en días hábiles.', 'Response, aging, stage duration, SLA and time to fill in business days.')}
          </p>
        </div>
        <div className="row-actions">
          {canFilter ? (
            <label className="portal__choice">
              <span>{t('Organización', 'Organization')}</span>
              <select
                className="field__input"
                value={organizationId}
                onChange={(event) => setOrganizationId(event.target.value)}
              >
                <option value="">{t('Todas', 'All')}</option>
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
              <span>{t('Reclutador', 'Recruiter')}</span>
              <select
                className="field__input"
                value={recruiterId}
                onChange={(event) => setRecruiterId(event.target.value)}
              >
                <option value="">{t('Todos', 'All')}</option>
                {recruiters.map((recruiter) => (
                  <option key={recruiter.id} value={recruiter.id}>
                    {recruiter.fullName}
                  </option>
                ))}
              </select>
            </label>
          ) : null}
          <label className="portal__choice">
            <span>{t('Desde', 'From')}</span>
            <input
              className="field__input"
              type="date"
              value={from}
              max={to}
              onChange={(event) => setFrom(event.target.value)}
            />
          </label>
          <label className="portal__choice">
            <span>{t('Hasta', 'To')}</span>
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
        <ErrorNotice failure={failure} message={t('No se pudieron leer los tiempos del equipo.', 'The team times could not be read.')} />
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
              <dt>{t('Respuesta promedio', 'Average response')}</dt>
              <dd className="mono">
                {report.response.averageDays.toFixed(1)} {t('días hábiles', 'business days')}
              </dd>
            </div>
            <div>
              <dt>{t('Mediana de respuesta', 'Median response')}</dt>
              <dd className="mono">
                {report.response.medianDays} {t('días', 'days')}
              </dd>
            </div>
            <div>
              <dt>{t('Time to fill', 'Time to fill')}</dt>
              <dd className="mono">
                {report.timeToFill.averageDays.toFixed(1)} {t('días', 'days')}
              </dd>
            </div>
            <div>
              <dt>{t('Contrataciones', 'Hires')}</dt>
              <dd className="mono">{report.timeToFill.hires}</dd>
            </div>
          </dl>

          <section className="panel" aria-labelledby="aging-title">
            <h2 id="aging-title">{t('Aging por etapa', 'Aging by stage')}</h2>
            <table className="table">
              <caption className="visually-hidden">{t('Aging de las postulaciones activas', 'Aging of active applications')}</caption>
              <thead>
                <tr>
                  <th scope="col">{t('Etapa', 'Stage')}</th>
                  <th scope="col">{t('Activas', 'Active')}</th>
                  <th scope="col">{t('Promedio', 'Average')}</th>
                  <th scope="col">{t('Mediana', 'Median')}</th>
                  <th scope="col">{t('Vencidas', 'Overdue')}</th>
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
            <h2 id="stage-title">{t('Duración y SLA por etapa', 'Duration and SLA by stage')}</h2>
            <table className="table">
              <caption className="visually-hidden">{t('Duración de cada etapa contra su objetivo', 'Duration of each stage against its target')}</caption>
              <thead>
                <tr>
                  <th scope="col">{t('Etapa', 'Stage')}</th>
                  <th scope="col">{t('Salidas', 'Exits')}</th>
                  <th scope="col">{t('Promedio', 'Average')}</th>
                  <th scope="col">{t('Mediana', 'Median')}</th>
                  <th scope="col">{t('En objetivo', 'Within target')}</th>
                  <th scope="col">{t('Objetivo', 'Target')}</th>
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
            <h2 id="recruiters-title">{t('SLA por reclutador', 'SLA by recruiter')}</h2>
            <table className="table">
              <caption className="visually-hidden">{t('Cumplimiento del SLA por reclutador', 'SLA compliance by recruiter')}</caption>
              <thead>
                <tr>
                  <th scope="col">{t('Reclutador', 'Recruiter')}</th>
                  <th scope="col">{t('Salidas', 'Exits')}</th>
                  <th scope="col">{t('En objetivo', 'Within target')}</th>
                  <th scope="col">{t('Vencidas', 'Overdue')}</th>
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
            {t('Periodo', 'Period')} {dateOnly(report.from)} {t('a', 'to')} {dateOnly(report.to)}.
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
