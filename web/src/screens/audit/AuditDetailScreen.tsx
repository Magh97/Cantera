import { useEffect, useState } from 'react'
import { Link, useParams } from 'react-router'
import { readAudit, type AuditDetail } from '../../api/audit'
import { ApiFailure } from '../../api/client'
import { currentToken, signedInProfile } from '../../api/session'
import { ErrorNotice } from '../../components/ErrorNotice'
import { dateTime, roleLabel } from '../../i18n/labels'

type LoadState =
  | { status: 'loading' }
  | { status: 'ready'; entry: AuditDetail }
  | { status: 'error'; failure: ApiFailure }

/**
 * T-121 and AUD-04. One entry with its two snapshots as a two-column diff of the fields both
 * sides share, not a wall of JSON: a field that only exists on one side still gets its row so the
 * change reads as "this appeared" or "this disappeared".
 */
export function AuditDetailScreen() {
  const profile = signedInProfile()
  const isAdministrator = profile?.roles.includes('administrator') ?? false
  const { id } = useParams<{ id: string }>()
  const [state, setState] = useState<LoadState>({ status: 'loading' })

  useEffect(() => {
    if (!isAdministrator || !id) {
      return
    }

    let alive = true

    readAudit(currentToken(), id)
      .then((entry) => alive && setState({ status: 'ready', entry }))
      .catch((error) =>
        alive &&
        setState({
          status: 'error',
          failure:
            error instanceof ApiFailure
              ? error
              : new ApiFailure({
                  code: 'UNEXPECTED_RESPONSE',
                  message: 'La entrada de la bitácora no se pudo leer.',
                  correlationId: '',
                }),
        }),
      )

    return () => {
      alive = false
    }
  }, [id, isAdministrator])

  if (!isAdministrator) {
    return (
      <article className="page">
        <header className="page__head">
          <h1>Entrada de auditoría</h1>
        </header>
        <div className="empty">
          <p>Solo un administrador abre una entrada de la bitácora.</p>
        </div>
      </article>
    )
  }

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>Entrada de auditoría</h1>
          <p className="meta">
            El antes y el después se comparan campo por campo; el motivo es el que se escribió al
            tomar la decisión.
          </p>
        </div>
        <div className="row-actions">
          <Link className="button button--quiet" to="/administracion/auditoria">
            <span className="button__label">Volver a la consulta</span>
          </Link>
        </div>
      </header>

      {state.status === 'loading' ? (
        <div className="sheet-loading" aria-busy="true">
          <span className="skeleton skeleton--field" />
          <span className="skeleton skeleton--field" />
        </div>
      ) : null}

      {state.status === 'error' ? (
        <ErrorNotice failure={state.failure} message="No se pudo abrir la entrada." />
      ) : null}

      {state.status === 'ready' ? <Entry entry={state.entry} /> : null}
    </article>
  )
}

function Entry({ entry }: { entry: AuditDetail }) {
  const before = parse(entry.before)
  const after = parse(entry.after)
  const fields = Array.from(new Set([...Object.keys(before), ...Object.keys(after)])).sort()

  return (
    <>
      <section className="panel" aria-labelledby="audit-facts">
        <h2 id="audit-facts">Datos de la entrada</h2>
        <dl className="facts">
          <div className="facts__row">
            <dt>Fecha</dt>
            <dd className="mono">{dateTime(entry.occurredAt)}</dd>
          </div>
          <div className="facts__row">
            <dt>Acción</dt>
            <dd className="mono">
              {entry.entity} · {entry.action}
            </dd>
          </div>
          <div className="facts__row">
            <dt>Id de la entidad</dt>
            <dd className="mono">{entry.entityId ?? 'Sin id'}</dd>
          </div>
          <div className="facts__row">
            <dt>Actor</dt>
            <dd className="mono">{entry.actorId ?? 'Sistema'}</dd>
          </div>
          <div className="facts__row">
            <dt>Rol del actor</dt>
            <dd>
              {entry.actorRole
                ? entry.actorRole
                    .split(',')
                    .map((role) => roleLabel(role))
                    .join(', ')
                : 'Sin rol registrado'}
            </dd>
          </div>
          <div className="facts__row">
            <dt>Correlación</dt>
            <dd className="mono">{entry.correlationId}</dd>
          </div>
          <div className="facts__row">
            <dt>Origen</dt>
            <dd className="mono">{entry.ipAddress ?? 'Sin dirección registrada'}</dd>
          </div>
        </dl>
      </section>

      <section className="panel" aria-labelledby="audit-reason">
        <h2 id="audit-reason">Motivo</h2>
        <p>{entry.reason ?? 'Sin motivo registrado'}</p>
      </section>

      <section className="panel" aria-labelledby="audit-diff">
        <h2 id="audit-diff">Antes y después</h2>

        {fields.length === 0 ? (
          <p>Esta entrada no guarda snapshots: es una acción que se registra sin cambiar valores.</p>
        ) : (
          <table className="table">
            <thead>
              <tr>
                <th scope="col">Campo</th>
                <th scope="col">Antes</th>
                <th scope="col">Después</th>
              </tr>
            </thead>
            <tbody>
              {fields.map((field) => (
                <tr key={field}>
                  <td className="mono">{field}</td>
                  <td className="mono">{show(before[field])}</td>
                  <td className="mono">{show(after[field])}</td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </section>
    </>
  )
}

function parse(snapshot: string | null): Record<string, unknown> {
  if (!snapshot) {
    return {}
  }

  try {
    const value = JSON.parse(snapshot) as unknown
    return value !== null && typeof value === 'object' && !Array.isArray(value)
      ? (value as Record<string, unknown>)
      : { valor: value }
  } catch {
    return { valor: snapshot }
  }
}

function show(value: unknown): string {
  if (value === undefined || value === null) {
    return '—'
  }

  return typeof value === 'string' ? value : JSON.stringify(value)
}
