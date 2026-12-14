import { useEffect, useState } from 'react'
import { Link, useParams } from 'react-router'
import { readAudit, type AuditDetail } from '../../api/audit'
import { ApiFailure } from '../../api/client'
import { currentToken, signedInProfile } from '../../api/session'
import { ErrorNotice } from '../../components/ErrorNotice'
import { Table } from '../../components/Table'
import { dateTime, roleLabel } from '../../i18n/labels'
import { t } from '../../i18n/language'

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
                  message: t('La entrada de la bitácora no se pudo leer.', 'The log entry could not be read.'),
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
          <h1>{t('Entrada de auditoría', 'Audit entry')}</h1>
        </header>
        <div className="empty">
          <p>{t('Solo un administrador abre una entrada de la bitácora.', 'Only an administrator can open a log entry.')}</p>
        </div>
      </article>
    )
  }

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>{t('Entrada de auditoría', 'Audit entry')}</h1>
          <p className="meta">
            {t('El antes y el después se comparan campo por campo; el motivo es el que se escribió al tomar la decisión.', 'Before and after are compared field by field; the reason is the one written when the decision was made.')}
          </p>
        </div>
        <div className="row-actions">
          <Link className="button button--quiet" to="/administracion/auditoria">
            <span className="button__label">{t('Volver a la consulta', 'Back to the query')}</span>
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
        <ErrorNotice failure={state.failure} message={t('No se pudo abrir la entrada.', 'The entry could not be opened.')} />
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
        <h2 id="audit-facts">{t('Datos de la entrada', 'Entry data')}</h2>
        <dl className="facts">
          <div className="facts__row">
            <dt>{t('Fecha', 'Date')}</dt>
            <dd className="mono">{dateTime(entry.occurredAt)}</dd>
          </div>
          <div className="facts__row">
            <dt>{t('Acción', 'Action')}</dt>
            <dd className="mono">
              {entry.entity} · {entry.action}
            </dd>
          </div>
          <div className="facts__row">
            <dt>{t('Id de la entidad', 'Entity id')}</dt>
            <dd className="mono">{entry.entityId ?? t('Sin id', 'No id')}</dd>
          </div>
          <div className="facts__row">
            <dt>{t('Actor', 'Actor')}</dt>
            <dd className="mono">{entry.actorId ?? t('Sistema', 'System')}</dd>
          </div>
          <div className="facts__row">
            <dt>{t('Rol del actor', 'Actor role')}</dt>
            <dd>
              {entry.actorRole
                ? entry.actorRole
                    .split(',')
                    .map((role) => roleLabel(role))
                    .join(', ')
                : t('Sin rol registrado', 'No role recorded')}
            </dd>
          </div>
          <div className="facts__row">
            <dt>{t('Correlación', 'Correlation')}</dt>
            <dd className="mono">{entry.correlationId}</dd>
          </div>
          <div className="facts__row">
            <dt>{t('Origen', 'Origin')}</dt>
            <dd className="mono">{entry.ipAddress ?? t('Sin dirección registrada', 'No address recorded')}</dd>
          </div>
        </dl>
      </section>

      <section className="panel" aria-labelledby="audit-reason">
        <h2 id="audit-reason">{t('Motivo', 'Reason')}</h2>
        <p>{entry.reason ?? t('Sin motivo registrado', 'No reason recorded')}</p>
      </section>

      <section className="panel" aria-labelledby="audit-diff">
        <h2 id="audit-diff">{t('Antes y después', 'Before and after')}</h2>

        {fields.length === 0 ? (
          <p>{t('Esta entrada no guarda snapshots: es una acción que se registra sin cambiar valores.', 'This entry stores no snapshots: it is an action recorded without changing values.')}</p>
        ) : (
          <Table>
            <thead>
              <tr>
                <th scope="col">{t('Campo', 'Field')}</th>
                <th scope="col">{t('Antes', 'Before')}</th>
                <th scope="col">{t('Después', 'After')}</th>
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
          </Table>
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
