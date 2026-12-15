import { useEffect, useState } from 'react'
import { ApiFailure } from '../../api/client'
import {
  approveAdminApproval,
  listAdminApprovals,
  rejectAdminApproval,
  type AdminApproval,
} from '../../api/approvals'
import { currentToken } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { Field } from '../../components/Field'
import { Table } from '../../components/Table'
import { dateTime } from '../../i18n/labels'
import { t } from '../../i18n/language'

function actionLabel(action: AdminApproval['action']): string {
  return action === 'user.deactivate'
    ? t('Desactivar usuario', 'Deactivate user')
    : t('Borrar candidato', 'Erase candidate')
}

/**
 * G3. A destructive action is requested from its own screen and only a different administrator
 * can approve it. The queue is intentionally explicit: the target, the reason and the requester
 * are read before the second signature.
 */
export function AdminApprovalsScreen() {
  const [rows, setRows] = useState<AdminApproval[]>([])
  const [failure, setFailure] = useState<ApiFailure | null>(null)
  const [busy, setBusy] = useState<string | null>(null)
  const [rejecting, setRejecting] = useState<string | null>(null)
  const [reason, setReason] = useState('')

  function load() {
    listAdminApprovals(currentToken())
      .then(setRows)
      .catch((error) => setFailure(error instanceof ApiFailure ? error : null))
  }

  useEffect(load, [])

  async function approve(row: AdminApproval) {
    setBusy(row.id)
    setFailure(null)

    try {
      await approveAdminApproval(currentToken(), row.id)
      load()
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    } finally {
      setBusy(null)
    }
  }

  async function reject(row: AdminApproval) {
    if (reason.trim().length === 0) {
      return
    }

    setBusy(row.id)
    setFailure(null)

    try {
      await rejectAdminApproval(currentToken(), row.id, reason.trim())
      setRejecting(null)
      setReason('')
      load()
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    } finally {
      setBusy(null)
    }
  }

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>{t('Aprobaciones', 'Approvals')}</h1>
          <p className="meta">
            {t(
              'Desactivar una cuenta o borrar un candidato requiere dos administradores. La misma cuenta que solicita no puede aprobar.',
              'Deactivating an account or erasing a candidate requires two administrators. The account that requests cannot approve.',
            )}
          </p>
        </div>
      </header>

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'SECOND_ADMINISTRATOR_REQUIRED'
              ? t('Otra cuenta administradora tiene que decidir esta solicitud.', 'Another administrator account has to decide this request.')
              : failure.message ||
                t('No se pudo completar la operación.', 'The operation could not be completed.')
          }
        />
      ) : null}

      {rows.length === 0 ? (
        <p className="empty">{t('No hay solicitudes pendientes.', 'There are no pending requests.')}</p>
      ) : (
        <Table>
          <caption className="visually-hidden">{t('Solicitudes pendientes', 'Pending requests')}</caption>
          <thead>
            <tr>
              <th scope="col">{t('Acción', 'Action')}</th>
              <th scope="col">{t('Objetivo', 'Target')}</th>
              <th scope="col">{t('Motivo', 'Reason')}</th>
              <th scope="col">{t('Solicitó', 'Requested by')}</th>
              <th scope="col">{t('Fecha', 'Date')}</th>
              <th scope="col">{t('Decisión', 'Decision')}</th>
            </tr>
          </thead>
          <tbody>
            {rows.map((row) => (
              <tr key={row.id}>
                <td>{actionLabel(row.action)}</td>
                <td>{row.targetLabel}</td>
                <td>{row.reason ?? '—'}</td>
                <td>{row.requestedByEmail ?? row.requestedBy}</td>
                <td className="mono">{dateTime(row.requestedAt)}</td>
                <td>
                  {rejecting === row.id ? (
                    <div className="form">
                      <Field
                        label={t('Motivo del rechazo', 'Rejection reason')}
                        type="text"
                        value={reason}
                        onChange={setReason}
                        autoComplete="off"
                        disabled={busy === row.id}
                      />
                      <div className="form__actions">
                        <Button
                          loading={busy === row.id}
                          disabled={reason.trim().length === 0}
                          onClick={() => void reject(row)}
                        >
                          {t('Confirmar rechazo', 'Confirm rejection')}
                        </Button>
                        <Button
                          variant="quiet"
                          disabled={busy === row.id}
                          onClick={() => {
                            setRejecting(null)
                            setReason('')
                          }}
                        >
                          {t('Cancelar', 'Cancel')}
                        </Button>
                      </div>
                    </div>
                  ) : (
                    <div className="row-actions">
                      <Button loading={busy === row.id} onClick={() => void approve(row)}>
                        {t('Aprobar', 'Approve')}
                      </Button>
                      <Button
                        variant="quiet"
                        disabled={busy === row.id}
                        onClick={() => {
                          setRejecting(row.id)
                          setReason('')
                        }}
                      >
                        {t('Rechazar', 'Reject')}
                      </Button>
                    </div>
                  )}
                </td>
              </tr>
            ))}
          </tbody>
        </Table>
      )}
    </article>
  )
}
