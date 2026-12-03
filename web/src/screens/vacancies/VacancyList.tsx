import { useEffect, useState } from 'react'
import { Link } from 'react-router'
import { ApiFailure } from '../../api/client'
import { listVacancies, type VacancyListItem, type VacancyStatus } from '../../api/vacancies'
import { currentToken } from '../../api/session'
import { ErrorNotice } from '../../components/ErrorNotice'
import { folio, vacancyState } from '../../i18n/labels'

type View = 'open' | 'all'

const views: { key: View; label: string }[] = [
  { key: 'open', label: 'Abiertas' },
  { key: 'all', label: 'Todas' },
]

/**
 * UI.md section 5, `Vacancy list`. Days open is the column the recruiter actually reads: a vacancy
 * at forty days is a question about the salary band, not about the posting.
 */
export function VacancyList() {
  const [items, setItems] = useState<VacancyListItem[]>([])
  const [view, setView] = useState<View>('open')
  const [loading, setLoading] = useState(true)
  const [failure, setFailure] = useState<ApiFailure | null>(null)

  useEffect(() => {
    let alive = true

    listVacancies(currentToken(), view === 'open' ? ('open' as VacancyStatus) : undefined)
      .then((rows) => {
        if (alive) {
          setItems(rows)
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
  }, [view])

  function changeView(next: View) {
    if (next === view) {
      return
    }

    setLoading(true)
    setFailure(null)
    setView(next)
  }

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>Vacantes</h1>
          <p className="meta">
            Lo que está publicado y dónde. Una vacante nace de una solicitud aprobada y conserva el
            texto con el que se aprobó.
          </p>
        </div>
      </header>

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'NETWORK_UNREACHABLE'
              ? 'Sin conexión con el servidor.'
              : 'No se pudieron leer las vacantes.'
          }
        />
      ) : null}

      <div className="modes" role="tablist" aria-label="Qué vacantes ver">
        {views.map((candidate) => (
          <button
            key={candidate.key}
            type="button"
            role="tab"
            aria-selected={view === candidate.key}
            className={view === candidate.key ? 'modes__item modes__item--active' : 'modes__item'}
            onClick={() => changeView(candidate.key)}
          >
            {candidate.label}
          </button>
        ))}
      </div>

      {loading ? (
        <div className="sheet-loading" aria-busy="true">
          <span className="skeleton skeleton--field" />
          <span className="skeleton skeleton--field" />
        </div>
      ) : null}

      {!loading && items.length === 0 ? (
        <div className="empty">
          <p>
            No hay vacantes abiertas. Una se crea desde una solicitud aprobada, con el botón
            «Convertir en vacante» en su detalle.
          </p>
        </div>
      ) : null}

      {!loading && items.length > 0 ? (
        <table className="table">
          <caption className="visually-hidden">Vacantes y días abiertos</caption>
          <thead>
            <tr>
              <th scope="col">Folio</th>
              <th scope="col">Puesto</th>
              <th scope="col">Unidad</th>
              <th scope="col">Estado</th>
              <th scope="col">Plazas</th>
              <th scope="col">Días abierta</th>
            </tr>
          </thead>
          <tbody>
            {items.map((item) => (
              <tr key={item.id}>
                <td className="mono">
                  <Link className="link" to={`/vacantes/${item.id}`}>
                    {folio(item.id)}
                  </Link>
                </td>
                <td>{item.positionTitle}</td>
                <td>{item.unitName}</td>
                <td>
                  <span className={`chip chip--${item.status}`}>{vacancyState(item.status)}</span>
                </td>
                <td className="mono">
                  {item.filledCount} de {item.openings + item.filledCount}
                </td>
                <td className="mono">{item.daysOpen ?? '—'}</td>
              </tr>
            ))}
          </tbody>
        </table>
      ) : null}
    </article>
  )
}
