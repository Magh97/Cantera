import { useState } from 'react'
import { ApiFailure } from '../../api/client'
import { changeInterview } from '../../api/interviews'
import { currentToken, signedInProfile } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { t } from '../../i18n/language'

/**
 * V2-065. Rescheduling an interview from the agenda: the new instant becomes the current one, the
 * previous slot stays in the history and the panel is notified. The reason is asked because a moved
 * date without a why is a hole in the record.
 */
export function InterviewReschedulePanel({
  interviewId,
  scheduledAt,
  onChanged,
}: {
  interviewId: string
  scheduledAt: string
  onChanged: () => void
}) {
  const profile = signedInProfile()
  const canChange =
    profile?.roles.some((role) => role === 'recruiter' || role === 'administrator') ?? false
  const [open, setOpen] = useState(false)
  const [date, setDate] = useState(localDate(scheduledAt))
  const [time, setTime] = useState(localTime(scheduledAt))
  const [reason, setReason] = useState('')
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<ApiFailure | null>(null)
  const [notice, setNotice] = useState<string | null>(null)

  if (!canChange) {
    return null
  }

  async function move() {
    if (!date) {
      setFailure(new ApiFailure({ code: 'VALIDATION_FAILED', message: t('Elige la nueva fecha.', 'Choose the new date.'), correlationId: '' }))
      return
    }

    if (reason.trim().length < 10) {
      setFailure(new ApiFailure({
        code: 'VALIDATION_FAILED',
        message: t('El cambio de fecha necesita un motivo de al menos 10 caracteres.', 'A date change needs a reason of at least 10 characters.'),
        correlationId: '',
      }))
      return
    }

    setBusy(true)
    setFailure(null)
    setNotice(null)

    try {
      await changeInterview(currentToken(), interviewId, {
        scheduledAt: new Date(`${date}T${time || '09:00'}:00`).toISOString(),
        reason: reason.trim(),
      })
      setOpen(false)
      setReason('')
      setNotice(t('Nueva fecha vigente; la anterior quedó en el historial.', 'New date in effect; the previous one is kept in the history.'))
      onChanged()
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    } finally {
      setBusy(false)
    }
  }

  return (
    <div className="agenda__proposal">
      <button type="button" className="link" onClick={() => setOpen((value) => !value)}>
        {open ? t('Ocultar reagenda', 'Hide reschedule') : t('Reagendar', 'Reschedule')}
      </button>

      {notice ? (
        <p className="meta" role="status">
          {notice}
        </p>
      ) : null}

      {open ? (
        <>
          {failure ? (
            <ErrorNotice
              failure={failure}
              message={
                failure.code === 'INTERVIEW_CONFLICT'
                  ? t('Alguien del panel ya tiene una entrevista en ese horario.', 'Someone on the panel already has an interview at that time.')
                  : failure.message || t('No se pudo reagendar la entrevista.', 'Could not reschedule the interview.')
              }
            />
          ) : null}

          <div className="inline-fields">
            <div className="field">
              <label className="field__label" htmlFor={`reschedule-date-${interviewId}`}>
                {t('Nueva fecha', 'New date')}
              </label>
              <input
                id={`reschedule-date-${interviewId}`}
                className="field__input"
                type="date"
                value={date}
                onChange={(event) => setDate(event.target.value)}
              />
            </div>
            <div className="field">
              <label className="field__label" htmlFor={`reschedule-time-${interviewId}`}>
                {t('Hora', 'Time')}
              </label>
              <input
                id={`reschedule-time-${interviewId}`}
                className="field__input"
                type="time"
                value={time}
                onChange={(event) => setTime(event.target.value)}
              />
            </div>
          </div>

          <div className="field">
            <label className="field__label" htmlFor={`reschedule-reason-${interviewId}`}>
              {t('Motivo del cambio', 'Reason for the change')}
            </label>
            <textarea
              id={`reschedule-reason-${interviewId}`}
              className="field__input field__textarea"
              rows={3}
              value={reason}
              onChange={(event) => setReason(event.target.value)}
            />
          </div>

          <div className="row-actions">
            <Button loading={busy} onClick={() => void move()}>
              {t('Confirmar nueva fecha', 'Confirm new date')}
            </Button>
            <Button variant="quiet" onClick={() => setOpen(false)}>
              {t('Cancelar', 'Cancel')}
            </Button>
          </div>
        </>
      ) : null}
    </div>
  )
}

function localDate(value: string): string {
  const instant = new Date(value)
  const month = String(instant.getMonth() + 1).padStart(2, '0')
  const day = String(instant.getDate()).padStart(2, '0')
  return `${instant.getFullYear()}-${month}-${day}`
}

function localTime(value: string): string {
  const instant = new Date(value)
  return `${String(instant.getHours()).padStart(2, '0')}:${String(instant.getMinutes()).padStart(2, '0')}`
}
