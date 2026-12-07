import { useCallback, useEffect, useState } from 'react'
import { ApiFailure } from '../../api/client'
import {
  interviewProposals,
  proposeInterviewDate,
  respondInterviewProposal,
  type InterviewProposal,
} from '../../api/interviews'
import { currentToken } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'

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
      setFailure(new ApiFailure({ code: 'VALIDATION_FAILED', message: 'Elige la fecha.', correlationId: '' }))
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
        message: 'El rechazo necesita un motivo de al menos 10 caracteres.',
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
        {open ? 'Ocultar fechas' : 'Proponer o responder fecha'}
      </button>

      {open ? (
        <>
          {failure ? (
            <ErrorNotice
              failure={failure}
              message={
                failure.code === 'FORBIDDEN'
                  ? 'Quien propone la fecha no puede responderla; espera la respuesta del otro lado.'
                  : failure.message || 'No se pudo completar la negociación.'
              }
            />
          ) : null}

          {pending ? (
            <div className="portal__form">
              <p>
                Propuesta vigente:{' '}
                <strong className="mono">{moment(pending.scheduledAt)}</strong>{' '}
                <span className="meta">por {pending.proposedByName ?? 'la contraparte'}</span>
              </p>
              {pending.reason ? <p className="meta">{pending.reason}</p> : null}

              {rejecting ? (
                <div className="field">
                  <label className="field__label" htmlFor={`proposal-reason-${interviewId}`}>
                    Motivo del rechazo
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
                      Confirmar rechazo
                    </Button>
                    <Button variant="quiet" onClick={() => setRejecting(false)}>
                      Cancelar
                    </Button>
                  </div>
                </div>
              ) : (
                <div className="row-actions">
                  <Button loading={busy} onClick={() => respond('accepted')}>
                    Aceptar fecha
                  </Button>
                  <Button variant="quiet" onClick={() => setRejecting(true)}>
                    Rechazar
                  </Button>
                </div>
              )}
            </div>
          ) : (
            <p className="meta">No hay una propuesta vigente para esta entrevista.</p>
          )}

          <div className="inline-fields">
            <div className="field">
              <label className="field__label" htmlFor={`proposal-date-${interviewId}`}>
                Fecha propuesta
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
                Hora propuesta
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
                Nota (opcional)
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
              Proponer fecha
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
