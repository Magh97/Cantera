import { useCallback, useEffect, useState } from 'react'
import { ApiFailure } from '../../api/client'
import {
  confirmFinalist,
  getFinalist,
  getFinalistChecklist,
  proposeFinalist,
  rejectFinalist,
  validateFinalist,
  type Finalist,
  type FinalistChecklist,
} from '../../api/finalists'
import { currentToken, signedInProfile } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { dateTime, finalistState } from '../../i18n/labels'
import { t } from '../../i18n/language'

/**
 * V2-063. The finalist from the ficha: the requester or the client confirms a proposed finalist, and
 * RH validates it with the nine points in sight, so the decision and its checklist are read together.
 */
export function FinalistDialog({
  applicationId,
  candidateName,
  onClose,
  onChanged,
}: {
  applicationId: string
  candidateName: string
  onClose: () => void
  onChanged: () => void
}) {
  const profile = signedInProfile()
  const canPropose =
    profile?.roles.some(
      (role) => role === 'recruiter' || role === 'rh_manager' || role === 'administrator',
    ) ?? false
  const canConfirm =
    profile?.roles.some(
      (role) =>
        role === 'requester' ||
        role === 'recruiter' ||
        role === 'rh_manager' ||
        role === 'administrator',
    ) ?? false
  const canValidate =
    profile?.roles.some((role) => role === 'rh_manager' || role === 'administrator') ?? false
  const canReject = canValidate
  const [finalist, setFinalist] = useState<Finalist | null>(null)
  const [checklist, setChecklist] = useState<FinalistChecklist | null>(null)
  const [loading, setLoading] = useState(true)
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<ApiFailure | null>(null)
  const [rejecting, setRejecting] = useState(false)
  const [reason, setReason] = useState('')

  const load = useCallback(async () => {
    const current = await getFinalist(currentToken(), applicationId)
    setFinalist(current)

    if (canValidate) {
      setChecklist(await getFinalistChecklist(currentToken(), applicationId))
    }
  }, [applicationId, canValidate])

  useEffect(() => {
    let alive = true

    load()
      .catch((error) => alive && setFailure(error instanceof ApiFailure ? error : null))
      .finally(() => alive && setLoading(false))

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
      onChanged()
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    } finally {
      setBusy(false)
    }
  }

  function reject() {
    if (!finalist) {
      return
    }

    if (reason.trim().length < 10) {
      setFailure(
        new ApiFailure({
          code: 'VALIDATION_FAILED',
          message: t(
            'El rechazo necesita un motivo de al menos 10 caracteres.',
            'A rejection requires a reason of at least 10 characters.',
          ),
          correlationId: '',
        }),
      )
      return
    }

    const why = reason.trim()
    void run(async () => {
      await rejectFinalist(currentToken(), finalist.id, why)
      setRejecting(false)
      setReason('')
    })
  }

  const blocked = checklist?.items.filter((item) => !item.ready) ?? []

  return (
    <section className="panel" role="dialog" aria-labelledby="finalist-titulo">
      <h2 id="finalist-titulo">
        {t('Finalista de ', 'Finalist for ')}
        {candidateName}
      </h2>
      <p className="meta">
        {t(
          'Propuesto, confirmado y validado: cada paso queda con su actor y su fecha.',
          'Proposed, confirmed and validated: each step keeps its actor and date.',
        )}
      </p>

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'REQUEST_INCOMPLETE'
              ? t(
                  'La lista de validación tiene puntos pendientes; complétalos antes de validar.',
                  'The validation checklist has pending points; complete them before validating.',
                )
              : failure.message || t('No se pudo completar la acción sobre el finalista.', 'The action on the finalist could not be completed.')
          }
        />
      ) : null}

      {loading ? (
        <div className="sheet-loading" aria-busy="true">
          <span className="skeleton skeleton--field" />
        </div>
      ) : finalist ? (
        <>
          <p>
            <span className="chip">{finalistState(finalist.status)}</span>
            <span className="meta">
              {t(' · propuesto el ', ' · proposed on ')}
              {dateTime(finalist.proposedAt)}
            </span>
          </p>
          {finalist.confirmedAt ? (
            <p className="meta">
              {t('Confirmado el ', 'Confirmed on ')}
              {dateTime(finalist.confirmedAt)}.
            </p>
          ) : null}
          {finalist.validatedAt ? (
            <p className="meta">
              {t('Validado el ', 'Validated on ')}
              {dateTime(finalist.validatedAt)}.
            </p>
          ) : null}
          {finalist.rejectionReason ? (
            <p className="meta">
              {t('Motivo del rechazo: ', 'Rejection reason: ')}
              {finalist.rejectionReason}
            </p>
          ) : null}

          {(finalist.status === 'proposed' || finalist.status === 'confirmed') && canReject ? (
            rejecting ? (
              <div className="field">
                <label className="field__label" htmlFor={`finalist-reason-${finalist.id}`}>
                  {t('Motivo del rechazo', 'Rejection reason')}
                </label>
                <textarea
                  id={`finalist-reason-${finalist.id}`}
                  className="field__input field__textarea"
                  rows={3}
                  value={reason}
                  onChange={(event) => setReason(event.target.value)}
                />
                <p className="meta">
                  {t(
                    'El rechazo devuelve la postulación a la etapa anterior y queda en la bitácora.',
                    'Rejection returns the application to the previous stage and is recorded in the activity log.',
                  )}
                </p>
                <div className="row-actions">
                  <Button loading={busy} onClick={reject}>
                    {t('Confirmar rechazo', 'Confirm rejection')}
                  </Button>
                  <Button variant="quiet" onClick={() => setRejecting(false)}>
                    {t('Cancelar', 'Cancel')}
                  </Button>
                </div>
              </div>
            ) : (
              <div className="row-actions">
                <button type="button" className="link" onClick={() => setRejecting(true)}>
                  {t('Rechazar finalista', 'Reject finalist')}
                </button>
              </div>
            )
          ) : null}

          {finalist.status === 'proposed' && canConfirm ? (
            <div className="row-actions">
              <Button loading={busy} onClick={() => void run(() => confirmFinalist(currentToken(), finalist.id))}>
                {t('Confirmar finalista', 'Confirm finalist')}
              </Button>
            </div>
          ) : null}

          {finalist.status === 'confirmed' && canValidate ? (
            <>
              <h3>{t('Lista de validación', 'Validation checklist')}</h3>
              {checklist ? (
                <>
                  <ul className="portal__sections">
                    {checklist.items.map((item) => (
                      <li className="portal__section" key={item.key}>
                        <div>
                          <p>{item.name}</p>
                          <p className="meta">
                            {item.detail ?? (item.ready ? t('Listo', 'Ready') : t('Pendiente', 'Pending'))}
                          </p>
                        </div>
                        <span className="tag">{item.ready ? t('Listo', 'Ready') : t('Pendiente', 'Pending')}</span>
                      </li>
                    ))}
                  </ul>
                  {blocked.length > 0 ? (
                    <p className="meta" aria-live="polite">
                      {t('Faltan ', 'Missing ')}
                      {blocked.length}
                      {t(' punto', ' point')}
                      {blocked.length === 1 ? '' : 's'}:{' '}
                      {blocked.map((item) => item.name).join(', ')}.
                    </p>
                  ) : null}
                </>
              ) : (
                <p className="meta">{t('Cargando la lista de validación…', 'Loading the validation checklist…')}</p>
              )}
              <div className="row-actions">
                <Button
                  loading={busy}
                  disabled={!checklist?.ready}
                  onClick={() => void run(() => validateFinalist(currentToken(), finalist.id))}
                >
                  {t('Validar finalista', 'Validate finalist')}
                </Button>
              </div>
            </>
          ) : null}
        </>
      ) : (
        <div className="empty">
          <p>{t('Esta postulación no tiene finalista.', 'This application has no finalist.')}</p>
          {canPropose ? (
            <Button
              loading={busy}
              onClick={() => void run(() => proposeFinalist(currentToken(), applicationId))}
            >
              {t('Proponer finalista', 'Propose finalist')}
            </Button>
          ) : null}
        </div>
      )}

      <div className="form__actions">
        <Button variant="quiet" onClick={onClose}>
          {t('Cerrar', 'Close')}
        </Button>
      </div>
    </section>
  )
}
