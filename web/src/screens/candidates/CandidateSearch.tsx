import { useState, type FormEvent } from 'react'
import { Link } from 'react-router'
import { searchCandidates, type CandidateSummary } from '../../api/candidates'
import { ApiFailure } from '../../api/client'
import { currentToken } from '../../api/session'
import { ErrorNotice } from '../../components/ErrorNotice'
import { Table } from '../../components/Table'
import { applicationState, folio } from '../../i18n/labels'
import { t } from '../../i18n/language'
import { CandidatesNav } from './CandidatesNav'

/**
 * UI.md section 7, `Candidate search`. The result is a person with the applications that put them
 * there, never a flat list of names: the recruiter is looking for a candidacy, not an address book.
 */
const PAGE = 50

export function CandidateSearch() {
  const [name, setName] = useState('')
  const [email, setEmail] = useState('')
  const [items, setItems] = useState<CandidateSummary[] | null>(null)
  const [filters, setFilters] = useState<{ name?: string; email?: string }>({})
  const [hasMore, setHasMore] = useState(false)
  const [loading, setLoading] = useState(false)
  const [loadingMore, setLoadingMore] = useState(false)
  const [failure, setFailure] = useState<ApiFailure | null>(null)

  async function submit(event: FormEvent) {
    event.preventDefault()
    setLoading(true)
    setFailure(null)

    const used = {
      name: name.trim() || undefined,
      email: email.trim() || undefined,
    }

    try {
      const rows = await searchCandidates(currentToken(), used, 0, PAGE)
      setFilters(used)
      setItems(rows)
      setHasMore(rows.length === PAGE)
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
      }
      setItems([])
      setHasMore(false)
    } finally {
      setLoading(false)
    }
  }

  async function loadMore() {
    setLoadingMore(true)

    try {
      const cursor = items?.[items.length - 1]?.id
      const rows = await searchCandidates(currentToken(), filters, 0, PAGE, cursor)
      setItems([...(items ?? []), ...rows])
      setHasMore(rows.length === PAGE)
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
      }
    } finally {
      setLoadingMore(false)
    }
  }

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>{t('Candidatos', 'Candidates')}</h1>
          <p className="meta">
            {t(
              'Quién ya existe en el sistema y en qué proceso está. La búsqueda filtra por nombre o correo.',
              'Who already exists in the system and where they stand. Search filters by name or email.',
            )}
          </p>
        </div>
      </header>

      <CandidatesNav />

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'NETWORK_UNREACHABLE'
              ? t('Sin conexión con el servidor.', 'No connection to the server.')
              : t('No se pudo buscar candidatos.', 'Could not search candidates.')
          }
        />
      ) : null}

      <form className="form" onSubmit={(event) => void submit(event)}>
        <div className="field">
          <label className="field__label" htmlFor="candidate-name">
            {t('Nombre', 'Name')}
          </label>
          <input
            id="candidate-name"
            className="field__input"
            type="search"
            value={name}
            onChange={(event) => setName(event.target.value)}
          />
        </div>

        <div className="field">
          <label className="field__label" htmlFor="candidate-email">
            {t('Correo', 'Email')}
          </label>
          <input
            id="candidate-email"
            className="field__input"
            type="email"
            value={email}
            onChange={(event) => setEmail(event.target.value)}
          />
        </div>

        <div className="form__actions">
          <button className="button button--primary" type="submit" disabled={loading}>
            <span className="button__label">
              {loading ? t('Buscando…', 'Searching…') : t('Buscar', 'Search')}
            </span>
          </button>
        </div>
      </form>

      {items === null ? (
        <div className="empty">
          <p>{t('Escribe un nombre o un correo para encontrar a alguien.', 'Type a name or email to find someone.')}</p>
        </div>
      ) : null}

      {items !== null && items.length === 0 ? (
        <div className="empty">
          <p>{t('Ningún candidato coincide con lo que buscas.', 'No candidate matches your search.')}</p>
        </div>
      ) : null}

      {items !== null && items.length > 0 ? (
        <Table>
          <caption className="visually-hidden">{t('Candidatos y sus postulaciones', 'Candidates and their applications')}</caption>
          <thead>
            <tr>
              <th scope="col">{t('Folio', 'ID')}</th>
              <th scope="col">{t('Nombre', 'Name')}</th>
              <th scope="col">{t('Correo', 'Email')}</th>
              <th scope="col">{t('Postulación', 'Application')}</th>
              <th scope="col">{t('Etapa', 'Stage')}</th>
              <th scope="col">{t('Canal', 'Channel')}</th>
            </tr>
          </thead>
          <tbody>
            {items.map((candidate) => (
              <tr key={candidate.id}>
                <td className="mono">
                  <Link className="link" to={`/candidatos/${candidate.id}`}>
                    {folio(candidate.id)}
                  </Link>
                </td>
                <td>{candidate.fullName}</td>
                <td className="mono">{candidate.email}</td>
                <td>
                  {candidate.applications.length === 0 ? (
                    <span className="meta">{t('Sin postulación', 'No application')}</span>
                  ) : (
                    candidate.applications.map((application) => (
                      <div key={application.id}>
                        {application.vacancy}
                        <span className="meta"> · {applicationState(application.status)}</span>
                      </div>
                    ))
                  )}
                </td>
                <td>
                  {candidate.applications.length === 0
                    ? '—'
                    : candidate.applications.map((application) => application.stage).join(' · ')}
                </td>
                <td>{candidate.sourceChannelName ?? '—'}</td>
              </tr>
            ))}
          </tbody>
        </Table>
      ) : null}

      {items !== null && items.length > 0 && hasMore ? (
        <div className="row-actions">
          <button
            type="button"
            className="button button--quiet"
            disabled={loadingMore}
            onClick={() => void loadMore()}
          >
            <span className="button__label">
              {loadingMore ? t('Cargando…', 'Loading…') : t('Ver más', 'Show more')}
            </span>
          </button>
        </div>
      ) : null}
    </article>
  )
}
