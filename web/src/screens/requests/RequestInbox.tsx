import { useCallback, useEffect, useState } from 'react'
import { Link } from 'react-router'
import { ApiFailure } from '../../api/client'
import { listActivePositions, type PositionOption } from '../../api/catalogs'
import { decideRequest, listRequests, requestSummary, type RequestListItem, type RequestSummary } from '../../api/requests'
import { currentToken } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { Table } from '../../components/Table'
import { dateTime, folio, requestKind, requestState } from '../../i18n/labels'
import { t } from '../../i18n/language'

type View = 'mine' | 'all'

const views: { key: View; label: string }[] = [
  { key: 'mine', label: t('Esperan mi decisión', 'Awaiting my decision') },
  { key: 'all', label: t('Todas', 'All') },
]

/**
 * UI.md section 4, `Approvals inbox` and `Decision dialog`. The tray and the decision share one
 * rule: the list marks a row decidable with the same function the decision uses to accept it, so
 * the inbox cannot offer a decision the API would refuse.
 */
export function RequestInbox() {
  const [items, setItems] = useState<RequestListItem[]>([])
  const [positions, setPositions] = useState<PositionOption[]>([])
  const [view, setView] = useState<View>('mine')
  const [reload, setReload] = useState(0)
  const [loading, setLoading] = useState(true)
  const [loadingMore, setLoadingMore] = useState(false)
  const [hasMore, setHasMore] = useState(false)
  const [failure, setFailure] = useState<ApiFailure | null>(null)
  const [deciding, setDeciding] = useState<RequestListItem | null>(null)
  const [summary, setSummary] = useState<RequestSummary>({ all: 0, awaitingMe: 0 })

  const PAGE = 50

  useEffect(() => {
    let alive = true

    Promise.all([
      listRequests(currentToken(), view === 'mine', 0, PAGE),
      listActivePositions(currentToken()),
      requestSummary(currentToken()).catch(() => null),
    ])
      .then(([rows, available, counts]) => {
        if (alive) {
          setItems(rows)
          setPositions(available)
          if (counts) {
            setSummary(counts)
          }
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
  }, [view, reload])

  async function loadMore() {
    const last = items[items.length - 1]

    if (!last) {
      return
    }

    setLoadingMore(true)

    try {
      const rows = await listRequests(currentToken(), view === 'mine', 0, PAGE, last.request.id)
      setItems([...items, ...rows])
      setHasMore(rows.length === PAGE)
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    } finally {
      setLoadingMore(false)
    }
  }

  // A decision lands in another transaction, so the tray is re-read instead of patched in place:
  // a row that stays on screen after somebody else decided it is worse than a second request.
  const refresh = useCallback(() => {
    setReload((count) => count + 1)
  }, [])

  function positionLabel(positionId: string): string {
    const position = positions.find((candidate) => candidate.id === positionId)
    return position ? `${position.code} · ${position.title}` : folio(positionId)
  }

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
          <h1>{t('Solicitudes', 'Requests')}</h1>
          <p className="meta">
            {t(
              'Lo que espera una decisión y lo que ya se movió. Aprobar en un nivel pasa la solicitud al siguiente.',
              'What awaits a decision and what has already moved. Approving at one level passes the request to the next.',
            )}
          </p>
        </div>
        <Link className="link" to="/solicitudes/nueva">
          {t('Nueva solicitud', 'New request')}
        </Link>
      </header>

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'NETWORK_UNREACHABLE'
              ? t('Sin conexión con el servidor.', 'No connection to the server.')
              : t('No se pudo leer la bandeja de solicitudes.', 'The request inbox could not be read.')
          }
        />
      ) : null}

      <div className="modes" role="tablist" aria-label={t('Qué solicitudes ver', 'Which requests to see')}>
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
            <span className="modes__count mono">
              {candidate.key === 'mine' ? summary.awaitingMe : summary.all}
            </span>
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
            {view === 'mine'
              ? t(
                  'No hay solicitudes esperando tu decisión. La siguiente llegará cuando alguien la envíe.',
                  'No requests are awaiting your decision. The next one will arrive when someone sends it.',
                )
              : t(
                  'Todavía no hay solicitudes. La primera se crea con «Nueva solicitud».',
                  'There are no requests yet. The first one is created with “New request”.',
                )}
          </p>
        </div>
      ) : null}

      {!loading && items.length > 0 ? (
        <Table>
          <caption className="visually-hidden">
            {t('Solicitudes de personal y el nivel que esperan', 'Staff requests and the level they await')}
          </caption>
          <thead>
            <tr>
              <th scope="col">{t('Folio', 'Reference')}</th>
              <th scope="col">{t('Tipo', 'Type')}</th>
              <th scope="col">{t('Puesto', 'Position')}</th>
              <th scope="col">{t('Personas', 'People')}</th>
              <th scope="col">{t('Estado', 'Status')}</th>
              <th scope="col">{t('Espera a', 'Awaiting')}</th>
              <th scope="col">{t('Decisión', 'Decision')}</th>
            </tr>
          </thead>
          <tbody>
            {items.map((item) => (
              <tr key={item.request.id}>
                <td className="mono">
                  <Link className="link" to={`/solicitudes/${item.request.id}`}>
                    {item.request.folio}
                  </Link>
                </td>
                <td>{requestKind(item.request.kind)}</td>
                <td>{positionLabel(item.request.positionId)}</td>
                <td className="mono">
                  {item.request.kind === 'extension' || item.request.kind === 'termination'
                    ? '—'
                    : item.request.headcount}
                </td>
                <td>
                  {requestState(item.request.status)}
                  {item.request.scheduledAt ? (
                    <p className="meta">
                      {t('Programada:', 'Scheduled:')} {dateTime(item.request.scheduledAt)}
                    </p>
                  ) : null}
                </td>
                <td>
                  {item.waitingFor ? (
                    <>
                      {item.waitingFor.name}
                      <span className="meta"> · {t('nivel', 'level')} {item.level}</span>
                    </>
                  ) : (
                    '—'
                  )}
                </td>
                <td>
                  {item.canDecide ? (
                    <button type="button" className="link" onClick={() => setDeciding(item)}>
                      {t('Decidir', 'Decide')}
                    </button>
                  ) : (
                    <span className="meta">—</span>
                  )}
                </td>
              </tr>
            ))}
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

      {deciding ? (
        <DecisionDialog
          item={deciding}
          onClose={() => setDeciding(null)}
          onDecided={() => {
            setDeciding(null)
            setLoading(true)
            refresh()
          }}
        />
      ) : null}
    </article>
  )
}

