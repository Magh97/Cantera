import { useEffect, useState } from 'react'
import { Link, useSearchParams } from 'react-router'
import { ApiFailure } from '../../api/client'
import { listUnits, type OrgUnit } from '../../api/org'
import { listVacancies, type VacancyListItem, type VacancyStatus } from '../../api/vacancies'
import { currentToken } from '../../api/session'
import { ErrorNotice } from '../../components/ErrorNotice'
import { Table } from '../../components/Table'
import { stageLabel, vacancyState } from '../../i18n/labels'
import { t } from '../../i18n/language'

const statusOptions: { key: string; label: string }[] = [
  { key: 'open', label: t('Abiertas', 'Open') },
  { key: 'all', label: t('Todas', 'All') },
  { key: 'paused', label: t('Pausadas', 'Paused') },
  { key: 'closed_filled', label: t('Cubiertas', 'Filled') },
  { key: 'closed_abandoned', label: t('Abandonadas', 'Abandoned') },
]

/**
 * UI.md section 5, `Vacancy list`. Days open is the column the recruiter actually reads: a vacancy
 * at forty days is a question about the salary band, not about the posting.
 *
 * Both filters live in the query string: a filtered list is a link a recruiter can send, and a
 * reload keeps the unit and the status instead of resetting to the default.
 */
const PAGE = 50

