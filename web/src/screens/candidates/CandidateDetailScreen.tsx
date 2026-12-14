import { useEffect, useState, type FormEvent } from 'react'
import { Link, useParams } from 'react-router'
import {
  getCandidate,
  mergeCandidate,
  searchCandidates,
  type CandidateDetail,
  type CandidateSummary,
} from '../../api/candidates'
import { ApiFailure } from '../../api/client'
import { currentToken } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { Table } from '../../components/Table'
import {
  applicationState,
  candidateEventLabel,
  dateTime,
  daysSince,
  folio,
  screeningResult,
} from '../../i18n/labels'
import { t } from '../../i18n/language'
import { CandidatesNav } from './CandidatesNav'
import { ScreeningDialog } from './ScreeningDialog'
import { InterviewsDialog } from './InterviewsDialog'
import { CandidateRecordPanel } from './CandidateRecordPanel'
import { CandidateHealthPanel } from './CandidateHealthPanel'
import { FinalistDialog } from './FinalistDialog'
import { ClientSubmissionDialog } from './ClientSubmissionDialog'

/**
 * UI.md section 7, `Candidate detail`. The profile, the applications and the timeline in one read;
 * the timeline is chronological and names the actor, because "moved" without "by whom" is a fact
 * nobody can act on.
 */
