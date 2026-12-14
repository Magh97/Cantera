import { useEffect, useState } from 'react'
import { Link, useParams } from 'react-router'
import { ApiFailure } from '../../api/client'
import { closeVacancy, getVacancy, pauseVacancy, recordPublication, type VacancyDetail } from '../../api/vacancies'
import { getVacancyQuestionnaires, type VacancyQuestionnaires } from '../../api/questionnaires'
import { currentToken } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { Table } from '../../components/Table'
import { money, vacancyState } from '../../i18n/labels'
import { t } from '../../i18n/language'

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
            <h1>{t('Vacante', 'Vacancy')}</h1>
            <p className="meta">{t('La vacante no se pudo leer.', 'The vacancy could not be read.')}</p>
          </div>
        </header>

        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'NOT_FOUND' ? t('Esa vacante no existe en esta instalación.', 'That vacancy does not exist in this installation.') : t('No se pudo leer la vacante.', 'The vacancy could not be read.')
          }
        />

        <p>
          <Link className="link" to="/vacantes">
            {t('Volver a vacantes', 'Back to vacancies')}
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
            {t('Vacante', 'Vacancy')} <span className="mono">{vacancy.folio}</span>{' '}
            {t('· plantilla versión', '· template version')} {vacancy.templateVersion} ·{' '}
            {vacancy.visibility === 'internal'
              ? t('interna', 'internal')
              : t('externa', 'external')}
          </p>
        </div>
        <div className="row-actions">
          <Link className="link" to={`/vacantes/${vacancy.id}/embudo`}>
            {t('Embudo', 'Pipeline')}
          </Link>
          <Link className="link" to={`/vacantes/${vacancy.id}/cuestionario`}>
            {t('Cuestionario', 'Questionnaire')}
          </Link>
          <Link className="link" to={`/vacantes/${vacancy.id}/finalistas`}>
            {t('Finalistas', 'Finalists')}
          </Link>
          <Link className="link" to="/vacantes">
            {t('Volver a vacantes', 'Back to vacancies')}
          </Link>
        </div>
      </header>

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'VACANCY_STATE_INVALID'
              ? t('La vacante no admite esa operación en su estado actual.', 'The vacancy does not allow that operation in its current state.')
              : failure.code === 'VALIDATION_FAILED'
                ? t('Faltan datos para esa operación.', 'Some data is missing for that operation.')
                : t('No se pudo completar la operación sobre la vacante.', 'The operation on the vacancy could not be completed.')
          }
        />
      ) : null}

      <dl className="summary">
        <div>
          <dt>{t('Estado', 'Status')}</dt>
          <dd>
            <span className={`chip chip--${vacancy.status}`}>{vacancyState(vacancy.status)}</span>
          </dd>
        </div>
        <div>
          <dt>{t('Plazas', 'Openings')}</dt>
          <dd className="mono">
            {vacancy.filledCount} {t('de', 'of')} {vacancy.openings + vacancy.filledCount}
          </dd>
        </div>
        <div>
          <dt>{t('Objetivo', 'Target')}</dt>
          <dd className="mono">{day(vacancy.targetDate)}</dd>
        </div>
        <div>
          <dt>{t('Banda', 'Band')}</dt>
          <dd className="mono">
            {money(vacancy.snapshot.salaryMin)} – {money(vacancy.snapshot.salaryMax)}
          </dd>
        </div>
      </dl>

      <section className="panel" aria-labelledby="evaluation-titulo">
        <h2 id="evaluation-titulo">{t('Evaluación', 'Evaluation')}</h2>
        <dl className="facts">
          <div className="facts__row">
            <dt className="meta">{t('Cuestionario general', 'General questionnaire')}</dt>
            <dd>
              {questionnaires?.general
                ? `${questionnaires.general.name} · v${questionnaires.general.version}${
                    questionnaires.general.inherited ? t(' · heredado', ' · inherited') : ''
                  }`
                : t('Sin cuestionario general', 'No general questionnaire')}
            </dd>
          </div>
          <div className="facts__row">
            <dt className="meta">{t('Cuestionario del puesto', 'Job questionnaire')}</dt>
            <dd>
              {questionnaires?.job
                ? `${questionnaires.job.name} · v${questionnaires.job.version}${
                    questionnaires.job.inherited ? t(' · heredado de la plantilla', ' · inherited from the template') : ''
                  }`
                : t('Sin cuestionario del puesto', 'No job questionnaire')}
            </dd>
          </div>
        </dl>
        <p className="meta">
          {t(
            'El embudo agrupa los prospectos por etapa. El cuestionario se responde desde la ficha del candidato.',
            'The pipeline groups prospects by stage. The questionnaire is answered from the candidate’s record.',
          )}
        </p>
      </section>

      {closed ? null : (
        <div className="actions">
          <Button variant="quiet" loading={busy} onClick={() => void toggle()}>
            {vacancy.status === 'paused' ? t('Reanudar', 'Resume') : t('Pausar', 'Pause')}
          </Button>
          <Button variant="quiet" onClick={() => setClosing(true)}>
            {t('Cerrar vacante', 'Close vacancy')}
          </Button>
        </div>
      )}

      {closing ? (
        <section className="panel" role="dialog" aria-labelledby="cerrar-titulo">
          <h2 id="cerrar-titulo">{t('Cerrar la vacante', 'Close the vacancy')}</h2>

          <fieldset className="choice">
            <legend className="field__label">{t('¿Cómo termina?', 'How does it end?')}</legend>
            <div className="choice__options">
              <label className={`choice__option${outcome === 'filled' ? ' choice__option--chosen' : ''}`}>
                <input
                  type="radio"
                  name="outcome"
                  checked={outcome === 'filled'}
                  onChange={() => setOutcome('filled')}
                />
                <span>{t('Cubierta', 'Filled')}</span>
                <span className="meta">{t('Las plazas quedaron ocupadas.', 'The openings were filled.')}</span>
              </label>
              <label className={`choice__option${outcome === 'abandoned' ? ' choice__option--chosen' : ''}`}>
                <input
                  type="radio"
                  name="outcome"
                  checked={outcome === 'abandoned'}
                  onChange={() => setOutcome('abandoned')}
                />
                <span>{t('Sin cubrir', 'Unfilled')}</span>
                <span className="meta">{t('Se abandona con una razón.', 'It is abandoned with a reason.')}</span>
              </label>
            </div>
          </fieldset>

          {outcome === 'abandoned' ? (
            <div className="field">
              <label className="field__label" htmlFor="razon">
                {t('Razón', 'Reason')}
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
              {t('Registrar cierre', 'Record closing')}
            </Button>
            <Button variant="quiet" onClick={() => setClosing(false)}>
              {t('Cancelar', 'Cancel')}
            </Button>
          </div>
        </section>
      ) : null}

      <h2 className="ficha__title">{t('Lo que se publicó', 'What was published')}</h2>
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

      <h2 className="ficha__title">{t('Canales y publicaciones', 'Channels and publications')}</h2>
      {channels.length === 0 ? (
        <p className="meta">
          {t(
            'La vacante no tiene canales. Se eligen antes de publicar, cada uno con su plantilla de texto.',
            'The vacancy has no channels. They are chosen before publishing, each with its own text template.',
          )}
        </p>
      ) : (
        <Table>
          <caption className="visually-hidden">{t('Canales de la vacante y sus publicaciones', 'Vacancy channels and their publications')}</caption>
          <thead>
            <tr>
              <th scope="col">{t('Canal', 'Channel')}</th>
              <th scope="col">{t('Plantilla', 'Template')}</th>
              <th scope="col">{t('Dónde se lee', 'Where it is read')}</th>
              <th scope="col">{t('Publicada', 'Published')}</th>
              <th scope="col">{t('Estado', 'Status')}</th>
              <th scope="col">{t('Costo', 'Cost')}</th>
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
                        {t('Sin publicaciones registradas', 'No publications recorded')}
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
        </Table>
      )}

      {vacancy.snapshot.documents.length > 0 ? (
        <>
          <h2 className="ficha__title">{t('Documentos de contratación', 'Hiring documents')}</h2>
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
          message: t('El navegador no dejó copiar. Selecciona el texto y cópialo a mano.', 'The browser did not allow copying. Select the text and copy it by hand.'),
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
      <h2 className="ficha__title">{t('Texto para publicar', 'Text to publish')}</h2>

      <div className="modes" role="tablist" aria-label={t('Canal del texto', 'Text channel')}>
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
        {t(
          `Plantilla «${channel.publicationTemplateName}» · límite del canal ${channel.render.limit} caracteres`,
          `Template “${channel.publicationTemplateName}” · channel limit of ${channel.render.limit} characters`,
        )}
      </p>

      {failure ? <ErrorNotice failure={failure} message={t('No se pudo registrar la publicación.', 'The publication could not be recorded.')} /> : null}

      {channel.render.errorCode ? (
        <div className="empty">
          <p>
            {channel.render.errorCode === 'TEMPLATE_PLACEHOLDER_UNKNOWN'
              ? t('La plantilla de este canal usa un marcador que esta vacante no puede llenar. Corrige la plantilla antes de publicar.', 'This channel’s template uses a placeholder this vacancy cannot fill. Fix the template before publishing.')
              : channel.render.errorCode === 'PUBLICATION_TOO_LONG'
                ? t('El texto de este canal se pasa del límite. Acórtalo en la plantilla antes de publicar.', 'This channel’s text exceeds the limit. Shorten it in the template before publishing.')
                : t('Este canal no puede renderizar su texto.', 'This channel cannot render its text.')}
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
              {copied ? t('Copiado', 'Copied') : t('Copiar texto', 'Copy text')}
            </Button>
            <Button variant="quiet" onClick={() => setPublishing(true)}>
              {t('Registrar publicación', 'Record publication')}
            </Button>
          </div>

          {publishing ? (
            <section className="panel" role="dialog" aria-labelledby="registrar-titulo">
              <h2 id="registrar-titulo">{t(`Registrar la publicación en ${channel.channelName}`, `Record the publication on ${channel.channelName}`)}</h2>
              <p className="meta">
                {t('La dirección donde quedó publicado, para poder abrirla y comprobarla después.', 'The address where it was published, so it can be opened and checked later.')}
              </p>

              <div className="field">
                <label className="field__label" htmlFor="publicacion-url">
                  {t('URL', 'URL')}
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
                  {t('Costo (opcional)', 'Cost (optional)')}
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
                  {t('Registrar', 'Record')}
                </Button>
                <Button variant="quiet" onClick={() => setPublishing(false)}>
                  {t('Cancelar', 'Cancel')}
                </Button>
              </div>
            </section>
          ) : null}
        </>
      )}
    </>
  )
}
