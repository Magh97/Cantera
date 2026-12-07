import { useCallback, useEffect, useState } from 'react'
import { Link, useParams } from 'react-router'
import { ApiFailure } from '../../api/client'
import { confirmFinalist, proposeFinalist, rejectFinalist } from '../../api/finalists'
import { getFinalists, type FinalistColumn, type FinalistComparison } from '../../api/pipeline'
import { currentToken, signedInProfile } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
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
      `Finalista propuesto: ${finalist.candidateName}.`,
    )
  }

  function confirm(finalist: FinalistColumn) {
    if (!finalist.finalistId) {
      return
    }

    void run(
      finalist.applicationId,
      () => confirmFinalist(currentToken(), finalist.finalistId!),
      `${finalist.candidateName} quedó confirmado como finalista.`,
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
          message: 'El rechazo necesita un motivo de al menos 10 caracteres.',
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
      `${target.candidateName} quedó rechazado y su postulación regresó a la etapa anterior.`,
    )
  }

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>{comparison ? `Finalistas · ${comparison.vacancyTitle}` : 'Finalistas'}</h1>
          <p className="meta">
            Filtro, promedio ponderado, días en etapa, canal y entrevistas, lado a lado.
          </p>
        </div>
        <div className="row-actions">
          {id ? (
            <Link className="link" to={`/vacantes/${id}/embudo`}>
              Ver el embudo
            </Link>
          ) : null}
          {id ? (
            <Link className="link" to={`/vacantes/${id}`}>
              Ver la vacante
            </Link>
          ) : null}
        </div>
      </header>

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'NETWORK_UNREACHABLE'
              ? 'Sin conexión con el servidor.'
              : failure.message || 'No se pudo completar la acción sobre el finalista.'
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
            Hay {comparison.finalists.length} finalista
            {comparison.finalists.length === 1 ? '' : 's'}. Se necesitan al menos dos para comparar; mueve
            otra postulación a Finalista desde el embudo.
          </p>
        </div>
      ) : null}

      {!loading && comparison && comparison.finalists.length >= 2 ? (
        <table className="table compare">
          <caption className="visually-hidden">Finalistas comparados por atributo</caption>
          <thead>
            <tr>
              <th scope="col">Atributo</th>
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
              <th scope="row">Filtro</th>
              {comparison.finalists.map((finalist) => (
                <td key={finalist.applicationId}>
                  {screeningResult(finalist.screeningResult) ?? '—'}
                </td>
              ))}
            </tr>
            <tr>
              <th scope="row">Promedio ponderado</th>
              {comparison.finalists.map((finalist) => (
                <td className="mono" key={finalist.applicationId}>
                  {scoreText(finalist.weightedScore) ?? <span className="meta">Sin calificar</span>}
                </td>
              ))}
            </tr>
            <tr>
              <th scope="row">Días en etapa</th>
              {comparison.finalists.map((finalist) => (
                <td className="mono" key={finalist.applicationId}>
                  {finalist.daysInStage}
                </td>
              ))}
            </tr>
            <tr>
              <th scope="row">Canal</th>
              {comparison.finalists.map((finalist) => (
                <td key={finalist.applicationId}>{finalist.sourceChannelName}</td>
              ))}
            </tr>
            <tr>
              <th scope="row">Entrevistas</th>
              {comparison.finalists.map((finalist) => (
                <td className="mono" key={finalist.applicationId}>
                  {finalist.interviewCount}
                </td>
              ))}
            </tr>
            <tr>
              <th scope="row">Revisión</th>
              {comparison.finalists.map((finalist) => (
                <td key={finalist.applicationId}>
                  {finalist.needsReview ? <span className="chip chip--paused">Revisión</span> : '—'}
                </td>
              ))}
            </tr>
            <tr>
              <th scope="row">Finalista</th>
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
                          Confirmar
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
                          Rechazar
                        </button>
                      ) : null}
                    </div>
                  ) : canPropose ? (
                    <Button
                      loading={busy === finalist.applicationId}
                      onClick={() => propose(finalist)}
                    >
                      Proponer finalista
                    </Button>
                  ) : (
                    <span className="meta">Sin proponer</span>
                  )}
                </td>
              ))}
            </tr>
            {canOffer ? (
              <tr>
                <th scope="row">Oferta</th>
                {comparison.finalists.map((finalist) => (
                  <td key={finalist.applicationId}>
                    <Link
                      className="link"
                      to={`/vacantes/${id}/postulaciones/${finalist.applicationId}/oferta`}
                    >
                      Gestionar oferta
                    </Link>
                  </td>
                ))}
              </tr>
            ) : null}
            {canOffer ? (
              <tr>
                <th scope="row">Contrato</th>
                {comparison.finalists.map((finalist) => (
                  <td key={finalist.applicationId}>
                    <Link
                      className="link"
                      to={`/vacantes/${id}/postulaciones/${finalist.applicationId}/contrato`}
                    >
                      Gestionar contrato
                    </Link>
                  </td>
                ))}
              </tr>
            ) : null}
          </tbody>
        </table>
      ) : null}

      {rejecting ? (
        <section className="portal__form" aria-labelledby="reject-finalist">
          <h2 id="reject-finalist">Rechazar a {rejecting.candidateName}</h2>
          <p className="meta">
            El rechazo devuelve la postulación a la etapa anterior y deja el motivo en la bitácora.
          </p>
          <div className="field">
            <label className="field__label" htmlFor="finalist-reason">
              Motivo del rechazo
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
              Confirmar rechazo
            </Button>
            <Button variant="quiet" onClick={() => setRejecting(null)}>
              Cancelar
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