export function CandidateDetailScreen() {
  const { id } = useParams()
  const [candidate, setCandidate] = useState<CandidateDetail | null>(null)
  const [loading, setLoading] = useState(true)
  const [failure, setFailure] = useState<ApiFailure | null>(null)
  const [gone, setGone] = useState(false)
  const [reload, setReload] = useState(0)
  const [merging, setMerging] = useState(false)
  const [screening, setScreening] = useState<{ applicationId: string; vacancyId: string } | null>(null)
  const [interviewing, setInterviewing] = useState<string | null>(null)
  const [finalistFor, setFinalistFor] = useState<string | null>(null)
  const [clientFor, setClientFor] = useState<string | null>(null)
  const [tab, setTab] = useState<'ficha' | 'expediente' | 'salud'>('ficha')

  useEffect(() => {
    let alive = true

    if (!id) {
      return
    }

    getCandidate(currentToken(), id)
      .then((loaded) => {
        if (alive) {
          setCandidate(loaded)
          setLoading(false)
        }
      })
      .catch((error) => {
        if (alive) {
          if (error instanceof ApiFailure && error.code === 'NOT_FOUND') {
            setGone(true)
          } else {
            setFailure(error instanceof ApiFailure ? error : null)
          }
          setLoading(false)
        }
      })

    return () => {
      alive = false
    }
  }, [id, reload])

  function refresh() {
    setLoading(true)
    setFailure(null)
    setGone(false)
    setReload((count) => count + 1)
  }

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>{candidate ? candidate.fullName : t('Ficha del candidato', 'Candidate overview')}</h1>
          <p className="meta">
            {t(
              'Perfil, postulaciones y bitácora. Un registro anonimizado no se puede abrir.',
              'Profile, applications and activity log. An anonymized record cannot be opened.',
            )}
          </p>
        </div>
        <div className="row-actions">
          {candidate ? (
            <button type="button" className="link" onClick={() => setMerging(true)}>
              {t('Fusionar', 'Merge')}
            </button>
          ) : null}
          <Link className="link" to="/candidatos/buscar">
            {t('Volver a la búsqueda', 'Back to search')}
          </Link>
        </div>
      </header>

      <CandidatesNav />

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'NETWORK_UNREACHABLE'
              ? t('Sin conexión con el servidor.', 'No connection to the server.')
              : t('No se pudo leer la ficha del candidato.', 'Could not load the candidate record.')
          }
        />
      ) : null}

      {loading ? (
        <div className="sheet-loading" aria-busy="true">
          <span className="skeleton skeleton--field" />
          <span className="skeleton skeleton--field" />
        </div>
      ) : null}

      {gone ? (
        <div className="empty">
          <p>
            {t(
              'El candidato no existe o fue anonimizado; su registro ya no es legible.',
              'The candidate does not exist or was anonymized; their record is no longer readable.',
            )}
          </p>
        </div>
      ) : null}

      {candidate ? (
        <>
          <div className="tabs" role="tablist" aria-label={t('Secciones del candidato', 'Candidate sections')}>
            <button
              type="button"
              role="tab"
              aria-selected={tab === 'ficha'}
              className={tab === 'ficha' ? 'tabs__item tabs__item--active' : 'tabs__item'}
              onClick={() => setTab('ficha')}
            >
              {t('Ficha', 'Overview')}
            </button>
            <button
              type="button"
              role="tab"
              aria-selected={tab === 'expediente'}
              className={tab === 'expediente' ? 'tabs__item tabs__item--active' : 'tabs__item'}
              onClick={() => setTab('expediente')}
            >
              {t('Expediente', 'File')}
            </button>
            <button
              type="button"
              role="tab"
              aria-selected={tab === 'salud'}
              className={tab === 'salud' ? 'tabs__item tabs__item--active' : 'tabs__item'}
              onClick={() => setTab('salud')}
            >
              {t('Salud', 'Health')}
            </button>
          </div>

          {tab === 'ficha' ? (
            <>
          <section className="panel" aria-labelledby="profile-titulo">
            <h2 id="profile-titulo">{t('Perfil', 'Profile')}</h2>
            <dl className="facts">
              <div className="facts__row">
                <dt className="meta">{t('Folio', 'Reference')}</dt>
                <dd className="mono">{folio(candidate.id)}</dd>
              </div>
              <div className="facts__row">
                <dt className="meta">{t('Correo', 'Email')}</dt>
                <dd className="mono">{candidate.email}</dd>
              </div>
              <div className="facts__row">
                <dt className="meta">{t('Teléfono', 'Phone')}</dt>
                <dd>{candidate.phone ?? '—'}</dd>
              </div>
              <div className="facts__row">
                <dt className="meta">{t('Canal de origen', 'Source channel')}</dt>
                <dd>{candidate.sourceChannelName ?? '—'}</dd>
              </div>
              <div className="facts__row">
                <dt className="meta">{t('Estado', 'Status')}</dt>
                <dd>
                  {candidate.blocked ? (
                    <span className="chip chip--paused">{t('Bloqueado', 'Blocked')}</span>
                  ) : (
                    <span className="chip chip--open">{t('Activo', 'Active')}</span>
                  )}
                </dd>
              </div>
            </dl>
          </section>

          <section className="panel" aria-labelledby="applications-titulo">
            <h2 id="applications-titulo">{t('Postulaciones', 'Applications')}</h2>

            {candidate.applications.length === 0 ? (
              <p className="meta">{t('Todavía no tiene una postulación.', 'No applications yet.')}</p>
            ) : (
              <Table>
                <caption className="visually-hidden">
                  {t(
                    'Postulaciones del candidato y días en la etapa',
                    'Candidate applications and days in stage',
                  )}
                </caption>
                <thead>
                  <tr>
                    <th scope="col">{t('Vacante', 'Vacancy')}</th>
                    <th scope="col">{t('Etapa', 'Stage')}</th>
                    <th scope="col">{t('Estado', 'Status')}</th>
                    <th scope="col">{t('Días en etapa', 'Days in stage')}</th>
                    <th scope="col">{t('Filtro', 'Screening')}</th>
                    <th scope="col">{t('Canal', 'Channel')}</th>
                    <th scope="col">{t('Acciones', 'Actions')}</th>
                  </tr>
                </thead>
                <tbody>
                  {candidate.applications.map((application) => {
                    const days = daysSince(application.currentSince)

                    return (
                      <tr key={application.id}>
                        <td>
                          <Link className="link" to={`/vacantes/${application.vacancyId}`}>
                            {application.vacancy}
                          </Link>
                        </td>
                        <td>{application.stage}</td>
                        <td>{applicationState(application.status)}</td>
                        <td className="mono">{days ?? '—'}</td>
                        <td>
                          {screeningResult(application.screeningResult) ?? '—'}
                          {application.needsReview ? (
                            <span className="chip chip--paused">{t(' Revisión', ' Review')}</span>
                          ) : null}
                        </td>
                        <td>{application.sourceChannelName}</td>
                        <td>
                          <div className="row-actions">
                            {application.status === 'active' ? (
                              <button
                                type="button"
                                className="link"
                                onClick={() =>
                                  setScreening({
                                    applicationId: application.id,
                                    vacancyId: application.vacancyId,
                                  })
                                }
                              >
                                {t('Filtrar', 'Screen')}
                              </button>
                            ) : null}
                            <button
                              type="button"
                              className="link"
                              onClick={() => setInterviewing(application.id)}
                            >
                              {t('Entrevistas', 'Interviews')}
                            </button>
                            <button
                              type="button"
                              className="link"
                              onClick={() => setFinalistFor(application.id)}
                            >
                              {t('Finalista', 'Finalist')}
                            </button>
                            <button
                              type="button"
                              className="link"
                              onClick={() => setClientFor(application.id)}
                            >
                              {t('Cliente', 'Client')}
                            </button>
                          </div>
                        </td>
                      </tr>
                    )
                  })}
                </tbody>
              </Table>
            )}
          </section>

          <section className="panel" aria-labelledby="timeline-titulo">
            <h2 id="timeline-titulo">{t('Bitácora', 'Activity log')}</h2>

            {candidate.timeline.length === 0 ? (
              <p className="meta">
                {t(
                  'La bitácora empieza con el alta del candidato.',
                  'The activity log starts when the candidate is created.',
                )}
              </p>
            ) : (
              <ol className="timeline">
                {candidate.timeline.map((event, index) => (
                  <li className="timeline__item" key={`${event.occurredAt}-${index}`}>
                    <p className="timeline__what">
                      {candidateEventLabel(event.kind)}
                      <span className="meta"> · {event.actorName ?? t('Sistema', 'System')}</span>
                    </p>
                    <p className="meta">{dateTime(event.occurredAt)}</p>
                    {eventDetail(event.kind, event.payload) ? (
                      <p className="meta">{eventDetail(event.kind, event.payload)}</p>
                    ) : null}
                  </li>
                ))}
              </ol>
            )}
          </section>
            </>
          ) : tab === 'expediente' ? (
            <CandidateRecordPanel candidateId={candidate.id} />
          ) : (
            <CandidateHealthPanel candidateId={candidate.id} />
          )}
        </>
      ) : null}

      {merging && candidate ? (
        <MergeDialog
          survivor={candidate}
          onClose={() => setMerging(false)}
          onMerged={() => {
            setMerging(false)
            refresh()
          }}
        />
      ) : null}

      {screening && candidate ? (
        <ScreeningDialog
          applicationId={screening.applicationId}
          vacancyId={screening.vacancyId}
          candidateName={candidate.fullName}
          onClose={() => setScreening(null)}
          onScreened={() => refresh()}
        />
      ) : null}

      {clientFor && candidate ? (
        <ClientSubmissionDialog
          applicationId={clientFor}
          candidateName={candidate.fullName}
          onClose={() => setClientFor(null)}
        />
      ) : null}

      {finalistFor && candidate ? (
        <FinalistDialog
          applicationId={finalistFor}
          candidateName={candidate.fullName}
          onClose={() => setFinalistFor(null)}
          onChanged={() => refresh()}
        />
      ) : null}

      {interviewing && candidate ? (
        <InterviewsDialog
          applicationId={interviewing}
          candidateName={candidate.fullName}
          onClose={() => {
            setInterviewing(null)
            refresh()
          }}
        />
      ) : null}
    </article>
  )
}

