import { useCallback, useEffect, useState } from 'react'
import { ApiFailure } from '../../api/client'
import {
  interviewProposals,
  proposeInterviewDate,
  respondInterviewProposal,
  type InterviewProposal,
} from '../../api/interviews'
import { currentToken, signedInProfile } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { t } from '../../i18n/language'

/**
 * V2-058. The date negotiation of one interview: the pending offer with accept and reject, and the
 * form that offers another instant. The requester answers from the agenda and RH sees the answer
 * when the row reloads.
 */
export function InterviewProposalPanel({
  interviewId,
  onChanged,
}: {
  interviewId: string
  onChanged: () => void
}) {
  const [open, setOpen] = useState(false)
  const [proposals, setProposals] = useState<InterviewProposal[]>([])
  const [date, setDate] = useState('')
  const [time, setTime] = useState('09:00')
  const [note, setNote] = useState('')
  const [rejecting, setRejecting] = useState(false)
  const [reason, setReason] = useState('')
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<ApiFailure | null>(null)

  const refresh = useCallback(async () => {
    setProposals(await interviewProposals(currentToken(), interviewId))
  }, [interviewId])

  useEffect(() => {
    if (!open) {
      return
    }

    let alive = true

    refresh().catch((error) => alive && setFailure(error instanceof ApiFailure ? error : null))

    return () => {
      alive = false
    }
  }, [open, refresh])

  const pending = proposals.find((proposal) => proposal.status === 'pending')
  // The proposer cannot answer their own offer; the button would only earn a 403.
  const mine = pending !== undefined && pending.proposedBy === signedInProfile()?.id

  async function run(action: () => Promise<unknown>) {
    setBusy(true)
    setFailure(null)

    try {
      await action()
      await refresh()
      onChanged()
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    } finally {
      setBusy(false)
    }
  }

  function propose() {
    if (!date) {
      setFailure(new ApiFailure({ code: 'VALIDATION_FAILED', message: t('Elige la fecha.', 'Choose the date.'), correlationId: '' }))
      return
    }

    const at = new Date(`${date}T${time || '09:00'}:00`).toISOString()
    void run(async () => {
      await proposeInterviewDate(currentToken(), interviewId, at, note.trim() || undefined)
      setNote('')
    })
  }

  function respond(decision: 'accepted' | 'rejected') {
    if (!pending) {
      return
    }

    if (decision === 'rejected' && reason.trim().length < 10) {
      setFailure(new ApiFailure({
        code: 'VALIDATION_FAILED',
        message: t('El rechazo necesita un motivo de al menos 10 caracteres.', 'A rejection needs a reason of at least 10 characters.'),
        correlationId: '',
      }))
      return
    }

    void run(async () => {
      await respondInterviewProposal(
        currentToken(),
        pending.id,
        decision,
        decision === 'rejected' ? reason.trim() : undefined,
      )
      setRejecting(false)
      setReason('')
    })
  }

  return (
    <div className="agenda__proposal">
      <button type="button" className="link" onClick={() => setOpen((value) => !value)}>
        {open ? t('Ocultar fechas', 'Hide dates') : t('Proponer o responder fecha', 'Propose or respond to a date')}
      </button>

      {open ? (
        <>
          {failure ? (
            <ErrorNotice
              failure={failure}
              message={
                failure.code === 'FORBIDDEN'
                  ? t('Quien propone la fecha no puede responderla; espera la respuesta del otro lado.', 'Whoever proposes the date cannot respond to it; wait for the other side.')
                  : failure.message || t('No se pudo completar la negociación.', 'Could not complete the negotiation.')
              }
            />
          ) : null}

          {pending ? (
            <div className="portal__form">
              <p>
                {t('Propuesta vigente:', 'Current proposal:')}{' '}
                <strong className="mono">{moment(pending.scheduledAt)}</strong>{' '}
                <span className="meta">{t('por', 'by')} {pending.proposedByName ?? t('la contraparte', 'the other party')}</span>
              </p>
              {pending.reason ? <p className="meta">{pending.reason}</p> : null}

              {mine ? (
                <p className="meta">
                  {t(
                    'Esperando la respuesta del otro lado.',
                    'Waiting for the other side to answer.',
                  )}
                </p>
              ) : rejecting ? (
                <div className="field">
                  <label className="field__label" htmlFor={`proposal-reason-${interviewId}`}>
                    {t('Motivo del rechazo', 'Rejection reason')}
                  </label>
                  <textarea
                    id={`proposal-reason-${interviewId}`}
                    className="field__input field__textarea"
                    rows={3}
                    value={reason}
                    onChange={(event) => setReason(event.target.value)}
                  />
                  <div className="row-actions">
                    <Button loading={busy} onClick={() => respond('rejected')}>
                      {t('Confirmar rechazo', 'Confirm rejection')}
                    </Button>
                    <Button variant="quiet" onClick={() => setRejecting(false)}>
                      {t('Cancelar', 'Cancel')}
                    </Button>
                  </div>
                </div>
              ) : (
                <div className="row-actions">
                  <Button loading={busy} onClick={() => respond('accepted')}>
                    {t('Aceptar fecha', 'Accept date')}
                  </Button>
                  <Button variant="quiet" onClick={() => setRejecting(true)}>
                    {t('Rechazar', 'Reject')}
                  </Button>
                </div>
              )}
            </div>
          ) : (
            <p className="meta">{t('No hay una propuesta vigente para esta entrevista.', 'There is no current proposal for this interview.')}</p>
          )}

          <div className="inline-fields">
            <div className="field">
              <label className="field__label" htmlFor={`proposal-date-${interviewId}`}>
                {t('Fecha propuesta', 'Proposed date')}
              </label>
              <input
                id={`proposal-date-${interviewId}`}
                className="field__input"
                type="date"
                value={date}
                onChange={(event) => setDate(event.target.value)}
              />
            </div>
            <div className="field">
              <label className="field__label" htmlFor={`proposal-time-${interviewId}`}>
                {t('Hora propuesta', 'Proposed time')}
              </label>
              <input
                id={`proposal-time-${interviewId}`}
                className="field__input"
                type="time"
                value={time}
                onChange={(event) => setTime(event.target.value)}
              />
            </div>
            <div className="field">
              <label className="field__label" htmlFor={`proposal-note-${interviewId}`}>
                {t('Nota (opcional)', 'Note (optional)')}
              </label>
              <input
                id={`proposal-note-${interviewId}`}
                className="field__input"
                value={note}
                onChange={(event) => setNote(event.target.value)}
              />
            </div>
          </div>

          <div className="row-actions">
            <Button loading={busy} onClick={propose}>
              {t('Proponer fecha', 'Propose date')}
            </Button>
          </div>
        </>
      ) : null}
    </div>
  )
}

function moment(value: string): string {
  return new Intl.DateTimeFormat('es-MX', {
    weekday: 'short',
    day: '2-digit',
    month: 'short',
    hour: '2-digit',
    minute: '2-digit',
  }).format(new Date(value))
}
