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
import { dateTime, roleLabel } from '../../i18n/labels'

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
  // The initial read and a filter can overlap; only the newest answer may replace the table, or
  // the unfiltered rows arrive last and the screen shows what the user just filtered out.
  const sequence = useRef(0)

  function load(filter: { actorId: string; entity: string; entityId: string; from: string; to: string }) {
    const current = ++sequence.current
    setState({ status: 'loading' })

    queryAudit(currentToken(), {
      actorId: filter.actorId || undefined,
      entity: filter.entity.trim() || undefined,
      entityId: filter.entityId.trim() || undefined,
      from: filter.from ? startOfDay(filter.from) : undefined,
      to: filter.to ? endOfDay(filter.to) : undefined,
      take: 200,
    })
      .then((entries) => current === sequence.current && setState({ status: 'ready', entries }))
      .catch(
        (error) =>
          current === sequence.current &&
          setState({ status: 'error', failure: error instanceof ApiFailure ? error : unexpected() }),
      )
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

    queryAudit(currentToken(), { take: 200 })
      .then((entries) => alive && current === sequence.current && setState({ status: 'ready', entries }))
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
          <h1>Auditoría</h1>
        </header>
        <div className="empty">
          <p>Solo un administrador consulta la bitácora de la instalación.</p>
        </div>
      </article>
    )
  }

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>Auditoría</h1>
          <p className="meta">
            Cada cambio que el sistema registra, con quién lo hizo y con qué antes y después. Más
            nuevo primero; la consulta devuelve hasta 200 entradas.
          </p>
        </div>
        <div className="row-actions">
          <Link className="button button--quiet" to="/administracion">
            <span className="button__label">Volver a la configuración</span>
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
              Actor
            </label>
            <select
              id="audit-actor"
              className="field__input"
              value={actorId}
              onChange={(event) => setActorId(event.target.value)}
            >
              <option value="">Todos</option>
              {accounts.map((account) => (
                <option key={account.id} value={account.id}>
                  {account.fullName} · {account.email}
                </option>
              ))}
            </select>
          </div>

          <div className="field">
            <label className="field__label" htmlFor="audit-entity">
              Entidad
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
              Id de la entidad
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
              Desde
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
              Hasta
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
          <Button type="submit">Consultar</Button>
          <Button type="button" variant="quiet" onClick={clearFilters}>
            Limpiar los filtros
          </Button>
        </div>
      </form>

      {state.status === 'error' ? (
        <ErrorNotice failure={state.failure} message="No se pudo leer la bitácora." />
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
              ? 'Ninguna entrada coincide con estos filtros. Amplía el rango de fechas, quita la entidad o elige otro actor.'
              : 'La bitácora todavía no tiene entradas; el primer cambio que registre el sistema aparecerá aquí.'}
          </p>
        </div>
      ) : null}

      {state.status === 'ready' && state.entries.length > 0 ? (
        <table className="table">
          <thead>
            <tr>
              <th scope="col">Fecha</th>
              <th scope="col">Actor</th>
              <th scope="col">Entidad</th>
              <th scope="col">Acción</th>
              <th scope="col">Motivo</th>
              <th scope="col">Entrada</th>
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
                      'Sistema'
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
                  <td>{entry.reason ?? 'Sin motivo registrado'}</td>
                  <td>
                    <Button
                      variant="quiet"
                      onClick={() => navigate(`/administracion/auditoria/${entry.id}`)}
                    >
                      Abrir
                    </Button>
                  </td>
                </tr>
              )
            })}
          </tbody>
        </table>
      ) : null}
    </article>
  )
}

function unexpected(): ApiFailure {
  return new ApiFailure({
    code: 'UNEXPECTED_RESPONSE',
    message: 'La respuesta de la bitácora no se pudo leer.',
    correlationId: '',
  })
}