export function VacancyList() {
  const [params, setParams] = useSearchParams()
  const rawStatus = params.get('estado')
  // A hand-edited or stale query string falls back to the default instead of asking the API for a
  // status it does not know.
  const statusParam =
    rawStatus && statusOptions.some((option) => option.key === rawStatus) ? rawStatus : 'open'
  const unitParam = params.get('unidad') ?? ''
  const [items, setItems] = useState<VacancyListItem[]>([])
  const [units, setUnits] = useState<OrgUnit[]>([])
  const [loading, setLoading] = useState(true)
  const [loadingMore, setLoadingMore] = useState(false)
  const [hasMore, setHasMore] = useState(false)
  const [failure, setFailure] = useState<ApiFailure | null>(null)

  useEffect(() => {
    listUnits(currentToken())
      .then(setUnits)
      .catch(() => setUnits([]))
  }, [])

  useEffect(() => {
    let alive = true

    setLoading(true)
    setFailure(null)

    const status = statusParam === 'all' ? undefined : (statusParam as VacancyStatus)

    listVacancies(currentToken(), status, unitParam || undefined, undefined, PAGE)
      .then((rows) => {
        if (alive) {
          setItems(rows)
          setHasMore(rows.length === PAGE)
          setLoading(false)
        }
      })
      .catch((error) => {
        if (alive) {
          setFailure(error instanceof ApiFailure ? error : null)
          setHasMore(false)
          setLoading(false)
        }
      })

    return () => {
      alive = false
    }
  }, [statusParam, unitParam])

  async function loadMore() {
    const last = items[items.length - 1]

    if (!last) {
      return
    }

    setLoadingMore(true)

    try {
      const status = statusParam === 'all' ? undefined : (statusParam as VacancyStatus)
      const rows = await listVacancies(
        currentToken(),
        status,
        unitParam || undefined,
        last.id,
        PAGE,
      )
      setItems([...items, ...rows])
      setHasMore(rows.length === PAGE)
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
      }
    } finally {
      setLoadingMore(false)
    }
  }

  function setFilter(key: 'estado' | 'unidad', value: string) {
    const next = new URLSearchParams(params)
    const isDefault = (key === 'estado' && value === 'open') || (key === 'unidad' && value === '')

    if (isDefault) {
      next.delete(key)
    } else {
      next.set(key, value)
    }

    setParams(next)
  }

  const filtered = statusParam !== 'open' || unitParam !== ''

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

      <div className="filters" role="group" aria-label={t('Filtros de vacantes', 'Vacancy filters')}>
        <div className="field">
          <label className="field__label" htmlFor="vacancy-status">
            {t('Estado', 'Status')}
          </label>
          <select
            id="vacancy-status"
            className="field__input"
            value={statusParam}
            onChange={(event) => setFilter('estado', event.target.value)}
          >
            {statusOptions.map((option) => (
              <option key={option.key} value={option.key}>
                {option.label}
              </option>
            ))}
          </select>
        </div>

        <div className="field">
          <label className="field__label" htmlFor="vacancy-unit">
            {t('Unidad', 'Unit')}
          </label>
          <select
            id="vacancy-unit"
            className="field__input"
            value={unitParam}
            onChange={(event) => setFilter('unidad', event.target.value)}
          >
            <option value="">{t('Todas las unidades', 'All units')}</option>
            {units
              .filter((unit) => unit.active)
              .sort((left, right) => left.name.localeCompare(right.name))
              .map((unit) => (
                <option key={unit.id} value={unit.id}>
                  {unit.name}
                </option>
              ))}
          </select>
        </div>

        {filtered ? (
          <Link className="link filters__clear" to="/vacantes">
            {t('Limpiar filtros', 'Clear filters')}
          </Link>
        ) : null}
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
            {filtered
              ? t(
                  'No hay vacantes que coincidan con estos filtros. Cambia la unidad, el estado o limpia la búsqueda.',
                  'No vacancies match these filters. Change the unit, the status, or clear them.',
                )
              : t(
                  'No hay vacantes abiertas. Una se crea desde una solicitud aprobada, con el botón «Convertir en vacante» en su detalle.',
                  'There are no open vacancies. One is created from an approved request, with the “Convert to vacancy” button on its detail page.',
                )}
          </p>
        </div>
      ) : null}

      {!loading && items.length > 0 ? (
        <Table>
          <caption className="visually-hidden">
            {t('Vacantes, prospectos por etapa y días abiertos', 'Vacancies, prospects by stage and days open')}
          </caption>
          <thead>
            <tr>
              <th scope="col">{t('Folio', 'Folio')}</th>
              <th scope="col">{t('Puesto', 'Position')}</th>
              <th scope="col">{t('Unidad', 'Unit')}</th>
              <th scope="col">{t('Estado', 'Status')}</th>
              <th scope="col">{t('Plazas', 'Openings')}</th>
              <th scope="col">{t('Prospectos', 'Prospects')}</th>
              <th scope="col">{t('Días abiertos', 'Days open')}</th>
            </tr>
          </thead>
          <tbody>
            {items.map((item) => {
              // Four chips fit one scan line; the rest are named in the +N chip's title.
              const visibleStages = item.stageCounts.slice(0, 4)
              const hiddenStages = item.stageCounts.slice(4)
              const hiddenSummary = hiddenStages
                .map((stage) => `${stageLabel(stage.key, stage.name)} ${stage.count}`)
                .join(' · ')

              return (
                <tr key={item.id}>
                  <td className="mono">
                    <Link className="link" to={`/vacantes/${item.id}`}>
                      {item.folio}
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
                  <td>
                    <div className="prospects">
                      <Link
                        className="link prospects__total mono"
                        to={`/vacantes/${item.id}/embudo`}
                        title={t('Ver el embudo completo', 'View the whole pipeline')}
                        aria-label={t(
                          `Ver ${item.applicantCount} prospectos en el embudo de ${item.positionTitle}`,
                          `View ${item.applicantCount} prospects in the ${item.positionTitle} pipeline`,
                        )}
                      >
                        {item.applicantCount}
                      </Link>
                      {visibleStages.length > 0 ? (
                        <span className="prospects__stages">
                          {visibleStages.map((stage) => {
                            const label = stageLabel(stage.key, stage.name)
                            const terminal = stage.key === 'rejected' || stage.key === 'withdrawn'

                            return (
                              <Link
                                className={terminal ? 'chip chip--stage chip--stage-muted' : 'chip chip--stage'}
                                key={stage.key}
                                to={`/vacantes/${item.id}/embudo?etapa=${stage.key}`}
                                aria-label={t(
                                  `Ver ${label} ${stage.count} en el embudo de ${item.positionTitle}`,
                                  `View ${label} ${stage.count} in the ${item.positionTitle} pipeline`,
                                )}
                              >
                                {label}
                                {' '}
                                <span className="chip__count mono">{stage.count}</span>
                              </Link>
                            )
                          })}
                          {hiddenStages.length > 0 ? (
                            <span
                              className="chip chip--stage chip--stage-muted"
                              title={hiddenSummary}
                              aria-label={t(
                                `Más etapas: +${hiddenStages.length} — ${hiddenSummary}`,
                                `More stages: +${hiddenStages.length} — ${hiddenSummary}`,
                              )}
                            >
                              +{hiddenStages.length}
                            </span>
                          ) : null}
                        </span>
                      ) : null}
                    </div>
                  </td>
                  <td className="mono">{item.daysOpen ?? '—'}</td>
                </tr>
              )
            })}
          </tbody>
        </Table>
      ) : null}

      {!loading && items.length > 0 && hasMore ? (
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
