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
import { t } from '../../i18n/language'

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
          message: t(
            'El rechazo necesita un motivo de al menos 10 caracteres.',
            'The rejection needs a reason of at least 10 characters.',
          ),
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
          <h1>{t('Envíos recibidos', 'Received submissions')}</h1>
          <p className="meta">
            {t(
              'Los candidatos que la agencia propone a tu organización. Responde aceptando o rechazando con motivo.',
              'The candidates the agency proposes to your organization. Respond by accepting or rejecting with a reason.',
            )}
          </p>
        </div>
        {organizations.length > 1 ? (
          <label className="portal__choice">
            <span>{t('Organización', 'Organization')}</span>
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
        <ErrorNotice failure={failure} message={failure.message || t('No se pudo leer la bandeja.', 'The inbox could not be read.')} />
      ) : null}

      {loading ? (
        <div className="sheet-loading" aria-busy="true">
          <span className="skeleton skeleton--field" />
        </div>
      ) : null}

      {!loading && organizations.length === 0 ? (
        <div className="empty">
          <p>{t('Tu cuenta no tiene una organización cliente asignada.', 'Your account has no client organization assigned.')}</p>
        </div>
      ) : null}

      {!loading && submissions.length === 0 && organizations.length > 0 ? (
        <div className="empty">
          <p>{t('No hay envíos para esta organización.', 'There are no submissions for this organization.')}</p>
        </div>
      ) : null}

      {!loading
        ? submissions.map((submission) => (
            <section className="panel" key={submission.id} aria-label={submission.candidateName}>
              <h2>{submission.candidateName}</h2>
              <p className="meta">
                {submission.vacancyTitle}{t(' · enviado el ', ' · sent on ')}{dateTime(submission.sentAt)}
              </p>
              <p>
                <span className={statusChip(submission.status)}>{statusLabel(submission.status)}</span>
                {submission.reason ? <span className="meta"> · {submission.reason}</span> : null}
              </p>

              {submission.status === 'sent' ? (
                rejecting?.id === submission.id ? (
                  <div className="field">
                    <label className="field__label" htmlFor={`reject-${submission.id}`}>
                      {t('Motivo del rechazo', 'Rejection reason')}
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
                        {t('Confirmar rechazo', 'Confirm rejection')}
                      </Button>
                      <Button variant="quiet" onClick={() => setRejecting(null)}>
                        {t('Cancelar', 'Cancel')}
                      </Button>
                    </div>
                  </div>
                ) : (
                  <div className="row-actions">
                    <Button
                      loading={busy}
                      onClick={() => void run(() => acceptSubmission(currentToken(), submission.id))}
                    >
                      {t('Aceptar', 'Accept')}
                    </Button>
                    <Button variant="quiet" onClick={() => setRejecting(submission)}>
                      {t('Rechazar', 'Reject')}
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
    ? t('Aceptado', 'Accepted')
    : status === 'rejected'
      ? t('Rechazado', 'Rejected')
      : status === 'withdrawn'
        ? t('Retirado', 'Withdrawn')
        : t('Pendiente', 'Pending')
}

function statusChip(status: ClientSubmission['status']): string {
  return status === 'accepted'
    ? 'chip chip--open'
    : status === 'rejected' || status === 'withdrawn'
      ? 'chip chip--paused'
      : 'chip'
}
