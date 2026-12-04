import { useEffect, useState } from 'react'
import { Link, useParams } from 'react-router'
import { ApiFailure } from '../../api/client'
import { getFinalists, type FinalistComparison } from '../../api/pipeline'
import { currentToken, signedInProfile } from '../../api/session'
import { ErrorNotice } from '../../components/ErrorNotice'
import { screeningResult, scoreText } from '../../i18n/labels'

/**
 * UI.md section 8, `Finalist comparison`. One row per attribute and one column per finalist, because
 * a comparison is read down the columns, not across a list of cards. Fewer than two finalists is a
 * state, not an error: the screen says what is missing and where to move somebody.
 */
export function FinalistComparisonScreen() {
  const { id } = useParams()
  const canOffer =
    signedInProfile()?.roles.some((role) => role === 'recruiter' || role === 'administrator') ?? false
  const [comparison, setComparison] = useState<FinalistComparison | null>(null)
  const [loading, setLoading] = useState(true)
  const [failure, setFailure] = useState<ApiFailure | null>(null)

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
              : 'No se pudo leer la comparación de finalistas.'
          }
        />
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
    </article>
  )
}
