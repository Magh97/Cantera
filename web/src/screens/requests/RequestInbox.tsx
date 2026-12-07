import { useCallback, useEffect, useState } from 'react'
import { Link } from 'react-router'
import { ApiFailure } from '../../api/client'
import { listActivePositions, type PositionOption } from '../../api/catalogs'
import { decideRequest, listRequests, type RequestListItem } from '../../api/requests'
import { currentToken } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { dateTime, folio, requestKind, requestState } from '../../i18n/labels'

type View = 'mine' | 'all'

const views: { key: View; label: string }[] = [
  { key: 'mine', label: 'Esperan mi decisión' },
  { key: 'all', label: 'Todas' },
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
  const [failure, setFailure] = useState<ApiFailure | null>(null)
  const [deciding, setDeciding] = useState<RequestListItem | null>(null)

  useEffect(() => {
    let alive = true

    Promise.all([listRequests(currentToken(), view === 'mine'), listActivePositions(currentToken())])
      .then(([rows, available]) => {
        if (alive) {
          setItems(rows)
          setPositions(available)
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
  }, [view, reload])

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
          <h1>Solicitudes</h1>
          <p className="meta">
            Lo que espera una decisión y lo que ya se movió. Aprobar en un nivel pasa la solicitud
            al siguiente.
          </p>
        </div>
        <Link className="link" to="/solicitudes/nueva">
          Nueva solicitud
        </Link>
      </header>

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'NETWORK_UNREACHABLE'
              ? 'Sin conexión con el servidor.'
              : 'No se pudo leer la bandeja de solicitudes.'
          }
        />
      ) : null}

      <div className="modes" role="tablist" aria-label="Qué solicitudes ver">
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
            {view === 'mine'
              ? 'No hay solicitudes esperando tu decisión. La siguiente llegará cuando alguien la envíe.'
              : 'Todavía no hay solicitudes. La primera se crea con «Nueva solicitud».'}
          </p>
        </div>
      ) : null}

      {!loading && items.length > 0 ? (
        <table className="table">
          <caption className="visually-hidden">Solicitudes de personal y el nivel que esperan</caption>
          <thead>
            <tr>
              <th scope="col">Folio</th>
              <th scope="col">Tipo</th>
              <th scope="col">Puesto</th>
              <th scope="col">Personas</th>
              <th scope="col">Estado</th>
              <th scope="col">Espera a</th>
              <th scope="col">Decisión</th>
            </tr>
          </thead>
          <tbody>
            {items.map((item) => (
              <tr key={item.request.id}>
                <td className="mono">
                  <Link className="link" to={`/solicitudes/${item.request.id}`}>
                    {folio(item.request.id)}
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
                    <p className="meta">Programada: {dateTime(item.request.scheduledAt)}</p>
                  ) : null}
                </td>
                <td>
                  {item.waitingFor ? (
                    <>
                      {item.waitingFor.name}
                      <span className="meta"> · nivel {item.level}</span>
                    </>
                  ) : (
                    '—'
                  )}
                </td>
                <td>
                  {item.canDecide ? (
                    <button type="button" className="link" onClick={() => setDeciding(item)}>
                      Decidir
                    </button>
                  ) : (
                    <span className="meta">—</span>
                  )}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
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
          message: 'El motivo necesita al menos 10 caracteres.',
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
        Decisión de nivel {item.level} · espera a {item.waitingFor?.name ?? 'la persona resuelta'}
      </h2>
      <p className="meta">
        Solicitud {folio(item.request.id)} · {requestKind(item.request.kind)} ·{' '}
        {item.request.headcount} {item.request.headcount === 1 ? 'persona' : 'personas'}
      </p>

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'APPROVAL_OUT_OF_ORDER'
              ? 'El primer nivel todavía no ha decidido, así que este nivel no puede.'
              : failure.code === 'REJECTION_REASON_REQUIRED'
                ? 'Un rechazo necesita un motivo de al menos 10 caracteres.'
                : 'No se pudo registrar la decisión.'
          }
        />
      ) : null}

      <fieldset className="choice">
        <legend className="field__label">¿Qué decides?</legend>
        <div className="choice__options">
          <label className={`choice__option${decision === 'approved' ? ' choice__option--chosen' : ''}`}>
            <input
              type="radio"
              name="decision"
              value="approved"
              checked={decision === 'approved'}
              onChange={() => setDecision('approved')}
            />
            <span>Aprobar</span>
          </label>
          <label className={`choice__option${decision === 'rejected' ? ' choice__option--chosen' : ''}`}>
            <input
              type="radio"
              name="decision"
              value="rejected"
              checked={decision === 'rejected'}
              onChange={() => setDecision('rejected')}
            />
            <span>Rechazar</span>
          </label>
        </div>
      </fieldset>

      {decision === 'rejected' ? (
        <div className="field">
          <label className="field__label" htmlFor="motivo">
            Motivo del rechazo
          </label>
          <textarea
            id="motivo"
            className="field__input field__textarea"
            rows={4}
            value={reason}
            onChange={(event) => setReason(event.target.value)}
          />
          <p className="meta">{reason.trim().length} caracteres; el mínimo es 10.</p>
        </div>
      ) : null}

      <div className="form__actions">
        <Button loading={busy} onClick={() => void submit()}>
          Registrar decisión
        </Button>
        <Button variant="quiet" onClick={onClose}>
          Cancelar
        </Button>
      </div>
    </section>
  )
}
