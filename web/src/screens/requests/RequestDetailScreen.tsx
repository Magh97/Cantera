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
import { t } from '../../i18n/language'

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
            <h1>{t('Solicitud', 'Request')}</h1>
            <p className="meta">{t('La solicitud no se pudo leer.', 'The request could not be read.')}</p>
          </div>
        </header>

        {failure ? (
          <ErrorNotice
            failure={failure}
            message={
              failure.code === 'NOT_FOUND'
                ? t(
                    'Esa solicitud no existe en esta instalación.',
                    'That request does not exist in this installation.',
                  )
                : t('No se pudo leer la solicitud.', 'The request could not be read.')
            }
          />
        ) : null}

        <p>
          <Link className="link" to="/solicitudes">
            {t('Volver a la bandeja', 'Back to the inbox')}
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
          message: t(
            'El cambio necesita un motivo de al menos 10 caracteres.',
            'The change needs a reason of at least 10 characters.',
          ),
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
            {t('Solicitud', 'Request')} <span className="mono">{folio(request.id)}</span>
          </h1>
          <p className="meta">
            {requestKind(request.kind)} · {t('creada el', 'created on')} {day(request.createdAt)}
          </p>
        </div>
        <Link className="link" to="/solicitudes">
          {t('Volver a la bandeja', 'Back to the inbox')}
        </Link>
      </header>

      {request.scheduledAt ? (
        <p className="note">
          {t('Programada para', 'Scheduled for')} {instant(request.scheduledAt)}.{' '}
          <button type="button" className="link" disabled={saving} onClick={() => void cancelSchedule()}>
            {t('Cancelar programación', 'Cancel schedule')}
          </button>
        </p>
      ) : null}

      {terminationAhead && canChangeTermination ? (
        <section className="panel" aria-labelledby="termination-change">
          <h2 id="termination-change">{t('Baja programada', 'Scheduled termination')}</h2>
          <p className="meta">
            {t('La baja surte efecto el', 'The termination takes effect on')}{' '}
            {day(request.terminationDate)}.{' '}
            {t(
              'Antes de esa fecha se puede cancelar o mover con su motivo.',
              'Before that date it can be cancelled or moved with a reason.',
            )}
          </p>

          <div className="field">
            <label className="field__label" htmlFor="termination-reason">
              {t('Motivo del cambio', 'Reason for the change')}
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
                {t('Nueva fecha', 'New date')}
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
              {t('Mover la fecha', 'Move the date')}
            </Button>
            <Button
              variant="quiet"
              loading={terminationBusy}
              onClick={() => void moveTermination('cancel')}
            >
              {t('Cancelar la baja', 'Cancel the termination')}
            </Button>
          </div>
        </section>
      ) : null}

      <div className="detail-layout">
        <div>
          <h2 className="ficha__title">{t('Lo que se pide', 'What is requested')}</h2>
          <dl className="summary">
            <div>
              <dt>{t('Puesto', 'Position')}</dt>
              <dd>{position ? `${position.code} · ${position.title}` : folio(request.positionId)}</dd>
            </div>
            <div>
              <dt>{t('Personas', 'People')}</dt>
              <dd className="mono">{request.headcount}</dd>
            </div>
            <div>
              <dt>{t('Presupuesto mensual', 'Monthly budget')}</dt>
              <dd className="mono">{money(request.budgetMonthly)}</dd>
            </div>
            <div>
              <dt>{t('Fondeo', 'Funding')}</dt>
              <dd>{request.fundingSource}</dd>
            </div>
            <div>
              <dt>{t('Inicio objetivo', 'Target start')}</dt>
              <dd className="mono">{day(request.targetStartDate)}</dd>
            </div>
            <div>
              <dt>{t('Ronda de aprobación', 'Approval round')}</dt>
              <dd className="mono">{request.approvalRound}</dd>
            </div>
            {request.kind === 'temporary' ? (
              <div>
                <dt>{t('Vigencia temporal', 'Temporary term')}</dt>
                <dd className="mono">
                  {day(request.targetStartDate)} — {day(request.temporaryEndDate)}
                </dd>
              </div>
            ) : null}
            {request.kind === 'extension' ? (
              <>
                <div>
                  <dt>{t('Temporal que prolonga', 'Temporary position extended')}</dt>
                  <dd className="mono">{request.extendsRequestId ? folio(request.extendsRequestId) : '—'}</dd>
                </div>
                <div>
                  <dt>{t('Nueva fecha de fin', 'New end date')}</dt>
                  <dd className="mono">{day(request.temporaryEndDate)}</dd>
                </div>
              </>
            ) : null}
            {request.kind === 'termination' ? (
              <>
                <div>
                  <dt>{t('Empleado de la baja', 'Employee being terminated')}</dt>
                  <dd className="mono">
                    {request.terminatesEmployeeId ? folio(request.terminatesEmployeeId) : '—'}
                  </dd>
                </div>
                <div>
                  <dt>{t('Fecha efectiva', 'Effective date')}</dt>
                  <dd className="mono">{day(request.terminationDate)}</dd>
                </div>
                <div>
                  <dt>{t('Tipo de baja', 'Termination type')}</dt>
                  <dd>
                    {request.terminationKind === 'involuntary'
                      ? t('Involuntaria', 'Involuntary')
                      : t('Voluntaria', 'Voluntary')}
                  </dd>
                </div>
              </>
            ) : null}
            {onBehalfOf ? (
              <div>
                <dt>{t('A favor de', 'On behalf of')}</dt>
                <dd>
                  {onBehalfOf.name}
                  {onBehalfOf.managerName ? (
                    <span className="meta">
                      {' '}
                      {t('· su jefe es', '· their manager is')} {onBehalfOf.managerName}
                    </span>
                  ) : null}
                </dd>
              </div>
            ) : null}
          </dl>

          <h2 className="ficha__title">{t('Justificación', 'Justification')}</h2>
          <p className="pending__body">{request.justification}</p>

          <h2 className="ficha__title">{t('Bitácora de aprobación', 'Approval log')}</h2>
          {approvals.length === 0 ? (
            <p className="meta">
              {t(
                'Nadie ha decidido todavía. La bitácora se llena cuando el primer nivel responde.',
                'No one has decided yet. The log fills in when the first level responds.',
              )}
            </p>
          ) : (
            <ol className="trail">
              {approvals.map((approval) => (
                <li key={`${approval.round}-${approval.level}`} className="trail__item">
                  <div className="trail__head">
                    <span className="mono">
                      {t('Ronda', 'Round')} {approval.round} · {t('nivel', 'level')} {approval.level}
                    </span>
                    <span className={approval.decision === 'approved' ? 'trail__decision trail__decision--yes' : 'trail__decision trail__decision--no'}>
                      {approval.decision === 'approved' ? t('Aprobó', 'Approved') : t('Rechazó', 'Rejected')}
                    </span>
                  </div>
                  <p>
                    {approval.actorName ?? t('Sistema', 'System')}{' '}
                    <span className="meta">· {roleLabel(approval.roleAtDecision)}</span>
                  </p>
                  {approval.reason ? <p className="pending__body">{approval.reason}</p> : null}
                  <p className="mono meta">{instant(approval.decidedAt)}</p>
                </li>
              ))}
            </ol>
          )}
        </div>

        <aside className="ficha" aria-label={t('Estado de la solicitud', 'Request status')}>
          <h2>{t('Estado', 'Status')}</h2>
          <p>{requestState(request.status)}</p>

          <h3 className="ficha__title">{t('Folio', 'Reference')}</h3>
          <p className="mono">{folio(request.id)}</p>

          <h3 className="ficha__title">{t('Solicitante', 'Requester')}</h3>
          <p>{requesterName ?? '—'}</p>

          <h3 className="ficha__title">{t('Siguiente paso', 'Next step')}</h3>
          {waiting ? (
            <p>
              {t('Espera a', 'Awaiting')} {waiting.name}{' '}
              <span className="meta">
                {t('· nivel', '· level')} {waiting.level}
              </span>
            </p>
          ) : request.status === 'pending_approval' ? (
            <p className="meta">
              {t('Esperando la decisión del nivel que sigue.', 'Waiting for the decision of the next level.')}
            </p>
          ) : detail.vacancyId ? (
            <>
              <p>
                {t(
                  'La solicitud ya es una vacante: ahí se publica, se pausa y se cierra.',
                  'The request is already a vacancy: it is published, paused and closed there.',
                )}
              </p>
              <Link className="button button--primary" to={`/vacantes/${detail.vacancyId}`}>
                <span className="button__label">{t('Ver vacante', 'View vacancy')}</span>
              </Link>
            </>
          ) : request.status === 'approved' ? (
            <>
              <p>{t('Convierte la solicitud en vacante para publicarla.', 'Turn the request into a vacancy to publish it.')}</p>
              <Button loading={converting} onClick={() => void convert()}>
                {t('Convertir en vacante', 'Convert to vacancy')}
              </Button>
            </>
          ) : (
            <p className="meta">
              {t('La solicitud no espera ninguna decisión.', 'The request is not awaiting any decision.')}
            </p>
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
