import { useEffect, useState } from 'react'
import { Link } from 'react-router'
import { ApiFailure } from '../../api/client'
import { interviewAgenda, type AgendaEntry } from '../../api/interviews'
import { currentToken, signedInProfile } from '../../api/session'
import { ErrorNotice } from '../../components/ErrorNotice'
import { InterviewProposalPanel } from './InterviewProposalPanel'

/**
 * UI.md section 8, `Interview agenda`. Upcoming interviews by day, read from one call; the day is
 * the heading and the time is the first column, because an agenda is read by when.
 */
export function InterviewAgenda() {
  const [entries, setEntries] = useState<AgendaEntry[]>([])
  const [loading, setLoading] = useState(true)
  const [mine, setMine] = useState(false)
  const [failure, setFailure] = useState<ApiFailure | null>(null)

  useEffect(() => {
    let alive = true

    interviewAgenda(
      currentToken(),
      undefined,
      undefined,
      mine ? signedInProfile()?.id : undefined,
      mine,
    )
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
  }, [mine])

  const days = groupByDay(entries)

  function reload() {
    interviewAgenda(
      currentToken(),
      undefined,
      undefined,
      mine ? signedInProfile()?.id : undefined,
      mine,
    )
      .then(setEntries)
      .catch((error) => setFailure(error instanceof ApiFailure ? error : null))
  }

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>Entrevistas</h1>
          <p className="meta">
            Lo agendado para los próximos días. Un conflicto se ve al agendar, en la ficha del candidato.
          </p>
        </div>
        <div className="row-actions">
          <label className="portal__choice">
            <input
              type="checkbox"
              checked={mine}
              onChange={(event) => setMine(event.target.checked)}
            />
            <span>Solo mis pendientes</span>
          </label>
        </div>
      </header>

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'NETWORK_UNREACHABLE'
              ? 'Sin conexión con el servidor.'
              : 'No se pudo leer la agenda de entrevistas.'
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
          <p>No hay entrevistas agendadas. La primera se agenda desde la ficha del candidato.</p>
        </div>
      ) : null}

      {!loading
        ? days.map(([day, rows]) => (
            <section className="panel agenda" key={day} aria-label={day}>
              <h2>{day}</h2>
              <ol className="agenda__list">
                {rows.map((entry) => (
                  <li className="agenda__item" key={entry.id}>
                    <span className="mono">{timeOf(entry.scheduledAt)}</span>
                    <span>
                      <Link className="link" to={`/candidatos/${entry.candidateId}`}>
                        {entry.candidateName}
                      </Link>
                      <span className="meta"> · {entry.vacancyTitle}</span>
                    </span>
                    <span className="meta">
                      {modeLabel(entry.mode)} · {entry.durationMin} min · {entry.panelCount}{' '}
                      {entry.panelCount === 1 ? 'entrevistador' : 'entrevistadores'}
                    </span>
                    <InterviewProposalPanel interviewId={entry.id} onChanged={reload} />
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
    const day = new Intl.DateTimeFormat('es-MX', {
      weekday: 'long',
      day: '2-digit',
      month: 'long',
    }).format(new Date(entry.scheduledAt))

    groups.set(day, [...(groups.get(day) ?? []), entry])
  }

  return [...groups.entries()]
}

function timeOf(value: string): string {
  return new Intl.DateTimeFormat('es-MX', { hour: '2-digit', minute: '2-digit' }).format(new Date(value))
}

function modeLabel(mode: AgendaEntry['mode']): string {
  return mode === 'in_person' ? 'Presencial' : mode === 'phone' ? 'Teléfono' : 'Videollamada'
}
