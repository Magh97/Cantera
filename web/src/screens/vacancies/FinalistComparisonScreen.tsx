import { useCallback, useEffect, useState } from 'react'
import { Link, useParams } from 'react-router'
import { ApiFailure } from '../../api/client'
import { confirmFinalist, proposeFinalist, rejectFinalist } from '../../api/finalists'
import { getFinalists, type FinalistColumn, type FinalistComparison } from '../../api/pipeline'
import { currentToken, signedInProfile } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { ScrollTable } from '../../components/Table'
import { t } from '../../i18n/language'
import { finalistState, screeningResult, scoreText } from '../../i18n/labels'

/**
 * UI.md section 8, `Finalist comparison`. One row per attribute and one column per finalist, because
 * a comparison is read down the columns, not across a list of cards. Fewer than two finalists is a
 * state, not an error: the screen says what is missing and where to move somebody.
 *
 * V2-062. The finalist is a state on the application, so the same table proposes it and shows where
 * it stands. Rejecting from here asks for the reason and returns the application to the stage it
 * came from, because a candidate who did not pass does not hold the search.
 */
export function FinalistComparisonScreen() {
  const { id } = useParams()
  const profile = signedInProfile()
  const canOffer =
    profile?.roles.some((role) => role === 'recruiter' || role === 'administrator') ?? false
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
  const canReject =
    profile?.roles.some((role) => role === 'rh_manager' || role === 'administrator') ?? false
  const [comparison, setComparison] = useState<FinalistComparison | null>(null)
  const [loading, setLoading] = useState(true)
  const [failure, setFailure] = useState<ApiFailure | null>(null)
  const [notice, setNotice] = useState<string | null>(null)
  const [busy, setBusy] = useState<string | null>(null)
  const [rejecting, setRejecting] = useState<FinalistColumn | null>(null)
  const [reason, setReason] = useState('')

  const load = useCallback(async () => {
    if (!id) {
      return
    }

    setComparison(await getFinalists(currentToken(), id))
  }, [id])

  useEffect(() => {
    let alive = true

    if (!id) {
      return
    }

    getFinalists(currentToken(), id)
      .then((loaded) => {
        if (alive) {
          setComparison(loaded)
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
  }, [id])

  async function run(key: string, action: () => Promise<unknown>, message: string) {
    setBusy(key)
    setFailure(null)
    setNotice(null)

    try {
      await action()
      await load()
      setNotice(message)
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    } finally {
      setBusy(null)
    }
  }

  function propose(finalist: FinalistColumn) {
    void run(
      finalist.applicationId,
      () => proposeFinalist(currentToken(), finalist.applicationId),
      t(
        `Finalista propuesto: ${finalist.candidateName}.`,
        `Finalist proposed: ${finalist.candidateName}.`,
      ),
    )
  }

  function confirm(finalist: FinalistColumn) {
    if (!finalist.finalistId) {
      return
    }

    void run(
      finalist.applicationId,
      () => confirmFinalist(currentToken(), finalist.finalistId!),
      t(
        `${finalist.candidateName} quedó confirmado como finalista.`,
        `${finalist.candidateName} was confirmed as a finalist.`,
      ),
    )
  }

  function reject() {
    if (!rejecting?.finalistId) {
      return
    }

    if (reason.trim().length < 10) {
      setFailure(
        new ApiFailure({
          code: 'VALIDATION_FAILED',
          message: t(
            'El rechazo necesita un motivo de al menos 10 caracteres.',
            'Rejection needs a reason of at least 10 characters.',
          ),
          correlationId: '',
        }),
      )
      return
    }

    const target = rejecting
    void run(
      target.applicationId,
      async () => {
        await rejectFinalist(currentToken(), target.finalistId!, reason.trim())
        setRejecting(null)
        setReason('')
      },
      t(
        `${target.candidateName} quedó rechazado y volvió a la etapa anterior.`,
        `${target.candidateName} was rejected and returned to the previous stage.`,
      ),
    )
  }

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>
            {comparison
              ? t(`Finalistas · ${comparison.vacancyTitle}`, `Finalists · ${comparison.vacancyTitle}`)
              : t('Finalistas', 'Finalists')}
          </h1>
          <p className="meta">
            {t(
              'Filtro, promedio ponderado, días en etapa, canal y entrevistas, lado a lado.',
              'Screening, weighted average, days in stage, channel and interviews, side by side.',
            )}
          </p>
        </div>
        <div className="row-actions">
          {id ? (
            <Link className="link" to={`/vacantes/${id}/embudo`}>
              {t('Ver el embudo', 'View the pipeline')}
            </Link>
          ) : null}
          {id ? (
            <Link className="link" to={`/vacantes/${id}`}>
              {t('Ver la vacante', 'View the vacancy')}
            </Link>
          ) : null}
        </div>
      </header>

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'NETWORK_UNREACHABLE'
              ? t('Sin conexión con el servidor.', 'No connection to the server.')
              : failure.message ||
                t(
                  'No se pudo completar la acción sobre el finalista.',
                  'The action on the finalist could not be completed.',
                )
          }
        />
      ) : null}

      {notice ? (
        <p className="notice" role="status">
          {notice}
        </p>
      ) : null}

      {loading ? (
        <div className="sheet-loading" aria-busy="true">
          <span className="skeleton skeleton--field" />
          <span className="skeleton skeleton--field" />
        </div>
      ) : null}

      {!loading && comparison && comparison.finalists.length < 2 ? (
        <div className="empty">
          <p>
            {t(
              `Hay ${comparison.finalists.length} finalista${comparison.finalists.length === 1 ? '' : 's'}. Se necesitan al menos dos para comparar; mueve otro prospecto a Finalista desde el embudo.`,
              `There ${comparison.finalists.length === 1 ? 'is' : 'are'} ${comparison.finalists.length} finalist${comparison.finalists.length === 1 ? '' : 's'}. At least two are needed to compare; move another prospect to Finalist from the pipeline.`,
            )}
          </p>
        </div>
      ) : null}

      {!loading && comparison && comparison.finalists.length >= 2 ? (
        <ScrollTable
          className="compare"
          label={t('Finalistas comparados por atributo', 'Finalists compared by attribute')}
        >
          <caption className="visually-hidden">
            {t('Finalistas comparados por atributo', 'Finalists compared by attribute')}
          </caption>
          <thead>
            <tr>
              <th scope="col">{t('Atributo', 'Attribute')}</th>
              {comparison.finalists.map((finalist) => (
                <th scope="col" key={finalist.applicationId}>
                  <Link className="link" to={`/candidatos/${finalist.candidateId}`}>
                    {finalist.candidateName}
                  </Link>
                  <span className="meta"> {finalist.candidateEmail}</span>
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            <tr>
              <th scope="row">{t('Filtro', 'Screening')}</th>
              {comparison.finalists.map((finalist) => (
                <td key={finalist.applicationId}>
                  {screeningResult(finalist.screeningResult) ?? '—'}
                </td>
              ))}
            </tr>
            <tr>
              <th scope="row">{t('Promedio ponderado', 'Weighted average')}</th>
              {comparison.finalists.map((finalist) => (
                <td className="mono" key={finalist.applicationId}>
                  {scoreText(finalist.weightedScore) ?? (
                    <span className="meta">{t('Sin calificar', 'Not scored')}</span>
                  )}
                </td>
              ))}
            </tr>
            <tr>
              <th scope="row">{t('Días en etapa', 'Days in stage')}</th>
              {comparison.finalists.map((finalist) => (
                <td className="mono" key={finalist.applicationId}>
                  {finalist.daysInStage}
                </td>
              ))}
            </tr>
            <tr>
              <th scope="row">{t('Canal', 'Channel')}</th>
              {comparison.finalists.map((finalist) => (
                <td key={finalist.applicationId}>{finalist.sourceChannelName}</td>
              ))}
            </tr>
            <tr>
              <th scope="row">{t('Entrevistas', 'Interviews')}</th>
              {comparison.finalists.map((finalist) => (
                <td className="mono" key={finalist.applicationId}>
                  {finalist.interviewCount}
                </td>
              ))}
            </tr>
            <tr>
              <th scope="row">{t('Revisión', 'Review')}</th>
              {comparison.finalists.map((finalist) => (
                <td key={finalist.applicationId}>
                  {finalist.needsReview ? (
                    <span className="chip chip--paused">{t('Revisión', 'Review')}</span>
                  ) : (
                    '—'
                  )}
                </td>
              ))}
            </tr>
            <tr>
              <th scope="row">{t('Finalista', 'Finalist')}</th>
              {comparison.finalists.map((finalist) => (
                <td key={finalist.applicationId}>
                  {finalist.finalistStatus ? (
                    <div className="row-actions">
                      <span className={finalistChip(finalist.finalistStatus)}>
                        {finalistState(finalist.finalistStatus)}
                      </span>
                      {finalist.finalistStatus === 'proposed' && canConfirm ? (
                        <button
                          type="button"
                          className="link"
                          disabled={busy === finalist.applicationId}
                          onClick={() => confirm(finalist)}
                        >
                          {t('Confirmar', 'Confirm')}
                        </button>
                      ) : null}
                      {canReject &&
                      (finalist.finalistStatus === 'proposed' ||
                        finalist.finalistStatus === 'confirmed') ? (
                        <button
                          type="button"
                          className="link"
                          onClick={() => {
                            setReason('')
                            setRejecting(finalist)
                          }}
                        >
                          {t('Rechazar', 'Reject')}
                        </button>
                      ) : null}
                    </div>
                  ) : canPropose ? (
                    <Button
                      loading={busy === finalist.applicationId}
                      onClick={() => propose(finalist)}
                    >
                      {t('Proponer finalista', 'Propose finalist')}
                    </Button>
                  ) : (
                    <span className="meta">{t('Sin proponer', 'Not proposed')}</span>
                  )}
                </td>
              ))}
            </tr>
            {canOffer ? (
              <tr>
                <th scope="row">{t('Oferta', 'Offer')}</th>
                {comparison.finalists.map((finalist) => (
                  <td key={finalist.applicationId}>
                    <Link
                      className="link"
                      to={`/vacantes/${id}/postulaciones/${finalist.applicationId}/oferta`}
                    >
                      {t('Gestionar oferta', 'Manage offer')}
                    </Link>
                  </td>
                ))}
              </tr>
            ) : null}
            {canOffer ? (
              <tr>
                <th scope="row">{t('Contrato', 'Contract')}</th>
                {comparison.finalists.map((finalist) => (
                  <td key={finalist.applicationId}>
                    <Link
                      className="link"
                      to={`/vacantes/${id}/postulaciones/${finalist.applicationId}/contrato`}
                    >
                      {t('Gestionar contrato', 'Manage contract')}
                    </Link>
                  </td>
                ))}
              </tr>
            ) : null}
          </tbody>
        </ScrollTable>
      ) : null}

      {rejecting ? (
        <section className="portal__form" aria-labelledby="reject-finalist">
          <h2 id="reject-finalist">
            {t('Rechazar a', 'Reject')} {rejecting.candidateName}
          </h2>
          <p className="meta">
            {t(
              'El rechazo devuelve al prospecto a la etapa anterior y deja el motivo en la bitácora.',
              'Rejection returns the prospect to the previous stage and logs the reason.',
            )}
          </p>
          <div className="field">
            <label className="field__label" htmlFor="finalist-reason">
              {t('Motivo del rechazo', 'Rejection reason')}
            </label>
            <textarea
              id="finalist-reason"
              className="field__input field__textarea"
              rows={3}
              value={reason}
              onChange={(event) => setReason(event.target.value)}
            />
          </div>
          <div className="row-actions">
            <Button loading={busy === rejecting.applicationId} onClick={reject}>
              {t('Confirmar rechazo', 'Confirm rejection')}
            </Button>
            <Button variant="quiet" onClick={() => setRejecting(null)}>
              {t('Cancelar', 'Cancel')}
            </Button>
          </div>
        </section>
      ) : null}
    </article>
  )
}

function finalistChip(status: string): string {
  if (status === 'rejected') {
    return 'chip chip--paused'
  }

  if (status === 'validated' || status === 'confirmed') {
    return 'chip chip--open'
  }

  if (status === 'contracted') {
    return 'chip chip--closed_filled'
  }

  return 'chip'
}
