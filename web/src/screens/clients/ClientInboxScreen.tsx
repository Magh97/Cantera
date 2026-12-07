import { useCallback, useEffect, useState } from 'react'
import { ApiFailure } from '../../api/client'
import {
  acceptSubmission,
  listClientInbox,
  rejectSubmission,
  type ClientSubmission,
} from '../../api/clients'
import { listOrganizations, type OrganizationSummary } from '../../api/org'
import { currentToken } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { dateTime } from '../../i18n/labels'

/**
 * V2-114. The client inbox: only the submissions of its organization, with accept or reject (a
 * reason of ten characters) and the candidate and vacancy of each proposal.
 */
export function ClientInboxScreen() {
  const [organizations, setOrganizations] = useState<OrganizationSummary[]>([])
  const [organizationId, setOrganizationId] = useState('')
  const [submissions, setSubmissions] = useState<ClientSubmission[]>([])
  const [rejecting, setRejecting] = useState<ClientSubmission | null>(null)
  const [reason, setReason] = useState('')
  const [loading, setLoading] = useState(true)
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<ApiFailure | null>(null)

  useEffect(() => {
    let alive = true

    listOrganizations(currentToken())
      .then((loaded) => {
        if (!alive) {
          return
        }

        const clients = loaded.filter((row) => row.kind === 'client' && row.active)
        setOrganizations(clients)
        setOrganizationId(clients[0]?.id ?? '')
        setLoading(clients.length === 0)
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
  }, [])

  const load = useCallback(async () => {
    if (!organizationId) {
      setSubmissions([])
      setLoading(false)
      return
    }

    setSubmissions(await listClientInbox(currentToken(), organizationId))
    setLoading(false)
  }, [organizationId])

  useEffect(() => {
    let alive = true

    load().catch((error) => {
      if (alive) {
        setFailure(error instanceof ApiFailure ? error : null)
        setLoading(false)
      }
    })

    return () => {
      alive = false
    }
  }, [load])

  async function run(action: () => Promise<unknown>) {
    setBusy(true)
    setFailure(null)

    try {
      await action()
      await load()
      setRejecting(null)
      setReason('')
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    } finally {
      setBusy(false)
    }
  }

  function reject() {
    if (!rejecting) {
      return
    }

    if (reason.trim().length < 10) {
      setFailure(
        new ApiFailure({
          code: 'VALIDATION_FAILED',
          message: 'El rechazo necesita un motivo de al menos 10 caracteres.',
          correlationId: '',
        }),
      )
      return
    }

    void run(() => rejectSubmission(currentToken(), rejecting.id, reason.trim()))
  }

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>Envíos recibidos</h1>
          <p className="meta">
            Los candidatos que la agencia propone a tu organización. Responde aceptando o rechazando
            con motivo.
          </p>
        </div>
        {organizations.length > 1 ? (
          <label className="portal__choice">
            <span>Organización</span>
            <select
              className="field__input"
              value={organizationId}
              onChange={(event) => setOrganizationId(event.target.value)}
            >
              {organizations.map((organization) => (
                <option key={organization.id} value={organization.id}>
                  {organization.name}
                </option>
              ))}
            </select>
          </label>
        ) : null}
      </header>

      {failure ? (
        <ErrorNotice failure={failure} message={failure.message || 'No se pudo leer la bandeja.'} />
      ) : null}

      {loading ? (
        <div className="sheet-loading" aria-busy="true">
          <span className="skeleton skeleton--field" />
        </div>
      ) : null}

      {!loading && organizations.length === 0 ? (
        <div className="empty">
          <p>Tu cuenta no tiene una organización cliente asignada.</p>
        </div>
      ) : null}

      {!loading && submissions.length === 0 && organizations.length > 0 ? (
        <div className="empty">
          <p>No hay envíos para esta organización.</p>
        </div>
      ) : null}

      {!loading
        ? submissions.map((submission) => (
            <section className="panel" key={submission.id} aria-label={submission.candidateName}>
              <h2>{submission.candidateName}</h2>
              <p className="meta">
                {submission.vacancyTitle} · enviado el {dateTime(submission.sentAt)}
              </p>
              <p>
                <span className={statusChip(submission.status)}>{statusLabel(submission.status)}</span>
                {submission.reason ? <span className="meta"> · {submission.reason}</span> : null}
              </p>

              {submission.status === 'sent' ? (
                rejecting?.id === submission.id ? (
                  <div className="field">
                    <label className="field__label" htmlFor={`reject-${submission.id}`}>
                      Motivo del rechazo
                    </label>
                    <textarea
                      id={`reject-${submission.id}`}
                      className="field__input field__textarea"
                      rows={3}
                      value={reason}
                      onChange={(event) => setReason(event.target.value)}
                    />
                    <div className="row-actions">
                      <Button loading={busy} onClick={reject}>
                        Confirmar rechazo
                      </Button>
                      <Button variant="quiet" onClick={() => setRejecting(null)}>
                        Cancelar
                      </Button>
                    </div>
                  </div>
                ) : (
                  <div className="row-actions">
                    <Button
                      loading={busy}
                      onClick={() => void run(() => acceptSubmission(currentToken(), submission.id))}
                    >
                      Aceptar
                    </Button>
                    <Button variant="quiet" onClick={() => setRejecting(submission)}>
                      Rechazar
                    </Button>
                  </div>
                )
              ) : null}
            </section>
          ))
        : null}
    </article>
  )
}

function statusLabel(status: ClientSubmission['status']): string {
  return status === 'accepted'
    ? 'Aceptado'
    : status === 'rejected'
      ? 'Rechazado'
      : status === 'withdrawn'
        ? 'Retirado'
        : 'Pendiente'
}

function statusChip(status: ClientSubmission['status']): string {
  return status === 'accepted'
    ? 'chip chip--open'
    : status === 'rejected' || status === 'withdrawn'
      ? 'chip chip--paused'
      : 'chip'
}
