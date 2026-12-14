import { useEffect, useRef, useState } from 'react'
import { Link, useNavigate } from 'react-router'
import {
  endOfDay,
  listAccounts,
  queryAudit,
  startOfDay,
  type AccountOption,
  type AuditEntry,
} from '../../api/audit'
import { ApiFailure } from '../../api/client'
import { currentToken, signedInProfile } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { Table } from '../../components/Table'
import { dateTime, roleLabel } from '../../i18n/labels'
import { t } from '../../i18n/language'

type LoadState =
  | { status: 'loading' }
  | { status: 'ready'; entries: AuditEntry[] }
  | { status: 'error'; failure: ApiFailure }

/** The entities the tenant writes today; the field is free text because the log outlives this list. */
const knownEntities = [
  'candidate',
  'employee',
  'headcount_request',
  'offer',
  'publication_record',
  'user_role',
  'vacancy',
]

/**
 * T-121, AUD-02 and AUD-04. The log is read-only and newest first. The filters are the ones the API
 * accepts: a person, an entity, an entity id and a day range. The actor is chosen from the account
 * list because an entry stores the id, and a support call needs the address, not a GUID.
 */
export function AuditScreen() {
  const profile = signedInProfile()
  const isAdministrator = profile?.roles.includes('administrator') ?? false
  const navigate = useNavigate()

  const [state, setState] = useState<LoadState>({ status: 'loading' })
  const [accounts, setAccounts] = useState<AccountOption[]>([])
  const [actorId, setActorId] = useState('')
  const [entity, setEntity] = useState('')
  const [entityId, setEntityId] = useState('')
  const [from, setFrom] = useState('')
  const [to, setTo] = useState('')
  const [filtered, setFiltered] = useState(false)
  const [hasMore, setHasMore] = useState(false)
  const [loadingMore, setLoadingMore] = useState(false)
  const lastFilter = useRef({ actorId: '', entity: '', entityId: '', from: '', to: '' })
  // The initial read and a filter can overlap; only the newest answer may replace the table, or
  // the unfiltered rows arrive last and the screen shows what the user just filtered out.
  const sequence = useRef(0)

  const PAGE = 50

  function load(filter: { actorId: string; entity: string; entityId: string; from: string; to: string }) {
    const current = ++sequence.current
    lastFilter.current = filter
    setState({ status: 'loading' })

    queryAudit(currentToken(), {
      actorId: filter.actorId || undefined,
      entity: filter.entity.trim() || undefined,
      entityId: filter.entityId.trim() || undefined,
      from: filter.from ? startOfDay(filter.from) : undefined,
      to: filter.to ? endOfDay(filter.to) : undefined,
      take: PAGE,
    })
      .then((entries) => {
        if (current === sequence.current) {
          setState({ status: 'ready', entries })
          setHasMore(entries.length === PAGE)
        }
      })
      .catch(
        (error) =>
          current === sequence.current &&
          setState({ status: 'error', failure: error instanceof ApiFailure ? error : unexpected() }),
      )
  }

  async function loadMore() {
    if (state.status !== 'ready') {
      return
    }

    const last = state.entries[state.entries.length - 1]

    if (!last) {
      return
    }

    setLoadingMore(true)

    try {
      const entries = await queryAudit(currentToken(), {
        actorId: lastFilter.current.actorId || undefined,
        entity: lastFilter.current.entity.trim() || undefined,
        entityId: lastFilter.current.entityId.trim() || undefined,
        from: lastFilter.current.from ? startOfDay(lastFilter.current.from) : undefined,
        to: lastFilter.current.to ? endOfDay(lastFilter.current.to) : undefined,
        take: PAGE,
        cursor: last.id,
      })
      setState({ status: 'ready', entries: [...state.entries, ...entries] })
      setHasMore(entries.length === PAGE)
    } catch (error) {
      setState({ status: 'error', failure: error instanceof ApiFailure ? error : unexpected() })
    } finally {
      setLoadingMore(false)
    }
  }

  useEffect(() => {
    if (!isAdministrator) {
      return
    }

    let alive = true
    const current = ++sequence.current

    listAccounts(currentToken())
      .then((rows) => alive && setAccounts(rows))
      .catch(() => alive && setAccounts([]))

    queryAudit(currentToken(), { take: PAGE })
      .then((entries) => {
        if (alive && current === sequence.current) {
          setState({ status: 'ready', entries })
          setHasMore(entries.length === PAGE)
        }
      })
      .catch(
        (error) =>
          alive &&
          current === sequence.current &&
          setState({ status: 'error', failure: error instanceof ApiFailure ? error : unexpected() }),
      )

    return () => {
      alive = false
    }
  }, [isAdministrator])

  const actors = new Map(accounts.map((account) => [account.id, account]))

  function clearFilters() {
    setActorId('')
    setEntity('')
    setEntityId('')
    setFrom('')
    setTo('')
    setFiltered(false)
    load({ actorId: '', entity: '', entityId: '', from: '', to: '' })
  }

  if (!isAdministrator) {
    return (
      <article className="page">
        <header className="page__head">
          <h1>{t('Auditoría', 'Audit')}</h1>
        </header>
        <div className="empty">
          <p>{t('Solo un administrador consulta la bitácora de la instalación.', 'Only an administrator can view the installation log.')}</p>
        </div>
      </article>
    )
  }

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>{t('Auditoría', 'Audit')}</h1>
          <p className="meta">
            {t('Cada cambio que el sistema registra, con quién lo hizo y con qué antes y después. Más nuevo primero; la consulta devuelve hasta 200 entradas.', 'Every change the system records, with who made it and with what before and after. Newest first; the query returns up to 200 entries.')}
          </p>
        </div>
        <div className="row-actions">
          <Link className="button button--quiet" to="/administracion">
            <span className="button__label">{t('Volver a la configuración', 'Back to settings')}</span>
          </Link>
        </div>
      </header>

      <form
        className="panel"
        onSubmit={(event) => {
          event.preventDefault()
          setFiltered(true)
          load({ actorId, entity, entityId, from, to })
        }}
      >
        <div className="inline-fields">
          <div className="field">
            <label className="field__label" htmlFor="audit-actor">
              {t('Actor', 'Actor')}
            </label>
            <select
              id="audit-actor"
              className="field__input"
              value={actorId}
              onChange={(event) => setActorId(event.target.value)}
            >
              <option value="">{t('Todos', 'All')}</option>
              {accounts.map((account) => (
                <option key={account.id} value={account.id}>
                  {account.fullName} · {account.email}
                </option>
              ))}
            </select>
          </div>

          <div className="field">
            <label className="field__label" htmlFor="audit-entity">
              {t('Entidad', 'Entity')}
            </label>
            <input
              id="audit-entity"
              className="field__input"
              type="text"
              list="audit-entities"
              placeholder="vacancy"
              value={entity}
              onChange={(event) => setEntity(event.target.value)}
            />
            <datalist id="audit-entities">
              {knownEntities.map((name) => (
                <option key={name} value={name} />
              ))}
            </datalist>
          </div>

          <div className="field">
            <label className="field__label" htmlFor="audit-entity-id">
              {t('Id de la entidad', 'Entity id')}
            </label>
            <input
              id="audit-entity-id"
              className="field__input mono"
              type="text"
              value={entityId}
              onChange={(event) => setEntityId(event.target.value)}
            />
          </div>
        </div>

        <div className="inline-fields">
          <div className="field">
            <label className="field__label" htmlFor="audit-from">
              {t('Desde', 'From')}
            </label>
            <input
              id="audit-from"
              className="field__input"
              type="date"
              value={from}
              onChange={(event) => setFrom(event.target.value)}
            />
          </div>

          <div className="field">
            <label className="field__label" htmlFor="audit-to">
              {t('Hasta', 'To')}
            </label>
            <input
              id="audit-to"
              className="field__input"
              type="date"
              value={to}
              onChange={(event) => setTo(event.target.value)}
            />
          </div>
        </div>

        <div className="form__actions">
          <Button type="submit">{t('Consultar', 'Query')}</Button>
          <Button type="button" variant="quiet" onClick={clearFilters}>
            {t('Limpiar los filtros', 'Clear filters')}
          </Button>
        </div>
      </form>

      {state.status === 'error' ? (
        <ErrorNotice failure={state.failure} message={t('No se pudo leer la bitácora.', 'The log could not be read.')} />
      ) : null}

      {state.status === 'loading' ? (
        <div className="sheet-loading" aria-busy="true">
          <span className="skeleton skeleton--field" />
          <span className="skeleton skeleton--field" />
        </div>
      ) : null}

      {state.status === 'ready' && state.entries.length === 0 ? (
        <div className="empty">
          <p>
            {filtered
              ? t('Ninguna entrada coincide con estos filtros. Amplía el rango de fechas, quita la entidad o elige otro actor.', 'No entry matches these filters. Widen the date range, remove the entity or choose another actor.')
              : t('La bitácora todavía no tiene entradas; el primer cambio que registre el sistema aparecerá aquí.', 'The log has no entries yet; the first change the system records will appear here.')}
          </p>
        </div>
      ) : null}

      {state.status === 'ready' && state.entries.length > 0 ? (
        <Table>
          <thead>
            <tr>
              <th scope="col">{t('Fecha', 'Date')}</th>
              <th scope="col">{t('Actor', 'Actor')}</th>
              <th scope="col">{t('Entidad', 'Entity')}</th>
              <th scope="col">{t('Acción', 'Action')}</th>
              <th scope="col">{t('Motivo', 'Reason')}</th>
              <th scope="col">{t('Entrada', 'Entry')}</th>
            </tr>
          </thead>
          <tbody>
            {state.entries.map((entry) => {
              const actor = entry.actorId ? actors.get(entry.actorId) : undefined

              return (
                <tr key={entry.id}>
                  <td className="mono">{dateTime(entry.occurredAt)}</td>
                  <td>
                    {actor ? (
                      <>
                        {actor.fullName}
                        <span className="meta"> · {actor.email}</span>
                      </>
                    ) : entry.actorId ? (
                      <span className="mono">{entry.actorId}</span>
                    ) : (
                      t('Sistema', 'System')
                    )}
                    {entry.actorRole ? (
                      <span className="meta">
                        {' '}
                        ·{' '}
                        {entry.actorRole
                          .split(',')
                          .map((role) => roleLabel(role))
                          .join(', ')}
                      </span>
                    ) : null}
                  </td>
                  <td className="mono">{entry.entity}</td>
                  <td className="mono">{entry.action}</td>
                  <td>{entry.reason ?? t('Sin motivo registrado', 'No reason recorded')}</td>
                  <td>
                    <Button
                      variant="quiet"
                      onClick={() => navigate(`/administracion/auditoria/${entry.id}`)}
                    >
                      {t('Abrir', 'Open')}
                    </Button>
                  </td>
                </tr>
              )
            })}
          </tbody>
        </Table>
      ) : null}

      {state.status === 'ready' && hasMore ? (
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

function unexpected(): ApiFailure {
  return new ApiFailure({
    code: 'UNEXPECTED_RESPONSE',
    message: t('La respuesta de la bitácora no se pudo leer.', 'The log response could not be read.'),
    correlationId: '',
  })
}
