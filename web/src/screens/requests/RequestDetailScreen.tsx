import { useEffect, useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router'
import { ApiFailure } from '../../api/client'
import {
  cancelRequestSchedule,
  cancelTermination,
  getRequest,
  rescheduleTermination,
  type RequestDetail,
} from '../../api/requests'
import { createVacancyFromRequest } from '../../api/vacancies'
import { listActivePositions, type PositionOption } from '../../api/catalogs'
import { currentToken, signedInProfile } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { folio, money, requestKind, requestState, roleLabel } from '../../i18n/labels'

function day(value: string | null | undefined): string {
  if (!value) {
    return '—'
  }

  const parsed = new Date(value)
  return Number.isNaN(parsed.getTime())
    ? value
    : new Intl.DateTimeFormat('es-MX', { day: '2-digit', month: 'short', year: 'numeric' }).format(parsed)
}

function instant(value: string): string {
  const parsed = new Date(value)

  return Number.isNaN(parsed.getTime())
    ? value
    : new Intl.DateTimeFormat('es-MX', {
        day: '2-digit',
        month: 'short',
        year: 'numeric',
        hour: '2-digit',
        minute: '2-digit',
      }).format(parsed)
}

/**
 * UI.md section 4, `Request detail`. Read-only on purpose: a request that left draft has no edit
 * route, and a screen that offers one would be lying about what the API allows. The trail is the
 * page's reason to exist — who decided what, at which level and when — so it is ordered and never
 * summarised into "aprobada".
 */
export function RequestDetailScreen() {
  const { id } = useParams()
  const navigate = useNavigate()
  const [detail, setDetail] = useState<RequestDetail | null>(null)
  const [positions, setPositions] = useState<PositionOption[]>([])
  const [loading, setLoading] = useState(true)
  const [converting, setConverting] = useState(false)
  const [saving, setSaving] = useState(false)
  const [failure, setFailure] = useState<ApiFailure | null>(null)
  const [terminationReason, setTerminationReason] = useState('')
  const [terminationDate, setTerminationDate] = useState('')
  const [terminationBusy, setTerminationBusy] = useState(false)

  useEffect(() => {
    let alive = true

    if (!id) {
      // The route always carries one; a missing id is not a state this screen can show.
      return
    }

    Promise.all([getRequest(currentToken(), id), listActivePositions(currentToken())])
      .then(([loaded, available]) => {
        if (alive) {
          setDetail(loaded)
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
  }, [id])

  if (loading) {
    return (
      <article className="page" aria-busy="true">
        <span className="skeleton skeleton--title" />
        <span className="skeleton skeleton--field" />
        <span className="skeleton skeleton--field" />
      </article>
    )
  }

  if (failure || !detail) {
    return (
      <article className="page">
        <header className="page__head">
          <div>
            <h1>Solicitud</h1>
            <p className="meta">La solicitud no se pudo leer.</p>
          </div>
        </header>

        {failure ? (
          <ErrorNotice
            failure={failure}
            message={
              failure.code === 'NOT_FOUND'
                ? 'Esa solicitud no existe en esta instalación.'
                : 'No se pudo leer la solicitud.'
            }
          />
        ) : null}

        <p>
          <Link className="link" to="/solicitudes">
            Volver a la bandeja
          </Link>
        </p>
      </article>
    )
  }

  const { request, approvals, chain, onBehalfOf, requesterName } = detail
  const position = positions.find((candidate) => candidate.id === request.positionId)
  const waiting = request.status === 'pending_approval' ? chain.find((approver) => approver.level === nextLevel(approvals, request.approvalRound, chain)) : undefined

  async function convert() {
    setConverting(true)
    setFailure(null)

    try {
      const vacancy = await createVacancyFromRequest(currentToken(), request.id)
      navigate(`/vacantes/${vacancy.id}`)
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
      }
    } finally {
      setConverting(false)
    }
  }

  async function cancelSchedule() {
    setSaving(true)
    setFailure(null)

    try {
      await cancelRequestSchedule(currentToken(), request.id)
      setDetail(await getRequest(currentToken(), request.id))
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
      }
    } finally {
      setSaving(false)
    }
  }

  const canChangeTermination =
    signedInProfile()?.roles.some(
      (role) => role === 'direction' || role === 'rh_manager' || role === 'administrator',
    ) ?? false
  const terminationAhead =
    request.kind === 'termination' &&
    request.status === 'approved' &&
    request.terminationDate !== null &&
    new Date(request.terminationDate) > new Date()

  async function moveTermination(action: 'cancel' | 'reschedule') {
    if (terminationReason.trim().length < 10) {
      setFailure(
        new ApiFailure({
          code: 'VALIDATION_FAILED',
          message: 'El cambio necesita un motivo de al menos 10 caracteres.',
          correlationId: '',
        }),
      )
      return
    }

    setTerminationBusy(true)
    setFailure(null)

    try {
      if (action === 'cancel') {
        await cancelTermination(currentToken(), request.id, terminationReason.trim())
      } else {
        await rescheduleTermination(
          currentToken(),
          request.id,
          terminationDate,
          terminationReason.trim(),
        )
      }

      setDetail(await getRequest(currentToken(), request.id))
      setTerminationReason('')
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
      }
    } finally {
      setTerminationBusy(false)
    }
  }

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>
            Solicitud <span className="mono">{folio(request.id)}</span>
          </h1>
          <p className="meta">
            {requestKind(request.kind)} · creada el {day(request.createdAt)}
          </p>
        </div>
        <Link className="link" to="/solicitudes">
          Volver a la bandeja
        </Link>
      </header>

      {request.scheduledAt ? (
        <p className="note">
          Programada para {instant(request.scheduledAt)}.{' '}
          <button type="button" className="link" disabled={saving} onClick={() => void cancelSchedule()}>
            Cancelar programación
          </button>
        </p>
      ) : null}

      {terminationAhead && canChangeTermination ? (
        <section className="panel" aria-labelledby="termination-change">
          <h2 id="termination-change">Baja programada</h2>
          <p className="meta">
            La baja surte efecto el {day(request.terminationDate)}. Antes de esa fecha se puede
            cancelar o mover con su motivo.
          </p>

          <div className="field">
            <label className="field__label" htmlFor="termination-reason">
              Motivo del cambio
            </label>
            <textarea
              id="termination-reason"
              className="field__input field__textarea"
              rows={3}
              value={terminationReason}
              onChange={(event) => setTerminationReason(event.target.value)}
            />
          </div>

          <div className="inline-fields">
            <div className="field">
              <label className="field__label" htmlFor="termination-new-date">
                Nueva fecha
              </label>
              <input
                id="termination-new-date"
                className="field__input"
                type="date"
                value={terminationDate}
                onChange={(event) => setTerminationDate(event.target.value)}
              />
            </div>
          </div>

          <div className="row-actions">
            <Button
              loading={terminationBusy}
              disabled={terminationDate === ''}
              onClick={() => void moveTermination('reschedule')}
            >
              Mover la fecha
            </Button>
            <Button
              variant="quiet"
              loading={terminationBusy}
              onClick={() => void moveTermination('cancel')}
            >
              Cancelar la baja
            </Button>
          </div>
        </section>
      ) : null}

      <div className="detail-layout">
        <div>
          <h2 className="ficha__title">Lo que se pide</h2>
          <dl className="summary">
            <div>
              <dt>Puesto</dt>
              <dd>{position ? `${position.code} · ${position.title}` : folio(request.positionId)}</dd>
            </div>
            <div>
              <dt>Personas</dt>
              <dd className="mono">{request.headcount}</dd>
            </div>
            <div>
              <dt>Presupuesto mensual</dt>
              <dd className="mono">{money(request.budgetMonthly)}</dd>
            </div>
            <div>
              <dt>Fondeo</dt>
              <dd>{request.fundingSource}</dd>
            </div>
            <div>
              <dt>Inicio objetivo</dt>
              <dd className="mono">{day(request.targetStartDate)}</dd>
            </div>
            <div>
              <dt>Ronda de aprobación</dt>
              <dd className="mono">{request.approvalRound}</dd>
            </div>
            {request.kind === 'temporary' ? (
              <div>
                <dt>Vigencia temporal</dt>
                <dd className="mono">
                  {day(request.targetStartDate)} — {day(request.temporaryEndDate)}
                </dd>
              </div>
            ) : null}
            {request.kind === 'extension' ? (
              <>
                <div>
                  <dt>Temporal que prolonga</dt>
                  <dd className="mono">{request.extendsRequestId ? folio(request.extendsRequestId) : '—'}</dd>
                </div>
                <div>
                  <dt>Nueva fecha de fin</dt>
                  <dd className="mono">{day(request.temporaryEndDate)}</dd>
                </div>
              </>
            ) : null}
            {request.kind === 'termination' ? (
              <>
                <div>
                  <dt>Empleado de la baja</dt>
                  <dd className="mono">
                    {request.terminatesEmployeeId ? folio(request.terminatesEmployeeId) : '—'}
                  </dd>
                </div>
                <div>
                  <dt>Fecha efectiva</dt>
                  <dd className="mono">{day(request.terminationDate)}</dd>
                </div>
                <div>
                  <dt>Tipo de baja</dt>
                  <dd>{request.terminationKind === 'involuntary' ? 'Involuntaria' : 'Voluntaria'}</dd>
                </div>
              </>
            ) : null}
            {onBehalfOf ? (
              <div>
                <dt>A favor de</dt>
                <dd>
                  {onBehalfOf.name}
                  {onBehalfOf.managerName ? <span className="meta"> · su jefe es {onBehalfOf.managerName}</span> : null}
                </dd>
              </div>
            ) : null}
          </dl>

          <h2 className="ficha__title">Justificación</h2>
          <p className="pending__body">{request.justification}</p>

          <h2 className="ficha__title">Bitácora de aprobación</h2>
          {approvals.length === 0 ? (
            <p className="meta">
              Nadie ha decidido todavía. La bitácora se llena cuando el primer nivel responde.
            </p>
          ) : (
            <ol className="trail">
              {approvals.map((approval) => (
                <li key={`${approval.round}-${approval.level}`} className="trail__item">
                  <div className="trail__head">
                    <span className="mono">
                      Ronda {approval.round} · nivel {approval.level}
                    </span>
                    <span className={approval.decision === 'approved' ? 'trail__decision trail__decision--yes' : 'trail__decision trail__decision--no'}>
                      {approval.decision === 'approved' ? 'Aprobó' : 'Rechazó'}
                    </span>
                  </div>
                  <p>
                    {approval.actorName ?? 'Sistema'}{' '}
                    <span className="meta">· {roleLabel(approval.roleAtDecision)}</span>
                  </p>
                  {approval.reason ? <p className="pending__body">{approval.reason}</p> : null}
                  <p className="mono meta">{instant(approval.decidedAt)}</p>
                </li>
              ))}
            </ol>
          )}
        </div>

        <aside className="ficha" aria-label="Estado de la solicitud">
          <h2>Estado</h2>
          <p>{requestState(request.status)}</p>

          <h3 className="ficha__title">Folio</h3>
          <p className="mono">{folio(request.id)}</p>

          <h3 className="ficha__title">Solicitante</h3>
          <p>{requesterName ?? '—'}</p>

          <h3 className="ficha__title">Siguiente paso</h3>
          {waiting ? (
            <p>
              Espera a {waiting.name} <span className="meta">· nivel {waiting.level}</span>
            </p>
          ) : request.status === 'pending_approval' ? (
            <p className="meta">Esperando la decisión del nivel que sigue.</p>
          ) : detail.vacancyId ? (
            <>
              <p>La solicitud ya es una vacante: ahí se publica, se pausa y se cierra.</p>
              <Link className="button button--primary" to={`/vacantes/${detail.vacancyId}`}>
                <span className="button__label">Ver vacante</span>
              </Link>
            </>
          ) : request.status === 'approved' ? (
            <>
              <p>Convierte la solicitud en vacante para publicarla.</p>
              <Button loading={converting} onClick={() => void convert()}>
                Convertir en vacante
              </Button>
            </>
          ) : (
            <p className="meta">La solicitud no espera ninguna decisión.</p>
          )}
        </aside>
      </div>
    </article>
  )
}

/** The level the current round is stopped at: 2 once the first has decided, 1 before. */
function nextLevel(
  approvals: RequestDetail['approvals'],
  round: number,
  chain: RequestDetail['chain'],
): number {
  const decided = new Set(
    approvals.filter((approval) => approval.round === round).map((approval) => approval.level),
  )
  const pending = chain
    .filter((approver) => !decided.has(approver.level))
    .sort((left, right) => left.level - right.level)

  return pending[0]?.level ?? chain[chain.length - 1]?.level ?? 1
}
