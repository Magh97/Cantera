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
import { t } from '../../i18n/language'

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
          message: t('Cancelar una entrevista necesita un motivo.', 'Cancelling an interview requires a reason.'),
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
          message: t('No se pudo descargar la invitación.', 'Could not download the invitation.'),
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
      <h2 id="interviews-titulo">
        {t(`Entrevistas de ${candidateName}`, `Interviews for ${candidateName}`)}
      </h2>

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
                  : t('No se pudo guardar la entrevista.', 'Could not save the interview.')
          }
        />
      ) : null}

      {loading ? (
        <p className="meta" aria-busy="true">
          {t('Leyendo las entrevistas…', 'Loading interviews…')}
        </p>
      ) : (
        <section className="interview-list" aria-label={t('Entrevistas agendadas', 'Scheduled interviews')}>
          {interviews.length === 0 ? (
            <p className="meta">{t('Todavía no hay entrevistas. Agenda la primera abajo.', 'There are no interviews yet. Schedule the first one below.')}</p>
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
                  {interview.status === 'cancelled' ? t('Cancelada', 'Cancelled') : t('Agendada', 'Scheduled')}
                  {interview.result
                    ? ` · ${interview.result === 'passed' ? t('Aprobada', 'Passed') : t('Rechazada', 'Failed')}`
                    : ''}
                  {interview.weightedScore
                    ? t(
                        ` · promedio ${scoreText(interview.weightedScore)}`,
                        ` · average ${scoreText(interview.weightedScore)}`,
                      )
                    : ''}
                  {interview.feedback.length > 0
                    ? t(
                        ` · ${interview.feedback.length} calificaciones`,
                        ` · ${interview.feedback.length} ratings`,
                      )
                    : ''}
                </p>
                <div className="row-actions">
                  <button type="button" className="link" onClick={() => void ics(interview.id)}>
                    {t('Invitación .ics', '.ics invitation')}
                  </button>
                  {interview.status === 'scheduled' ? (
                    <>
                      <button type="button" className="link" onClick={() => edit(interview)}>
                        {t('Reprogramar', 'Reschedule')}
                      </button>
                      <button type="button" className="link" onClick={() => setCancelling(interview.id)}>
                        {t('Cancelar', 'Cancel')}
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
                          {t('Registrar resultado', 'Record result')}
                        </button>
                      ) : null}
                    </>
                  ) : null}
                </div>

                {cancelling === interview.id ? (
                  <div className="field">
                    <label className="field__label">{t('Motivo de la cancelación', 'Cancellation reason')}</label>
                    <input
                      className="field__input"
                      type="text"
                      value={reason}
                      onChange={(event) => setReason(event.target.value)}
                    />
                    <div className="form__actions">
                      <Button loading={busy} onClick={() => void cancel(interview.id)}>
                        {t('Cancelar la entrevista', 'Cancel the interview')}
                      </Button>
                      <Button variant="quiet" onClick={resetForm}>
                        {t('Volver', 'Back')}
                      </Button>
                    </div>
                  </div>
                ) : null}

                {resultFor === interview.id ? (
                  <div className="field">
                    <p className="field__label">{t('Resultado de la etapa', 'Stage result')}</p>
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
                          <span>
                            {value === 'passed' ? t('Aprobada', 'Passed') : t('Rechazada', 'Failed')}
                          </span>
                        </label>
                      ))}
                    </div>
                    <label className="field__label" htmlFor={`result-note-${interview.id}`}>
                      {t('Nota', 'Note')}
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
                        {t('Guardar resultado', 'Save result')}
                      </Button>
                      <Button variant="quiet" onClick={() => setResultFor(null)}>
                        {t('Volver', 'Back')}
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
                    {t('Calificar', 'Rate')}
                  </button>
                ) : null}

                {feedbackFor === interview.id ? (
                  <section className="panel" aria-labelledby={`feedback-${interview.id}`}>
                    <h3 id={`feedback-${interview.id}`}>{t('Retroalimentación', 'Feedback')}</h3>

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
                        {t('Recomendación', 'Recommendation')}
                      </label>
                      <select
                        id={`recommendation-${interview.id}`}
                        className="field__input"
                        value={recommendation}
                        onChange={(event) =>
                          setRecommendation(event.target.value as 'hire' | 'no_hire' | 'undecided')
                        }
                      >
                        <option value="undecided">{t('Por decidir', 'Undecided')}</option>
                        <option value="hire">{t('Contratar', 'Hire')}</option>
                        <option value="no_hire">{t('No contratar', 'Do not hire')}</option>
                      </select>
                    </div>

                    <div className="field">
                      <label className="field__label" htmlFor={`comment-${interview.id}`}>
                        {t('Comentario (opcional)', 'Comment (optional)')}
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
                        {t('Guardar retroalimentación', 'Save feedback')}
                      </Button>
                      <Button variant="quiet" onClick={() => setFeedbackFor(null)}>
                        {t('Cerrar', 'Close')}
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
        <h2 id="schedule-titulo">{editing ? t('Reprogramar', 'Reschedule') : t('Agendar', 'Schedule')}</h2>

        <div className="inline-fields">
          <div className="field">
            <label className="field__label" htmlFor="interview-at">
              {t('Fecha y hora', 'Date and time')}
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
              {t('Duración (minutos)', 'Duration (minutes)')}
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
              {t('Modalidad', 'Format')}
            </label>
            <select
              id="interview-mode"
              className="field__input"
              value={mode}
              onChange={(event) => setMode(event.target.value as Mode)}
            >
              <option value="video">{t('Videollamada', 'Video call')}</option>
              <option value="phone">{t('Teléfono', 'Phone')}</option>
              <option value="in_person">{t('Presencial', 'In person')}</option>
            </select>
          </div>
        </div>

        <div className="field">
          <label className="field__label" htmlFor="interview-location">
            {mode === 'in_person'
              ? t('Lugar', 'Location')
              : mode === 'video'
                ? t('Enlace', 'Link')
                : t('Nota (opcional)', 'Note (optional)')}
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
          <legend className="field__label">{t('Panel', 'Panel')}</legend>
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
            {editing ? t('Guardar la nueva hora', 'Save the new time') : t('Agendar entrevista', 'Schedule interview')}
          </Button>
          {editing ? (
            <Button variant="quiet" onClick={resetForm}>
              {t('Cancelar la edición', 'Cancel editing')}
            </Button>
          ) : null}
          <Button variant="quiet" onClick={onClose}>
            {t('Cerrar', 'Close')}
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
  return mode === 'in_person'
    ? t('Presencial', 'In person')
    : mode === 'phone'
      ? t('Teléfono', 'Phone')
      : t('Videollamada', 'Video call')
}

const anchors = [
  t('Muy por debajo', 'Well below'),
  t('Por debajo', 'Below'),
  t('Cumple', 'Meets'),
  t('Por encima', 'Above'),
  t('Excepcional', 'Exceptional'),
]

function recommendationLabel(value: 'hire' | 'no_hire' | 'undecided'): string {
  return value === 'hire'
    ? t('Contratar', 'Hire')
    : value === 'no_hire'
      ? t('No contratar', 'Do not hire')
      : t('Por decidir', 'Undecided')
}
