import { useEffect, useState } from 'react'
import { Link, useParams } from 'react-router'
import { getCandidate, type CandidateDetail } from '../../api/candidates'
import { ApiFailure } from '../../api/client'
import { currentToken } from '../../api/session'
import { ErrorNotice } from '../../components/ErrorNotice'
import {
  applicationState,
  candidateEventLabel,
  dateTime,
  daysSince,
  folio,
  screeningResult,
} from '../../i18n/labels'
import { CandidatesNav } from './CandidatesNav'

/**
 * UI.md section 7, `Candidate detail`. The profile, the applications and the timeline in one read;
 * the timeline is chronological and names the actor, because "moved" without "by whom" is a fact
 * nobody can act on.
 */
export function CandidateDetailScreen() {
  const { id } = useParams()
  const [candidate, setCandidate] = useState<CandidateDetail | null>(null)
  const [loading, setLoading] = useState(true)
  const [failure, setFailure] = useState<ApiFailure | null>(null)
  const [gone, setGone] = useState(false)

  useEffect(() => {
    let alive = true

    if (!id) {
      return
    }

    getCandidate(currentToken(), id)
      .then((loaded) => {
        if (alive) {
          setCandidate(loaded)
          setLoading(false)
        }
      })
      .catch((error) => {
        if (alive) {
          if (error instanceof ApiFailure && error.code === 'NOT_FOUND') {
            setGone(true)
          } else {
            setFailure(error instanceof ApiFailure ? error : null)
          }
          setLoading(false)
        }
      })

    return () => {
      alive = false
    }
  }, [id])

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>{candidate ? candidate.fullName : 'Ficha del candidato'}</h1>
          <p className="meta">
            Perfil, postulaciones y bitácora. Un registro anonimizado no se puede abrir.
          </p>
        </div>
        <Link className="link" to="/candidatos/buscar">
          Volver a la búsqueda
        </Link>
      </header>

      <CandidatesNav />

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'NETWORK_UNREACHABLE'
              ? 'Sin conexión con el servidor.'
              : 'No se pudo leer la ficha del candidato.'
          }
        />
      ) : null}

      {loading ? (
        <div className="sheet-loading" aria-busy="true">
          <span className="skeleton skeleton--field" />
          <span className="skeleton skeleton--field" />
        </div>
      ) : null}

      {gone ? (
        <div className="empty">
          <p>El candidato no existe o fue anonimizado; su registro ya no es legible.</p>
        </div>
      ) : null}

      {candidate ? (
        <>
          <section className="panel" aria-labelledby="profile-titulo">
            <h2 id="profile-titulo">Perfil</h2>
            <dl className="facts">
              <div className="facts__row">
                <dt className="meta">Folio</dt>
                <dd className="mono">{folio(candidate.id)}</dd>
              </div>
              <div className="facts__row">
                <dt className="meta">Correo</dt>
                <dd className="mono">{candidate.email}</dd>
              </div>
              <div className="facts__row">
                <dt className="meta">Teléfono</dt>
                <dd>{candidate.phone ?? '—'}</dd>
              </div>
              <div className="facts__row">
                <dt className="meta">Canal de origen</dt>
                <dd>{candidate.sourceChannelName ?? '—'}</dd>
              </div>
              <div className="facts__row">
                <dt className="meta">Estado</dt>
                <dd>
                  {candidate.blocked ? (
                    <span className="chip chip--paused">Bloqueado</span>
                  ) : (
                    <span className="chip chip--open">Activo</span>
                  )}
                </dd>
              </div>
            </dl>
          </section>

          <section className="panel" aria-labelledby="applications-titulo">
            <h2 id="applications-titulo">Postulaciones</h2>

            {candidate.applications.length === 0 ? (
              <p className="meta">Todavía no tiene una postulación.</p>
            ) : (
              <table className="table">
                <caption className="visually-hidden">Postulaciones del candidato y días en la etapa</caption>
                <thead>
                  <tr>
                    <th scope="col">Vacante</th>
                    <th scope="col">Etapa</th>
                    <th scope="col">Estado</th>
                    <th scope="col">Días en etapa</th>
                    <th scope="col">Filtro</th>
                    <th scope="col">Canal</th>
                  </tr>
                </thead>
                <tbody>
                  {candidate.applications.map((application) => {
                    const days = daysSince(application.currentSince)

                    return (
                      <tr key={application.id}>
                        <td>
                          <Link className="link" to={`/vacantes/${application.vacancyId}`}>
                            {application.vacancy}
                          </Link>
                        </td>
                        <td>{application.stage}</td>
                        <td>{applicationState(application.status)}</td>
                        <td className="mono">{days ?? '—'}</td>
                        <td>{screeningResult(application.screeningResult) ?? '—'}</td>
                        <td>{application.sourceChannelName}</td>
                      </tr>
                    )
                  })}
                </tbody>
              </table>
            )}
          </section>

          <section className="panel" aria-labelledby="timeline-titulo">
            <h2 id="timeline-titulo">Bitácora</h2>

            {candidate.timeline.length === 0 ? (
              <p className="meta">La bitácora empieza con el alta del candidato.</p>
            ) : (
              <ol className="timeline">
                {candidate.timeline.map((event, index) => (
                  <li className="timeline__item" key={`${event.occurredAt}-${index}`}>
                    <p className="timeline__what">
                      {candidateEventLabel(event.kind)}
                      <span className="meta"> · {event.actorName ?? 'Sistema'}</span>
                    </p>
                    <p className="meta">{dateTime(event.occurredAt)}</p>
                    {event.kind === 'merged' ? <p className="meta">{mergedSummary(event.payload)}</p> : null}
                  </li>
                ))}
              </ol>
            )}
          </section>
        </>
      ) : null}
    </article>
  )
}

/** The merge event carries what moved; the screen says it in words instead of raw JSON. */
function mergedSummary(payload: string): string {
  try {
    const parsed = JSON.parse(payload) as { applicationsMoved?: number; intakesMoved?: number }
    const moved = parsed.applicationsMoved ?? 0
    const intakes = parsed.intakesMoved ?? 0

    return `${moved} ${moved === 1 ? 'postulación movida' : 'postulaciones movidas'}; ${intakes} ${
      intakes === 1 ? 'recepción ligada' : 'recepciones ligadas'
    }.`
  } catch {
    return ''
  }
}
