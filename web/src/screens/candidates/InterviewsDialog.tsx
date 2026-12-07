import { useEffect, useState } from 'react'
import { ApiFailure } from '../../api/client'
import {
  changeInterview,
  downloadIcs,
  listCompetencies,
  listInterviewers,
  listInterviews,
  recordInterviewResult,
  scheduleInterview,
  submitFeedback,
  type Competency,
  type InterviewView,
  type Interviewer,
} from '../../api/interviews'
import { currentToken, signedInProfile } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { dateTime, scoreText } from '../../i18n/labels'

type Mode = 'in_person' | 'phone' | 'video'

/**
 * T-083. The interviews of one application: the list, the schedule form and the two changes a
 * recruiter needs. The conflict is the API's answer; the dialog keeps itself open and shows the
 * occupied slot instead of pretending the save worked.
 */
export function InterviewsDialog({
  applicationId,
  candidateName,
  onClose,
}: {
  applicationId: string
  candidateName: string
  onClose: () => void
}) {
  const [interviews, setInterviews] = useState<InterviewView[]>([])
  const [interviewers, setInterviewers] = useState<Interviewer[]>([])
  const [competencies, setCompetencies] = useState<Competency[]>([])
  const [loading, setLoading] = useState(true)
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<ApiFailure | null>(null)

  const [feedbackFor, setFeedbackFor] = useState<string | null>(null)
  const [scores, setScores] = useState<Record<string, number>>({})
  const [recommendation, setRecommendation] = useState<'hire' | 'no_hire' | 'undecided'>('undecided')
  const [comment, setComment] = useState('')
  const profile = signedInProfile()

  const [editing, setEditing] = useState<string | null>(null)
  const [scheduledAt, setScheduledAt] = useState('')
  const [durationMin, setDurationMin] = useState('45')
  const [mode, setMode] = useState<Mode>('video')
  const [location, setLocation] = useState('')
  const [panel, setPanel] = useState<Set<string>>(new Set())

  const [cancelling, setCancelling] = useState<string | null>(null)
  const [reason, setReason] = useState('')
  const [resultFor, setResultFor] = useState<string | null>(null)
  const [resultValue, setResultValue] = useState<'passed' | 'failed'>('passed')
  const [resultNote, setResultNote] = useState('')

  useEffect(() => {
    let alive = true

    Promise.all([
      listInterviews(currentToken(), applicationId),
      listInterviewers(currentToken()),
      listCompetencies(currentToken()),
    ])
      .then(([rows, people, weights]) => {
        if (alive) {
          setInterviews(rows)
          setInterviewers(people)
          setCompetencies(weights)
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
  }, [applicationId])

  function resetForm() {
    setEditing(null)
    setScheduledAt('')
    setDurationMin('45')
    setMode('video')
    setLocation('')
    setPanel(new Set())
    setCancelling(null)
    setReason('')
  }

  function edit(interview: InterviewView) {
    setEditing(interview.id)
    setScheduledAt(localInput(interview.scheduledAt))
    setDurationMin(String(interview.durationMin))
    setMode(interview.mode)
    setLocation(interview.location ?? '')
    setPanel(new Set(interview.panel.map((member) => member.userId)))
    setCancelling(null)
    setReason('')
    setFailure(null)
  }

  async function submit() {
    setBusy(true)
    setFailure(null)

    try {
      if (editing) {
        await changeInterview(currentToken(), editing, {
          scheduledAt: new Date(scheduledAt).toISOString(),
          durationMin: Number(durationMin),
          mode,
          location: location.trim() || null,
        })
      } else {
        await scheduleInterview(currentToken(), applicationId, {
          scheduledAt: new Date(scheduledAt).toISOString(),
          durationMin: Number(durationMin),
          mode,
          location: location.trim() || null,
          panel: [...panel],
        })
      }

      const rows = await listInterviews(currentToken(), applicationId)
      setInterviews(rows)
      resetForm()
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
      }
    } finally {
      setBusy(false)
    }
  }

  async function cancel(interviewId: string) {
    if (reason.trim().length === 0) {
      setFailure(
        new ApiFailure({
          code: 'REJECTION_REASON_REQUIRED',
          message: 'Cancelar una entrevista necesita un motivo.',
          field: 'reason',
          correlationId: '',
        }),
      )
      return
    }

    setBusy(true)
    setFailure(null)

    try {
      await changeInterview(currentToken(), interviewId, { status: 'cancelled', reason: reason.trim() })
      setInterviews(await listInterviews(currentToken(), applicationId))
      resetForm()
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
      }
    } finally {
      setBusy(false)
    }
  }

  async function recordResult(interviewId: string) {
    setBusy(true)
    setFailure(null)

    try {
      await recordInterviewResult(
        currentToken(),
        interviewId,
        resultValue,
        resultNote.trim() || undefined,
      )
      setInterviews(await listInterviews(currentToken(), applicationId))
      setResultFor(null)
      setResultNote('')
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
      }
    } finally {
      setBusy(false)
    }
  }

  async function ics(interviewId: string) {
    try {
      await downloadIcs(currentToken(), interviewId)
    } catch {
      setFailure(
        new ApiFailure({
          code: 'NETWORK_UNREACHABLE',
          message: 'No se pudo descargar la invitación.',
          correlationId: '',
        }),
      )
    }
  }

  function openFeedback(interview: InterviewView) {
    const mine = profile
      ? interview.feedback
          .filter((entry) => entry.interviewerId === profile.id)
          .sort((left, right) => right.version - left.version)[0]
      : undefined

    const parsed = mine ? (JSON.parse(mine.scores) as Record<string, number>) : {}
    const next: Record<string, number> = {}

    for (const competency of competencies) {
      next[competency.key] = parsed[competency.key] ?? 3
    }

    setScores(next)
    setRecommendation(mine?.recommendation ?? 'undecided')
    setComment(mine?.comment ?? '')
    setFeedbackFor(interview.id)
  }

  async function saveFeedback(interviewId: string) {
    setBusy(true)
    setFailure(null)

    try {
      await submitFeedback(currentToken(), interviewId, scores, recommendation, comment.trim() || undefined)
      setInterviews(await listInterviews(currentToken(), applicationId))
      setFeedbackFor(null)
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
      }
    } finally {
      setBusy(false)
    }
  }

  return (
    <section className="panel" role="dialog" aria-labelledby="interviews-titulo">
      <h2 id="interviews-titulo">Entrevistas de {candidateName}</h2>

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'INTERVIEW_CONFLICT'
              ? failure.message
              : failure.code === 'REJECTION_REASON_REQUIRED'
                ? failure.message
                : failure.code === 'VALIDATION_FAILED'
                  ? failure.message
                  : 'No se pudo guardar la entrevista.'
          }
        />
      ) : null}

      {loading ? (
        <p className="meta" aria-busy="true">
          Leyendo las entrevistas…
        </p>
      ) : (
        <section className="interview-list" aria-label="Entrevistas agendadas">
          {interviews.length === 0 ? (
            <p className="meta">Todavía no hay entrevistas. Agenda la primera abajo.</p>
          ) : (
            interviews.map((interview) => (
              <article className="interview-card" key={interview.id}>
                <p>
                  {dateTime(interview.scheduledAt)} · {interview.durationMin} min ·{' '}
                  {modeLabel(interview.mode)}
                  {interview.location ? <span className="meta"> · {interview.location}</span> : null}
                </p>
                <p className="meta">
                  {interview.panel.map((member) => member.fullName).join(' · ')}
                  {' · '}
                  {interview.status === 'cancelled' ? 'Cancelada' : 'Agendada'}
                  {interview.result
                    ? ` · ${interview.result === 'passed' ? 'Aprobada' : 'Rechazada'}`
                    : ''}
                  {interview.weightedScore ? ` · promedio ${scoreText(interview.weightedScore)}` : ''}
                  {interview.feedback.length > 0 ? ` · ${interview.feedback.length} calificaciones` : ''}
                </p>
                <div className="row-actions">
                  <button type="button" className="link" onClick={() => void ics(interview.id)}>
                    Invitación .ics
                  </button>
                  {interview.status === 'scheduled' ? (
                    <>
                      <button type="button" className="link" onClick={() => edit(interview)}>
                        Reprogramar
                      </button>
                      <button type="button" className="link" onClick={() => setCancelling(interview.id)}>
                        Cancelar
                      </button>
                      {profile && interview.panel.some((member) => member.userId === profile.id) ? (
                        <button
                          type="button"
                          className="link"
                          onClick={() => {
                            setResultFor(interview.id)
                            setResultValue('passed')
                            setResultNote('')
                          }}
                        >
                          Registrar resultado
                        </button>
                      ) : null}
                    </>
                  ) : null}
                </div>

                {cancelling === interview.id ? (
                  <div className="field">
                    <label className="field__label">Motivo de la cancelación</label>
                    <input
                      className="field__input"
                      type="text"
                      value={reason}
                      onChange={(event) => setReason(event.target.value)}
                    />
                    <div className="form__actions">
                      <Button loading={busy} onClick={() => void cancel(interview.id)}>
                        Cancelar la entrevista
                      </Button>
                      <Button variant="quiet" onClick={resetForm}>
                        Volver
                      </Button>
                    </div>
                  </div>
                ) : null}

                {resultFor === interview.id ? (
                  <div className="field">
                    <p className="field__label">Resultado de la etapa</p>
                    <div className="choice__options">
                      {(['passed', 'failed'] as const).map((value) => (
                        <label
                          key={value}
                          className={`choice__option${resultValue === value ? ' choice__option--chosen' : ''}`}
                        >
                          <input
                            type="radio"
                            name={`result-${interview.id}`}
                            checked={resultValue === value}
                            onChange={() => setResultValue(value)}
                          />
                          <span>{value === 'passed' ? 'Aprobada' : 'Rechazada'}</span>
                        </label>
                      ))}
                    </div>
                    <label className="field__label" htmlFor={`result-note-${interview.id}`}>
                      Nota
                    </label>
                    <textarea
                      id={`result-note-${interview.id}`}
                      className="field__input field__textarea"
                      rows={3}
                      value={resultNote}
                      onChange={(event) => setResultNote(event.target.value)}
                    />
                    <div className="form__actions">
                      <Button loading={busy} onClick={() => void recordResult(interview.id)}>
                        Guardar resultado
                      </Button>
                      <Button variant="quiet" onClick={() => setResultFor(null)}>
                        Volver
                      </Button>
                    </div>
                  </div>
                ) : null}

                {interview.feedback.length > 0 ? (
                  <ul className="agenda__list">
                    {interview.feedback.map((entry) => (
                      <li className="agenda__item" key={entry.id}>
                        <span className="mono">v{entry.version}</span>
                        <span>{entry.interviewerName}</span>
                        <span className="meta">
                          {scoreText(entry.weightedScore) ?? '—'} · {recommendationLabel(entry.recommendation)}
                        </span>
                      </li>
                    ))}
                  </ul>
                ) : null}

                {profile && interview.panel.some((member) => member.userId === profile.id) &&
                interview.status !== 'cancelled' ? (
                  <button type="button" className="link" onClick={() => openFeedback(interview)}>
                    Calificar
                  </button>
                ) : null}

                {feedbackFor === interview.id ? (
                  <section className="panel" aria-labelledby={`feedback-${interview.id}`}>
                    <h3 id={`feedback-${interview.id}`}>Retroalimentación</h3>

                    {competencies.map((competency) => (
                      <fieldset className="field" key={competency.key}>
                        <legend className="field__label">{competency.name}</legend>
                        <div className="flags">
                          {anchors.map((anchor, index) => (
                            <label
                              className={
                                scores[competency.key] === index + 1
                                  ? 'choice__option choice__option--chosen'
                                  : 'choice__option'
                              }
                              key={anchor}
                            >
                              <input
                                type="radio"
                                name={`${interview.id}-${competency.key}`}
                                checked={scores[competency.key] === index + 1}
                                onChange={() => setScores((current) => ({ ...current, [competency.key]: index + 1 }))}
                              />
                              <span>
                                {index + 1} · {anchor}
                              </span>
                            </label>
                          ))}
                        </div>
                      </fieldset>
                    ))}

                    <div className="field">
                      <label className="field__label" htmlFor={`recommendation-${interview.id}`}>
                        Recomendación
                      </label>
                      <select
                        id={`recommendation-${interview.id}`}
                        className="field__input"
                        value={recommendation}
                        onChange={(event) =>
                          setRecommendation(event.target.value as 'hire' | 'no_hire' | 'undecided')
                        }
                      >
                        <option value="undecided">Por decidir</option>
                        <option value="hire">Contratar</option>
                        <option value="no_hire">No contratar</option>
                      </select>
                    </div>

                    <div className="field">
                      <label className="field__label" htmlFor={`comment-${interview.id}`}>
                        Comentario (opcional)
                      </label>
                      <textarea
                        id={`comment-${interview.id}`}
                        className="field__input field__textarea"
                        rows={3}
                        value={comment}
                        onChange={(event) => setComment(event.target.value)}
                      />
                    </div>

                    <div className="form__actions">
                      <Button loading={busy} onClick={() => void saveFeedback(interview.id)}>
                        Guardar retroalimentación
                      </Button>
                      <Button variant="quiet" onClick={() => setFeedbackFor(null)}>
                        Cerrar
                      </Button>
                    </div>
                  </section>
                ) : null}
              </article>
            ))
          )}
        </section>
      )}

      <section className="panel" aria-labelledby="schedule-titulo">
        <h2 id="schedule-titulo">{editing ? 'Reprogramar' : 'Agendar'}</h2>

        <div className="inline-fields">
          <div className="field">
            <label className="field__label" htmlFor="interview-at">
              Fecha y hora
            </label>
            <input
              id="interview-at"
              className="field__input"
              type="datetime-local"
              value={scheduledAt}
              onChange={(event) => setScheduledAt(event.target.value)}
            />
          </div>

          <div className="field">
            <label className="field__label" htmlFor="interview-duration">
              Duración (minutos)
            </label>
            <input
              id="interview-duration"
              className="field__input"
              type="number"
              min={15}
              max={480}
              value={durationMin}
              onChange={(event) => setDurationMin(event.target.value)}
            />
          </div>

          <div className="field">
            <label className="field__label" htmlFor="interview-mode">
              Modalidad
            </label>
            <select
              id="interview-mode"
              className="field__input"
              value={mode}
              onChange={(event) => setMode(event.target.value as Mode)}
            >
              <option value="video">Videollamada</option>
              <option value="phone">Teléfono</option>
              <option value="in_person">Presencial</option>
            </select>
          </div>
        </div>

        <div className="field">
          <label className="field__label" htmlFor="interview-location">
            {mode === 'in_person' ? 'Lugar' : mode === 'video' ? 'Enlace' : 'Nota (opcional)'}
          </label>
          <input
            id="interview-location"
            className="field__input"
            type="text"
            value={location}
            onChange={(event) => setLocation(event.target.value)}
          />
        </div>

        <fieldset className="choice">
          <legend className="field__label">Panel</legend>
          <div className="choice__options">
            {interviewers.map((person) => (
              <label
                key={person.userId}
                className={panel.has(person.userId) ? 'choice__option choice__option--chosen' : 'choice__option'}
              >
                <input
                  type="checkbox"
                  checked={panel.has(person.userId)}
                  onChange={(event) => {
                    const next = new Set(panel)
                    if (event.target.checked) {
                      next.add(person.userId)
                    } else {
                      next.delete(person.userId)
                    }
                    setPanel(next)
                  }}
                />
                <span>
                  {person.fullName}
                  <span className="meta"> · {person.email}</span>
                </span>
              </label>
            ))}
          </div>
        </fieldset>

        <div className="form__actions">
          <Button
            loading={busy}
            disabled={scheduledAt.length === 0 || panel.size === 0}
            onClick={() => void submit()}
          >
            {editing ? 'Guardar la nueva hora' : 'Agendar entrevista'}
          </Button>
          {editing ? (
            <Button variant="quiet" onClick={resetForm}>
              Cancelar la edición
            </Button>
          ) : null}
          <Button variant="quiet" onClick={onClose}>
            Cerrar
          </Button>
        </div>
      </section>
    </section>
  )
}

function localInput(value: string): string {
  const date = new Date(value)
  const pad = (part: number) => String(part).padStart(2, '0')

  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}T${pad(date.getHours())}:${pad(
    date.getMinutes(),
  )}`
}

function modeLabel(mode: Mode): string {
  return mode === 'in_person' ? 'Presencial' : mode === 'phone' ? 'Teléfono' : 'Videollamada'
}

const anchors = ['Muy por debajo', 'Por debajo', 'Cumple', 'Por encima', 'Excepcional']

function recommendationLabel(value: 'hire' | 'no_hire' | 'undecided'): string {
  return value === 'hire' ? 'Contratar' : value === 'no_hire' ? 'No contratar' : 'Por decidir'
}
