import { useEffect, useState } from 'react'
import { Link } from 'react-router'
import { ApiFailure } from '../../api/client'
import { listVacancies, type VacancyListItem, type VacancyStatus } from '../../api/vacancies'
import { currentToken } from '../../api/session'
import { ErrorNotice } from '../../components/ErrorNotice'
import { folio, vacancyState } from '../../i18n/labels'
import { t } from '../../i18n/language'

type View = 'open' | 'all'

const views: { key: View; label: string }[] = [
  { key: 'open', label: t('Abiertas', 'Open') },
  { key: 'all', label: t('Todas', 'All') },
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
          <h1>{t('Vacantes', 'Vacancies')}</h1>
          <p className="meta">
            {t(
              'Lo que está publicado y dónde. Una vacante nace de una solicitud aprobada y conserva el texto con el que se aprobó.',
              'What is published and where. A vacancy is born from an approved request and keeps the text it was approved with.',
            )}
          </p>
        </div>
      </header>

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'NETWORK_UNREACHABLE'
              ? t('Sin conexión con el servidor.', 'No connection to the server.')
              : t('No se pudieron leer las vacantes.', 'The vacancies could not be read.')
          }
        />
      ) : null}

      <div className="modes" role="tablist" aria-label={t('Qué vacantes ver', 'Which vacancies to show')}>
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
            {t(
              'No hay vacantes abiertas. Una se crea desde una solicitud aprobada, con el botón «Convertir en vacante» en su detalle.',
              'There are no open vacancies. One is created from an approved request, with the “Convert to vacancy” button on its detail page.',
            )}
          </p>
        </div>
      ) : null}

      {!loading && items.length > 0 ? (
        <table className="table">
          <caption className="visually-hidden">{t('Vacantes y días abiertos', 'Vacancies and days open')}</caption>
          <thead>
            <tr>
              <th scope="col">{t('Folio', 'Folio')}</th>
              <th scope="col">{t('Puesto', 'Position')}</th>
              <th scope="col">{t('Unidad', 'Unit')}</th>
              <th scope="col">{t('Estado', 'Status')}</th>
              <th scope="col">{t('Plazas', 'Openings')}</th>
              <th scope="col">{t('Días abierta', 'Days open')}</th>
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
                  {item.filledCount} {t('de', 'of')} {item.openings + item.filledCount}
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