/**
 * UI.md section 4, `Decision dialog`: the dialog names the level and the approver it expects,
 * because "aprobar" without saying who is approving what level is a signature without a page.
 */
function DecisionDialog({
  item,
  onClose,
  onDecided,
}: {
  item: RequestListItem
  onClose: () => void
  onDecided: () => void
}) {
  const [decision, setDecision] = useState<'approved' | 'rejected'>('approved')
  const [reason, setReason] = useState('')
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<ApiFailure | null>(null)

  async function submit() {
    if (!item.level) {
      return
    }

    if (decision === 'rejected' && reason.trim().length < 10) {
      setFailure(null)
      setFailure(
        new ApiFailure({
          code: 'REJECTION_REASON_REQUIRED',
          message: t('El motivo necesita al menos 10 caracteres.', 'The reason needs at least 10 characters.'),
          field: 'reason',
          correlationId: '',
        }),
      )
      return
    }

    setBusy(true)
    setFailure(null)

    try {
      await decideRequest(currentToken(), item.request.id, {
        decision,
        level: item.level,
        reason: decision === 'rejected' ? reason.trim() : undefined,
      })
      onDecided()
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
      }
    } finally {
      setBusy(false)
    }
  }

  return (
    <section className="panel" role="dialog" aria-labelledby="decision-titulo">
      <h2 id="decision-titulo">
        {t('Decisión de nivel', 'Level decision')} {item.level} · {t('espera a', 'awaiting')}{' '}
        {item.waitingFor?.name ?? t('la persona resuelta', 'the resolved approver')}
      </h2>
      <p className="meta">
        {t('Solicitud', 'Request')} {item.request.folio} · {requestKind(item.request.kind)} ·{' '}
        {item.request.headcount} {item.request.headcount === 1 ? t('persona', 'person') : t('personas', 'people')}
      </p>

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'APPROVAL_OUT_OF_ORDER'
              ? t(
                  'El primer nivel todavía no ha decidido, así que este nivel no puede.',
                  'The first level has not decided yet, so this level cannot.',
                )
              : failure.code === 'REJECTION_REASON_REQUIRED'
                ? t(
                    'Un rechazo necesita un motivo de al menos 10 caracteres.',
                    'A rejection needs a reason of at least 10 characters.',
                  )
                : t('No se pudo registrar la decisión.', 'The decision could not be recorded.')
          }
        />
      ) : null}

      <fieldset className="choice">
        <legend className="field__label">{t('¿Qué decides?', 'What do you decide?')}</legend>
        <div className="choice__options">
          <label className={`choice__option${decision === 'approved' ? ' choice__option--chosen' : ''}`}>
            <input
              type="radio"
              name="decision"
              value="approved"
              checked={decision === 'approved'}
              onChange={() => setDecision('approved')}
            />
            <span>{t('Aprobar', 'Approve')}</span>
          </label>
          <label className={`choice__option${decision === 'rejected' ? ' choice__option--chosen' : ''}`}>
            <input
              type="radio"
              name="decision"
              value="rejected"
              checked={decision === 'rejected'}
              onChange={() => setDecision('rejected')}
            />
            <span>{t('Rechazar', 'Reject')}</span>
          </label>
        </div>
      </fieldset>

      {decision === 'rejected' ? (
        <div className="field">
          <label className="field__label" htmlFor="motivo">
            {t('Motivo del rechazo', 'Reason for rejection')}
          </label>
          <textarea
            id="motivo"
            className="field__input field__textarea"
            rows={4}
            value={reason}
            onChange={(event) => setReason(event.target.value)}
          />
          <p className="meta">
            {reason.trim().length}{' '}
            {t('caracteres; el mínimo es 10.', 'characters; the minimum is 10.')}
          </p>
        </div>
      ) : null}

      <div className="form__actions">
        <Button loading={busy} onClick={() => void submit()}>
          {t('Registrar decisión', 'Record decision')}
        </Button>
        <Button variant="quiet" onClick={onClose}>
          {t('Cancelar', 'Cancel')}
        </Button>
      </div>
    </section>
  )
}
