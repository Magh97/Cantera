import { useState, type FormEvent } from 'react'
import { Link } from 'react-router'
import { searchCandidates, type CandidateSummary } from '../../api/candidates'
import { ApiFailure } from '../../api/client'
import { currentToken } from '../../api/session'
import { ErrorNotice } from '../../components/ErrorNotice'
import { applicationState, folio } from '../../i18n/labels'
import { CandidatesNav } from './CandidatesNav'

/**
 * UI.md section 7, `Candidate search`. The result is a person with the applications that put them
 * there, never a flat list of names: the recruiter is looking for a candidacy, not an address book.
 */
export function CandidateSearch() {
  const [name, setName] = useState('')
  const [email, setEmail] = useState('')
  const [items, setItems] = useState<CandidateSummary[] | null>(null)
  const [loading, setLoading] = useState(false)
  const [failure, setFailure] = useState<ApiFailure | null>(null)

  async function submit(event: FormEvent) {
    event.preventDefault()
    setLoading(true)
    setFailure(null)

    try {
      const rows = await searchCandidates(currentToken(), {
        name: name.trim() || undefined,
        email: email.trim() || undefined,
      })
      setItems(rows)
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
      }
      setItems([])
    } finally {
      setLoading(false)
    }
  }

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>Candidatos</h1>
          <p className="meta">
            Quién ya existe en el sistema y en qué proceso está. La búsqueda filtra por nombre o correo.
          </p>
        </div>
      </header>

      <CandidatesNav />

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'NETWORK_UNREACHABLE'
              ? 'Sin conexión con el servidor.'
              : 'No se pudo buscar candidatos.'
          }
        />
      ) : null}

      <form className="form" onSubmit={(event) => void submit(event)}>
        <div className="field">
          <label className="field__label" htmlFor="candidate-name">
            Nombre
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
            Correo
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
            <span className="button__label">{loading ? 'Buscando…' : 'Buscar'}</span>
          </button>
        </div>
      </form>

      {items === null ? (
        <div className="empty">
          <p>Escribe un nombre o un correo para encontrar a alguien.</p>
        </div>
      ) : null}

      {items !== null && items.length === 0 ? (
        <div className="empty">
          <p>Ningún candidato coincide con lo que buscas.</p>
        </div>
      ) : null}

      {items !== null && items.length > 0 ? (
        <table className="table">
          <caption className="visually-hidden">Candidatos y sus postulaciones</caption>
          <thead>
            <tr>
              <th scope="col">Folio</th>
              <th scope="col">Nombre</th>
              <th scope="col">Correo</th>
              <th scope="col">Postulación</th>
              <th scope="col">Etapa</th>
              <th scope="col">Canal</th>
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
                    <span className="meta">Sin postulación</span>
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
        </table>
      ) : null}
    </article>
  )
}
