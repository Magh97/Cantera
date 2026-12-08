import { useCallback, useEffect, useState } from 'react'
import { Link } from 'react-router'
import { ApiFailure } from '../../api/client'
import { interviewAgenda, type AgendaEntry } from '../../api/interviews'
import { currentToken, signedInProfile } from '../../api/session'
import { ErrorNotice } from '../../components/ErrorNotice'
import { t } from '../../i18n/language'
import { InterviewProposalPanel } from './InterviewProposalPanel'
import { InterviewReschedulePanel } from './InterviewReschedulePanel'

/**
 * UI.md section 8, `Interview agenda`. Upcoming interviews by day, read from one call; the day is
 * the heading and the time is the first column, because an agenda is read by when.
 *
 * V2-064. The evaluator filters to their own pending interviews and to one day, and every line keeps
 * the stage and the result, so a passed or failed interview does not leave the day it belonged to.
 */
export function InterviewAgenda() {
  const [entries, setEntries] = useState<AgendaEntry[]>([])
  const [loading, setLoading] = useState(true)
  const [mine, setMine] = useState(false)
  const [day, setDay] = useState('')
  const [failure, setFailure] = useState<ApiFailure | null>(null)

  const load = useCallback(() => {
    const from = day ? new Date(`${day}T00:00:00`).toISOString() : undefined
    const to = day ? new Date(`${day}T23:59:59`).toISOString() : undefined

    return interviewAgenda(
      currentToken(),
      from,
      to,
      mine ? signedInProfile()?.id : undefined,
      mine,
    )
  }, [day, mine])

  useEffect(() => {
    let alive = true
    setLoading(true)
    setFailure(null)

    load()
      .then((rows) => {
        if (alive) {
          setEntries(rows)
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
  }, [load])

  const days = groupByDay(entries)

  function reload() {
    load()
      .then(setEntries)
      .catch((error) => setFailure(error instanceof ApiFailure ? error : null))
  }

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>{t('Entrevistas', 'Interviews')}</h1>
          <p className="meta">
            {t(
              'Lo agendado para los próximos días. Un conflicto se ve al agendar, en la ficha del candidato.',
              'What is scheduled for the coming days. A conflict shows up when scheduling, on the candidate record.',
            )}
          </p>
        </div>
        <div className="row-actions">
          <label className="portal__choice">
            <input
              type="checkbox"
              checked={mine}
              onChange={(event) => setMine(event.target.checked)}
            />
            <span>{t('Solo mis pendientes', 'Only my pending')}</span>
          </label>
          <label className="portal__choice">
            <span>{t('Día', 'Day')}</span>
            <input
              className="field__input"
              type="date"
              value={day}
              onChange={(event) => setDay(event.target.value)}
            />
          </label>
          {day ? (
            <button type="button" className="link" onClick={() => setDay('')}>
              {t('Ver todos los días', 'View all days')}
            </button>
          ) : null}
        </div>
      </header>

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'NETWORK_UNREACHABLE'
              ? t('Sin conexión con el servidor.', 'No connection to the server.')
              : t('No se pudo leer la agenda de entrevistas.', 'Could not read the interview agenda.')
          }
        />
      ) : null}

      {loading ? (
        <div className="sheet-loading" aria-busy="true">
          <span className="skeleton skeleton--field" />
          <span className="skeleton skeleton--field" />
        </div>
      ) : null}

      {!loading && entries.length === 0 ? (
        <div className="empty">
          <p>
            {t(
              'No hay entrevistas para este filtro. La primera se agenda desde la ficha del candidato.',
              'There are no interviews for this filter. The first one is scheduled from the candidate record.',
            )}
          </p>
        </div>
      ) : null}

      {!loading
        ? days.map(([label, rows]) => (
            <section className="panel agenda" key={label} aria-label={label}>
              <h2>{label}</h2>
              <ol className="agenda__list">
                {rows.map((entry) => (
                  <li className="agenda__item" key={entry.id}>
                    <span className="mono">{timeOf(entry.scheduledAt)}</span>
                    <span>
                      <Link className="link" to={`/candidatos/${entry.candidateId}`}>
                        {entry.candidateName}
                      </Link>
                      <span className="meta"> · {entry.vacancyTitle}</span>
                      <span className="meta"> · {entry.stage ?? t('Entrevista', 'Interview')}</span>
                    </span>
                    <span>
                      <span className="meta">
                        {modeLabel(entry.mode)} · {entry.durationMin} min · {panelText(entry)}
                      </span>
                      <span className="agenda__result">
                        {entry.result ? (
                          <span
                            className={
                              entry.result === 'passed' ? 'chip chip--open' : 'chip chip--paused'
                            }
                          >
                            {entry.result === 'passed' ? t('Aprobada', 'Passed') : t('No aprobada', 'Not passed')}
                          </span>
                        ) : (
                          <span className="meta">{t('Pendiente de resultado', 'Pending result')}</span>
                        )}
                      </span>
                    </span>
                    <InterviewProposalPanel interviewId={entry.id} onChanged={reload} />
                    {entry.status === 'scheduled' ? (
                      <InterviewReschedulePanel
                        interviewId={entry.id}
                        scheduledAt={entry.scheduledAt}
                        onChanged={reload}
                      />
                    ) : null}
                  </li>
                ))}
              </ol>
            </section>
          ))
        : null}
    </article>
  )
}

function groupByDay(entries: AgendaEntry[]): [string, AgendaEntry[]][] {
  const groups = new Map<string, AgendaEntry[]>()

  for (const entry of entries) {
    const label = new Intl.DateTimeFormat('es-MX', {
      weekday: 'long',
      day: '2-digit',
      month: 'long',
    }).format(new Date(entry.scheduledAt))

    groups.set(label, [...(groups.get(label) ?? []), entry])
  }

  return [...groups.entries()]
}

function panelText(entry: AgendaEntry): string {
  if (entry.panel.length > 0) {
    return entry.panel.join(', ')
  }

  return `${entry.panelCount} ${entry.panelCount === 1 ? t('entrevistador', 'interviewer') : t('entrevistadores', 'interviewers')}`
}

function timeOf(value: string): string {
  return new Intl.DateTimeFormat('es-MX', { hour: '2-digit', minute: '2-digit' }).format(new Date(value))
}

function modeLabel(mode: AgendaEntry['mode']): string {
  return mode === 'in_person'
    ? t('Presencial', 'In person')
    : mode === 'phone'
      ? t('Teléfono', 'Phone')
      : t('Videollamada', 'Video call')
}
