import { useEffect, useState } from 'react'
import { Link, useParams } from 'react-router'
import { ApiFailure } from '../../api/client'
import { closeVacancy, getVacancy, pauseVacancy, type VacancyDetail } from '../../api/vacancies'
import { currentToken } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { folio, money, vacancyState } from '../../i18n/labels'

function instant(value: string): string {
  const parsed = new Date(value)

  return Number.isNaN(parsed.getTime())
    ? value
    : new Intl.DateTimeFormat('es-MX', {
        day: '2-digit',
        month: 'short',
        year: 'numeric',
        hour: '2-digit',
        minute: '2-digit',
      }).format(parsed)
}

function day(value: string | null): string {
  if (!value) {
    return '—'
  }

  const parsed = new Date(`${value}T00:00:00`)
  return Number.isNaN(parsed.getTime())
    ? value
    : new Intl.DateTimeFormat('es-MX', { day: '2-digit', month: 'short', year: 'numeric' }).format(parsed)
}

/**
 * UI.md section 5, `Vacancy detail`. The page shows where the vacancy was announced, channel by
 * channel, with the address and the date of every record — the criterion asks for three channels
 * with their URL and their date without reloading, and this reads them in one call.
 */
export function VacancyDetailScreen() {
  const { id } = useParams()
  const [detail, setDetail] = useState<VacancyDetail | null>(null)
  const [loading, setLoading] = useState(true)
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<ApiFailure | null>(null)
  const [closing, setClosing] = useState(false)
  const [outcome, setOutcome] = useState<'filled' | 'abandoned'>('filled')
  const [reason, setReason] = useState('')

  useEffect(() => {
    let alive = true

    if (!id) {
      return
    }

    getVacancy(currentToken(), id)
      .then((loaded) => {
        if (alive) {
          setDetail(loaded)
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

  async function reload() {
    if (!id) {
      return
    }

    setBusy(true)
    setFailure(null)

    try {
      setDetail(await getVacancy(currentToken(), id))
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
      }
    } finally {
      setBusy(false)
    }
  }

  async function toggle() {
    if (!id || !detail) {
      return
    }

    setBusy(true)
    setFailure(null)

    try {
      const action = detail.vacancy.status === 'paused' ? 'resume' : 'pause'
      await pauseVacancy(currentToken(), id, action)
      await reload()
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
      }
    } finally {
      setBusy(false)
    }
  }

  async function close() {
    if (!id) {
      return
    }

    setBusy(true)
    setFailure(null)

    try {
      await closeVacancy(currentToken(), id, {
        outcome,
        reason: outcome === 'abandoned' ? reason.trim() : undefined,
      })
      setClosing(false)
      await reload()
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
      }
    } finally {
      setBusy(false)
    }
  }

  if (loading) {
    return (
      <article className="page" aria-busy="true">
        <span className="skeleton skeleton--title" />
        <span className="skeleton skeleton--field" />
        <span className="skeleton skeleton--field" />
      </article>
    )
  }

  if (failure && !detail) {
    return (
      <article className="page">
        <header className="page__head">
          <div>
            <h1>Vacante</h1>
            <p className="meta">La vacante no se pudo leer.</p>
          </div>
        </header>

        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'NOT_FOUND' ? 'Esa vacante no existe en esta instalación.' : 'No se pudo leer la vacante.'
          }
        />

        <p>
          <Link className="link" to="/vacantes">
            Volver a vacantes
          </Link>
        </p>
      </article>
    )
  }

  if (!detail) {
    return null
  }

  const { vacancy, channels } = detail
  const closed = vacancy.status === 'closed_filled' || vacancy.status === 'closed_abandoned'

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>
            {detail.positionTitle} <span className="meta">· {detail.unitName}</span>
          </h1>
          <p className="meta">
            Vacante <span className="mono">{folio(vacancy.id)}</span> · plantilla versión{' '}
            {vacancy.templateVersion} · {vacancy.visibility === 'internal' ? 'interna' : 'externa'}
          </p>
        </div>
        <Link className="link" to="/vacantes">
          Volver a vacantes
        </Link>
      </header>

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'VACANCY_STATE_INVALID'
              ? 'La vacante no admite esa operación en su estado actual.'
              : failure.code === 'VALIDATION_FAILED'
                ? 'Faltan datos para esa operación.'
                : 'No se pudo completar la operación sobre la vacante.'
          }
        />
      ) : null}

      <dl className="summary">
        <div>
          <dt>Estado</dt>
          <dd>
            <span className={`chip chip--${vacancy.status}`}>{vacancyState(vacancy.status)}</span>
          </dd>
        </div>
        <div>
          <dt>Plazas</dt>
          <dd className="mono">
            {vacancy.filledCount} de {vacancy.openings + vacancy.filledCount}
          </dd>
        </div>
        <div>
          <dt>Objetivo</dt>
          <dd className="mono">{day(vacancy.targetDate)}</dd>
        </div>
        <div>
          <dt>Banda</dt>
          <dd className="mono">
            {money(vacancy.snapshot.salaryMin)} – {money(vacancy.snapshot.salaryMax)}
          </dd>
        </div>
      </dl>

      {closed ? null : (
        <div className="actions">
          <Button variant="quiet" loading={busy} onClick={() => void toggle()}>
            {vacancy.status === 'paused' ? 'Reanudar' : 'Pausar'}
          </Button>
          <Button variant="quiet" onClick={() => setClosing(true)}>
            Cerrar vacante
          </Button>
        </div>
      )}

      {closing ? (
        <section className="panel" role="dialog" aria-labelledby="cerrar-titulo">
          <h2 id="cerrar-titulo">Cerrar la vacante</h2>

          <fieldset className="choice">
            <legend className="field__label">¿Cómo termina?</legend>
            <div className="choice__options">
              <label className={`choice__option${outcome === 'filled' ? ' choice__option--chosen' : ''}`}>
                <input
                  type="radio"
                  name="outcome"
                  checked={outcome === 'filled'}
                  onChange={() => setOutcome('filled')}
                />
                <span>Cubierta</span>
                <span className="meta">Las plazas quedaron ocupadas.</span>
              </label>
              <label className={`choice__option${outcome === 'abandoned' ? ' choice__option--chosen' : ''}`}>
                <input
                  type="radio"
                  name="outcome"
                  checked={outcome === 'abandoned'}
                  onChange={() => setOutcome('abandoned')}
                />
                <span>Sin cubrir</span>
                <span className="meta">Se abandona con una razón.</span>
              </label>
            </div>
          </fieldset>

          {outcome === 'abandoned' ? (
            <div className="field">
              <label className="field__label" htmlFor="razon">
                Razón
              </label>
              <textarea
                id="razon"
                className="field__input field__textarea"
                rows={3}
                value={reason}
                onChange={(event) => setReason(event.target.value)}
              />
            </div>
          ) : null}

          <div className="form__actions">
            <Button loading={busy} onClick={() => void close()}>
              Registrar cierre
            </Button>
            <Button variant="quiet" onClick={() => setClosing(false)}>
              Cancelar
            </Button>
          </div>
        </section>
      ) : null}

      <h2 className="ficha__title">Lo que se publicó</h2>
      <p className="pending__body">{vacancy.snapshot.description}</p>

      {vacancy.snapshot.responsibilities.length > 0 ? (
        <ul className="chart-positions">
          {vacancy.snapshot.responsibilities.map((line) => (
            <li key={line}>{line}</li>
          ))}
        </ul>
      ) : null}

      <h2 className="ficha__title">Canales y publicaciones</h2>
      {channels.length === 0 ? (
        <p className="meta">
          La vacante no tiene canales. Se eligen antes de publicar, cada uno con su plantilla de texto.
        </p>
      ) : (
        <table className="table">
          <caption className="visually-hidden">Canales de la vacante y sus publicaciones</caption>
          <thead>
            <tr>
              <th scope="col">Canal</th>
              <th scope="col">Plantilla</th>
              <th scope="col">Dónde se lee</th>
              <th scope="col">Publicada</th>
              <th scope="col">Estado</th>
              <th scope="col">Costo</th>
            </tr>
          </thead>
          <tbody>
            {channels.flatMap((channel) =>
              channel.publications.length === 0
                ? [
                    <tr key={channel.id}>
                      <td>{channel.channelName}</td>
                      <td className="meta">{channel.publicationTemplateName}</td>
                      <td className="meta" colSpan={4}>
                        Sin publicaciones registradas
                      </td>
                    </tr>,
                  ]
                : channel.publications.map((publication) => (
                    <tr key={publication.id}>
                      <td>{channel.channelName}</td>
                      <td className="meta">{channel.publicationTemplateName}</td>
                      <td>
                        {publication.url ? (
                          <a className="link" href={publication.url} target="_blank" rel="noreferrer">
                            {publication.url}
                          </a>
                        ) : (
                          '—'
                        )}
                      </td>
                      <td className="mono">{instant(publication.publishedAt)}</td>
                      <td>{publication.status}</td>
                      <td className="mono">{money(publication.cost)}</td>
                    </tr>
                  )),
            )}
          </tbody>
        </table>
      )}

      {vacancy.snapshot.documents.length > 0 ? (
        <>
          <h2 className="ficha__title">Documentos de contratación</h2>
          <p>{vacancy.snapshot.documents.join(' · ')}</p>
        </>
      ) : null}
    </article>
  )
}