/** The merge event carries what moved; the screen says it in words instead of raw JSON. */
function mergedSummary(payload: string): string {
  try {
    const parsed = JSON.parse(payload) as { applicationsMoved?: number; intakesMoved?: number }
    const moved = parsed.applicationsMoved ?? 0
    const intakes = parsed.intakesMoved ?? 0

    return t(
      `${moved} ${moved === 1 ? 'postulación movida' : 'postulaciones movidas'}; ${intakes} ${
        intakes === 1 ? 'recepción ligada' : 'recepciones ligadas'
      }.`,
      `${moved} ${moved === 1 ? 'application moved' : 'applications moved'}; ${intakes} ${
        intakes === 1 ? 'intake linked' : 'intakes linked'
      }.`,
    )
  } catch {
    return ''
  }
}

/** Notes and screening summaries live in the event payload; the panel reads them as text. */
function eventDetail(kind: string, payload: string): string | null {
  if (kind === 'merged') {
    return mergedSummary(payload)
  }

  try {
    const parsed = JSON.parse(payload) as {
      text?: string
      result?: string
      summary?: string
      reason?: string
    }

    if (kind === 'note') {
      return parsed.text ?? null
    }

    if (kind === 'screened') {
      const result = screeningResult(parsed.result ?? null)
      return [result, parsed.summary].filter(Boolean).join(' · ') || null
    }

    if (kind === 'finalist_rejected') {
      return parsed.reason ?? null
    }
  } catch {
    return null
  }

  return null
}

/**
 * T-061 and CAN-03. The dialog searches for the duplicate and states, before the confirmation, how
 * many applications travel and how many are dropped because the survivor already has that vacancy.
 * The number is computed with the same rule the merge uses, so the promise and the outcome agree.
 */
