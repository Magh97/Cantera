import { useEffect, useState } from 'react'
import { Link, useParams } from 'react-router'
import { ApiFailure } from '../../api/client'
import { closeVacancy, getVacancy, pauseVacancy, recordPublication, type VacancyDetail } from '../../api/vacancies'
import { getVacancyQuestionnaires, type VacancyQuestionnaires } from '../../api/questionnaires'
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
  const [questionnaires, setQuestionnaires] = useState<VacancyQuestionnaires | null>(null)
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

  useEffect(() => {
    let alive = true

    if (!id) {
      return
    }

    getVacancyQuestionnaires(currentToken(), id)
      .then((loaded) => {
        if (alive) {
          setQuestionnaires(loaded)
        }
      })
      .catch(() => undefined)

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
        <div className="row-actions">
          <Link className="link" to={`/vacantes/${vacancy.id}/embudo`}>
            Embudo
          </Link>
          <Link className="link" to={`/vacantes/${vacancy.id}/cuestionario`}>
            Cuestionario
          </Link>
          <Link className="link" to={`/vacantes/${vacancy.id}/finalistas`}>
            Finalistas
          </Link>
          <Link className="link" to="/vacantes">
            Volver a vacantes
          </Link>
        </div>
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

      <section className="panel" aria-labelledby="evaluation-titulo">
        <h2 id="evaluation-titulo">Evaluación</h2>
        <dl className="facts">
          <div className="facts__row">
            <dt className="meta">Cuestionario general</dt>
            <dd>
              {questionnaires?.general
                ? `${questionnaires.general.name} · v${questionnaires.general.version}${
                    questionnaires.general.inherited ? ' · heredado' : ''
                  }`
                : 'Sin cuestionario general'}
            </dd>
          </div>
          <div className="facts__row">
            <dt className="meta">Cuestionario del puesto</dt>
            <dd>
              {questionnaires?.job
                ? `${questionnaires.job.name} · v${questionnaires.job.version}${
                    questionnaires.job.inherited ? ' · heredado de la plantilla' : ''
                  }`
                : 'Sin cuestionario del puesto'}
            </dd>
          </div>
        </dl>
        <p className="meta">
          El embudo agrupa las postulaciones por etapa. El cuestionario se responde desde la ficha del
          candidato.
        </p>
      </section>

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

      {channels.length > 0 ? (
        <ChannelRenderer
          channels={channels}
          vacancyId={vacancy.id}
          onRecorded={() => void reload()}
        />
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

/**
 * UI.md section 5, `Vacancy detail`: "renders the text per channel with a copy button and a
 * character counter. Recording a publication asks for URL and cost." The copy takes the same string
 * the screen shows — one value, not two — so "copiar" cannot deliver something the reader did not
 * read.
 */
function ChannelRenderer({
  channels,
  vacancyId,
  onRecorded,
}: {
  channels: VacancyDetail['channels']
  vacancyId: string
  onRecorded: () => void
}) {
  const [active, setActive] = useState(channels[0]?.id ?? '')
  const [publishing, setPublishing] = useState(false)
  const [url, setUrl] = useState('')
  const [cost, setCost] = useState('')
  const [busy, setBusy] = useState(false)
  const [copied, setCopied] = useState(false)
  const [failure, setFailure] = useState<ApiFailure | null>(null)

  const channel = channels.find((candidate) => candidate.id === active) ?? channels[0]
  const text =
    channel?.render.title && channel.render.body !== null
      ? `${channel.render.title}\n\n${channel.render.body}`
      : ''

  async function copy() {
    if (!text) {
      return
    }

    try {
      await navigator.clipboard.writeText(text)
      setCopied(true)
      window.setTimeout(() => setCopied(false), 2000)
    } catch {
      setFailure(
        new ApiFailure({
          code: 'CLIPBOARD_UNAVAILABLE',
          message: 'El navegador no dejó copiar. Selecciona el texto y cópialo a mano.',
          correlationId: '',
        }),
      )
    }
  }

  async function record() {
    if (!channel) {
      return
    }

    setBusy(true)
    setFailure(null)

    try {
      await recordPublication(currentToken(), vacancyId, {
        channelId: channel.channelId,
        url: url.trim() || undefined,
        cost: cost.trim() || undefined,
      })
      setPublishing(false)
      setUrl('')
      setCost('')
      onRecorded()
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
      }
    } finally {
      setBusy(false)
    }
  }

  if (!channel) {
    return null
  }

  return (
    <>
      <h2 className="ficha__title">Texto para publicar</h2>

      <div className="modes" role="tablist" aria-label="Canal del texto">
        {channels.map((candidate) => (
          <button
            key={candidate.id}
            type="button"
            role="tab"
            aria-selected={candidate.id === channel.id}
            className={candidate.id === channel.id ? 'modes__item modes__item--active' : 'modes__item'}
            onClick={() => {
              setActive(candidate.id)
              setPublishing(false)
              setCopied(false)
            }}
          >
            {candidate.channelName}
          </button>
        ))}
      </div>

      <p className="meta">
        Plantilla «{channel.publicationTemplateName}» · límite del canal {channel.render.limit}{' '}
        caracteres
      </p>

      {failure ? <ErrorNotice failure={failure} message="No se pudo registrar la publicación." /> : null}

      {channel.render.errorCode ? (
        <div className="empty">
          <p>
            {channel.render.errorCode === 'TEMPLATE_PLACEHOLDER_UNKNOWN'
              ? 'La plantilla de este canal usa un marcador que esta vacante no puede llenar. Corrige la plantilla antes de publicar.'
              : channel.render.errorCode === 'PUBLICATION_TOO_LONG'
                ? 'El texto de este canal se pasa del límite. Acórtalo en la plantilla antes de publicar.'
                : 'Este canal no puede renderizar su texto.'}
          </p>
          <p className="mono meta">{channel.render.errorMessage}</p>
        </div>
      ) : (
        <>
          <div className="render">{text}</div>

          <div className="actions">
            <p className="mono meta" data-testid="render-counter">
              {channel.render.length} / {channel.render.limit}
            </p>
            <Button variant="quiet" onClick={() => void copy()}>
              {copied ? 'Copiado' : 'Copiar texto'}
            </Button>
            <Button variant="quiet" onClick={() => setPublishing(true)}>
              Registrar publicación
            </Button>
          </div>

          {publishing ? (
            <section className="panel" role="dialog" aria-labelledby="registrar-titulo">
              <h2 id="registrar-titulo">Registrar la publicación en {channel.channelName}</h2>
              <p className="meta">
                La dirección donde quedó publicado, para poder abrirla y comprobarla después.
              </p>

              <div className="field">
                <label className="field__label" htmlFor="publicacion-url">
                  URL
                </label>
                <input
                  id="publicacion-url"
                  className="field__input"
                  type="url"
                  value={url}
                  onChange={(event) => setUrl(event.target.value)}
                  required
                />
              </div>

              <div className="field">
                <label className="field__label" htmlFor="publicacion-costo">
                  Costo (opcional)
                </label>
                <input
                  id="publicacion-costo"
                  className="field__input"
                  type="text"
                  inputMode="decimal"
                  value={cost}
                  onChange={(event) => setCost(event.target.value)}
                />
              </div>

              <div className="form__actions">
                <Button loading={busy} onClick={() => void record()}>
                  Registrar
                </Button>
                <Button variant="quiet" onClick={() => setPublishing(false)}>
                  Cancelar
                </Button>
              </div>
            </section>
          ) : null}
        </>
      )}
    </>
  )
}
