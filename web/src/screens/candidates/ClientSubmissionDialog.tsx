import { useCallback, useEffect, useState } from 'react'
import { ApiFailure } from '../../api/client'
import {
  listClientSubmissions,
  sendToClient,
  withdrawSubmission,
  type ClientSubmission,
} from '../../api/clients'
import { listOrganizations, type OrganizationSummary } from '../../api/org'
import { currentToken } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { dateTime } from '../../i18n/labels'

/**
 * V2-112. The agency sends the application to one client and follows the answer: the dialog lists
 * every submission with its status and lets the agency withdraw the one still waiting.
 */
export function ClientSubmissionDialog({
  applicationId,
  candidateName,
  onClose,
}: {
  applicationId: string
  candidateName: string
  onClose: () => void
}) {
  const [submissions, setSubmissions] = useState<ClientSubmission[]>([])
  const [organizations, setOrganizations] = useState<OrganizationSummary[]>([])
  const [organizationId, setOrganizationId] = useState('')
  const [loading, setLoading] = useState(true)
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<ApiFailure | null>(null)

  const load = useCallback(async () => {
    setSubmissions(await listClientSubmissions(currentToken(), applicationId))
  }, [applicationId])

  useEffect(() => {
    let alive = true

    Promise.all([load(), listOrganizations(currentToken())])
      .then(([, loadedOrganizations]) => {
        if (alive) {
          setOrganizations(
            loadedOrganizations.filter(
              (organization) => organization.kind === 'client' && organization.active,
            ),
          )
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

  async function run(action: () => Promise<unknown>) {
    setBusy(true)
    setFailure(null)

    try {
      await action()
      await load()
      setOrganizationId('')
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    } finally {
      setBusy(false)
    }
  }

  const sent = submissions.find((submission) => submission.status === 'sent')

  return (
    <section className="panel" role="dialog" aria-labelledby="client-submission-title">
      <h2 id="client-submission-title">Enviar a un cliente: {candidateName}</h2>
      <p className="meta">
        La agencia propone a la persona; el cliente responde. Un envío vigente por cliente.
      </p>

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'CONFLICT'
              ? 'Ya hay un envío vigente a ese cliente.'
              : failure.message || 'No se pudo completar el envío.'
          }
        />
      ) : null}

      {loading ? (
        <div className="sheet-loading" aria-busy="true">
          <span className="skeleton skeleton--field" />
        </div>
      ) : null}

      {!loading ? (
        <>
          {submissions.length === 0 ? (
            <p className="meta">Todavía no se ha enviado a ningún cliente.</p>
          ) : (
            <ul className="portal__sections">
              {submissions.map((submission) => (
                <li className="portal__section" key={submission.id}>
                  <div>
                    <p>{submission.organizationName}</p>
                    <p className="meta">
                      Enviado el {dateTime(submission.sentAt)}
                      {submission.reason ? ` · ${submission.reason}` : ''}
                    </p>
                  </div>
                  <span className={statusChip(submission.status)}>
                    {statusLabel(submission.status)}
                  </span>
                </li>
              ))}
            </ul>
          )}

          {sent ? (
            <div className="row-actions">
              <Button
                variant="quiet"
                loading={busy}
                onClick={() => void run(() => withdrawSubmission(currentToken(), sent.id))}
              >
                Retirar el envío vigente
              </Button>
            </div>
          ) : organizations.length === 0 ? (
            <p className="meta">No hay organizaciones cliente configuradas.</p>
          ) : (
            <div className="inline-fields">
              <div className="field">
                <label className="field__label" htmlFor="submission-client">
                  Organización cliente
                </label>
                <select
                  id="submission-client"
                  className="field__input"
                  value={organizationId}
                  onChange={(event) => setOrganizationId(event.target.value)}
                >
                  <option value="">Elige un cliente</option>
                  {organizations.map((organization) => (
                    <option key={organization.id} value={organization.id}>
                      {organization.name}
                    </option>
                  ))}
                </select>
              </div>
              <div className="row-actions">
                <Button
                  loading={busy}
                  disabled={organizationId === ''}
                  onClick={() => void run(() => sendToClient(currentToken(), applicationId, organizationId))}
                >
                  Enviar al cliente
                </Button>
              </div>
            </div>
          )}
        </>
      ) : null}

      <div className="form__actions">
        <Button variant="quiet" onClick={onClose}>
          Cerrar
        </Button>
      </div>
    </section>
  )
}

function statusLabel(status: ClientSubmission['status']): string {
  return status === 'accepted'
    ? 'Aceptado'
    : status === 'rejected'
      ? 'Rechazado'
      : status === 'withdrawn'
        ? 'Retirado'
        : 'Enviado'
}

function statusChip(status: ClientSubmission['status']): string {
  return status === 'accepted'
    ? 'chip chip--open'
    : status === 'rejected' || status === 'withdrawn'
      ? 'chip chip--paused'
      : 'chip'
}