function MergeDialog({
  survivor,
  onClose,
  onMerged,
}: {
  survivor: CandidateDetail
  onClose: () => void
  onMerged: () => void
}) {
  const [name, setName] = useState('')
  const [email, setEmail] = useState('')
  const [results, setResults] = useState<CandidateSummary[]>([])
  const [absorbed, setAbsorbed] = useState<CandidateSummary | null>(null)
  const [searching, setSearching] = useState(false)
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<ApiFailure | null>(null)

  const survivorVacancies = new Set(survivor.applications.map((application) => application.vacancyId))
  const moved = absorbed
    ? absorbed.applications.filter((application) => !survivorVacancies.has(application.vacancyId)).length
    : 0
  const dropped = absorbed ? absorbed.applications.length - moved : 0

  async function search(event: FormEvent) {
    event.preventDefault()
    setSearching(true)
    setFailure(null)
    setAbsorbed(null)

    try {
      const rows = await searchCandidates(currentToken(), {
        name: name.trim() || undefined,
        email: email.trim() || undefined,
      })
      setResults(rows.filter((candidate) => candidate.id !== survivor.id))
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
      }
    } finally {
      setSearching(false)
    }
  }

  async function submit() {
    if (!absorbed) {
      return
    }

    setBusy(true)
    setFailure(null)

    try {
      await mergeCandidate(currentToken(), survivor.id, absorbed.id)
      onMerged()
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
      }
    } finally {
      setBusy(false)
    }
  }

  return (
    <section className="panel" role="dialog" aria-labelledby="merge-titulo">
      <h2 id="merge-titulo">
        {t('Fusionar «', 'Merge «')}
        {survivor.fullName}
        {t('» con otro registro', '» with another record')}
      </h2>
      <p className="meta">
        {t(
          'El registro que elijas se absorbe: sus postulaciones y su bitácora pasan al superviviente, y el absorbido queda anonimizado.',
          'The record you choose is absorbed: its applications and activity log move to the survivor, and the absorbed record is anonymized.',
        )}
      </p>

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'NOT_FOUND'
              ? t('El candidato a absorber ya no existe o fue fusionado.', 'The candidate to absorb no longer exists or was merged.')
              : failure.code === 'VALIDATION_FAILED'
                ? t('Un candidato no puede fusionarse consigo mismo.', 'A candidate cannot be merged with itself.')
                : t('No se pudo fusionar los registros.', 'Could not merge the records.')
          }
        />
      ) : null}

      <form className="form" onSubmit={(event) => void search(event)}>
        <div className="field">
          <label className="field__label" htmlFor="merge-name">
            {t('Nombre a buscar', 'Name to search')}
          </label>
          <input
            id="merge-name"
            className="field__input"
            type="search"
            value={name}
            onChange={(event) => setName(event.target.value)}
          />
        </div>
        <div className="field">
          <label className="field__label" htmlFor="merge-email">
            {t('Correo a buscar', 'Email to search')}
          </label>
          <input
            id="merge-email"
            className="field__input"
            type="email"
            value={email}
            onChange={(event) => setEmail(event.target.value)}
          />
        </div>
        <div className="form__actions">
          <button className="button button--primary" type="submit" disabled={searching}>
            <span className="button__label">
              {searching ? t('Buscando…', 'Searching…') : t('Buscar el duplicado', 'Find the duplicate')}
            </span>
          </button>
        </div>
      </form>

      {results.length === 0 ? (
        <p className="meta">
          {t(
            'Busca por nombre o correo para encontrar el registro que se absorberá.',
            'Search by name or email to find the record to be absorbed.',
          )}
        </p>
      ) : (
        <fieldset className="choice">
          <legend className="field__label">{t('Registro a absorber', 'Record to absorb')}</legend>
          <div className="choice__options">
            {results.map((candidate) => (
              <label
                key={candidate.id}
                className={`choice__option${absorbed?.id === candidate.id ? ' choice__option--chosen' : ''}`}
              >
                <input
                  type="radio"
                  name="absorbed"
                  checked={absorbed?.id === candidate.id}
                  onChange={() => setAbsorbed(candidate)}
                />
                <span>
                  {candidate.fullName}
                  <span className="meta">
                    {' '}
                    {t(
                      `· ${candidate.email} · ${candidate.applications.length} ${
                        candidate.applications.length === 1 ? 'postulación' : 'postulaciones'
                      }`,
                      `· ${candidate.email} · ${candidate.applications.length} ${
                        candidate.applications.length === 1 ? 'application' : 'applications'
                      }`,
                    )}
                  </span>
                </span>
              </label>
            ))}
          </div>
        </fieldset>
      )}

      {absorbed ? (
        <p className="meta" aria-live="polite">
          {t(
            `Se moverán ${moved} postulación${moved === 1 ? '' : 'es'} y se descartarán ${dropped} que el superviviente ya tiene; la bitácora del absorbido se mueve y su registro se anonimiza.`,
            `Will move ${moved} application${moved === 1 ? '' : 's'} and discard ${dropped} that the survivor already has; the absorbed record's activity log moves over and its record is anonymized.`,
          )}
        </p>
      ) : null}

      <div className="form__actions">
        <Button loading={busy} disabled={!absorbed} onClick={() => void submit()}>
          {t('Fusionar', 'Merge')}
        </Button>
        <Button variant="quiet" onClick={onClose}>
          {t('Cancelar', 'Cancel')}
        </Button>
      </div>
    </section>
  )
}