import { useEffect, useMemo, useState } from 'react'
import { Link } from 'react-router'
import { ApiFailure } from '../../api/client'
import { listActivePositions, listTemplates, type JobTemplate, type PositionOption } from '../../api/catalogs'
import { listEmployees, type Employee } from '../../api/employees'
import { createRequest, cancelRequestSchedule, listRequests, submitRequest, type CreateRequest, type RequestListItem, type RequestView } from '../../api/requests'
import { currentToken, signedInProfile } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { Field } from '../../components/Field'
import { dateTime, folio, money, requestKind } from '../../i18n/labels'

type Kind = 'new' | 'replacement' | 'temporary' | 'extension' | 'termination'

interface Draft {
  step: number
  kind: Kind
  positionId: string
  templateId: string
  replacesEmployeeId: string
  headcount: string
  onBehalfOfEmployeeId: string
  budgetMonthly: string
  fundingSource: string
  targetStartDate: string
  temporaryEndDate: string
  extendsRequestId: string
  terminatesEmployeeId: string
  terminationDate: string
  terminationKind: 'voluntary' | 'involuntary'
  justification: string
}

const EMPTY: Draft = {
  step: 1,
  kind: 'new',
  positionId: '',
  templateId: '',
  replacesEmployeeId: '',
  headcount: '1',
  onBehalfOfEmployeeId: '',
  budgetMonthly: '',
  fundingSource: '',
  targetStartDate: '',
  temporaryEndDate: '',
  extendsRequestId: '',
  terminatesEmployeeId: '',
  terminationDate: '',
  terminationKind: 'voluntary',
  justification: '',
}

const steps = [
  { number: 1, label: 'Tipo y plantilla' },
  { number: 2, label: 'Personas' },
  { number: 3, label: 'Dinero' },
  { number: 4, label: 'Justificación' },
]

/**
 * The draft belongs to the person, not to the browser: a shared machine would otherwise open the
 * next recruiter's half-written request. sessionStorage keeps it for this tab, so closing the tab
 * is a decision to start over and navigating away is not.
 */
function draftKey(): string {
  return `cantera.request-draft.${signedInProfile()?.id ?? 'anon'}`
}

function readDraft(): Draft | null {
  const stored = sessionStorage.getItem(draftKey())
  if (!stored) {
    return null
  }

  try {
    return { ...EMPTY, ...(JSON.parse(stored) as Partial<Draft>) }
  } catch {
    return null
  }
}

function positionLabel(position: PositionOption | undefined): string {
  return position ? `${position.code} · ${position.title}` : ''
}

function dateLabel(value: string | null): string {
  if (!value) {
    return '—'
  }

  const parsed = new Date(`${value}T00:00:00`)
  return Number.isNaN(parsed.getTime())
    ? value
    : new Intl.DateTimeFormat('es-MX', { day: '2-digit', month: 'short', year: 'numeric' }).format(parsed)
}

/**
 * UI.md section 4, `New request`. Four steps, a draft that survives walking away, and a replacement
 * whose position and exit date are read off the person who left instead of typed again: two fields
 * that could disagree with the record are two fields that will.
 */
export function RequestWizard() {
  const [draft, setDraft] = useState<Draft>(EMPTY)
  const [positions, setPositions] = useState<PositionOption[]>([])
  const [templates, setTemplates] = useState<JobTemplate[]>([])
  const [departed, setDeparted] = useState<Employee[]>([])
  const [colleagues, setColleagues] = useState<Employee[]>([])
  const [openRequests, setOpenRequests] = useState<RequestListItem[]>([])
  const [loading, setLoading] = useState(true)
  const [restored, setRestored] = useState(false)
  const [saving, setSaving] = useState(false)
  const [failure, setFailure] = useState<ApiFailure | null>(null)
  const [stepError, setStepError] = useState<string | null>(null)
  const [created, setCreated] = useState<RequestView | null>(null)
  const [submitted, setSubmitted] = useState(false)
  const [scheduled, setScheduled] = useState(false)
  const [sendMode, setSendMode] = useState<'now' | 'date' | 'endOfDay'>('now')
  const [sendDate, setSendDate] = useState('')
  const [sendTime, setSendTime] = useState('09:00')

  useEffect(() => {
    let alive = true

    Promise.all([
      listActivePositions(currentToken()),
      listTemplates(currentToken()),
      listEmployees(currentToken(), 'terminated'),
      listEmployees(currentToken(), 'active'),
      listRequests(currentToken(), false),
    ])
      .then(([available, allTemplates, left, active, requestRows]) => {
        if (!alive) {
          return
        }

        setPositions(available)
        setTemplates(allTemplates.filter((template) => template.active))
        setDeparted(left)
        setColleagues(active)
        setOpenRequests(requestRows)

        const saved = readDraft()
        if (saved) {
          setDraft(saved)
          setRestored(true)
        } else {
          setDraft(EMPTY)
        }

        setLoading(false)
      })
      .catch((error) => {
        if (!alive) {
          return
        }

        setFailure(error instanceof ApiFailure ? error : null)
        setLoading(false)
      })

    return () => {
      alive = false
    }
  }, [])

  const employee = useMemo(
    () => departed.find((candidate) => candidate.id === draft.replacesEmployeeId),
    [departed, draft.replacesEmployeeId],
  )

  const leaving = useMemo(
    () => colleagues.find((candidate) => candidate.id === draft.terminatesEmployeeId),
    [colleagues, draft.terminatesEmployeeId],
  )

  const extended = useMemo(
    () => openRequests.find((row) => row.request.id === draft.extendsRequestId)?.request ?? null,
    [openRequests, draft.extendsRequestId],
  )

  const possibleExtensions = useMemo(
    () => openRequests.filter((row) => row.request.kind === 'temporary' && row.request.status === 'approved'),
    [openRequests],
  )

  const chosenPosition = useMemo(() => {
    switch (draft.kind) {
      case 'new':
      case 'temporary':
        return positions.find((candidate) => candidate.id === draft.positionId)
      case 'replacement':
        return positions.find((candidate) => candidate.id === employee?.positionId)
      case 'termination':
        return positions.find((candidate) => candidate.id === leaving?.positionId)
      default:
        return positions.find((candidate) => candidate.id === extended?.positionId)
    }
  }, [positions, draft.kind, draft.positionId, employee, leaving, extended])

  // A template is tied to a chair, so the list follows the chair the request is about.
  const availableTemplates = useMemo(() => {
    const positionId = chosenPosition?.id
    return positionId ? templates.filter((template) => template.positionId === positionId) : []
  }, [templates, chosenPosition])

  const chosenTemplate = availableTemplates.find((template) => template.id === draft.templateId)

  function update(patch: Partial<Draft>) {
    setDraft((current) => {
      const next = { ...current, ...patch }

      // Choosing another kind drops what belonged to the previous one, so a replacement employee
      // never travels into a termination or a template into an extension.
      if (patch.kind !== undefined) {
        next.templateId = ''
        next.positionId = ''
        next.replacesEmployeeId = ''
        next.extendsRequestId = ''
        next.terminatesEmployeeId = ''
        next.temporaryEndDate = ''
        next.terminationDate = ''
        next.terminationKind = 'voluntary'
      }

      sessionStorage.setItem(draftKey(), JSON.stringify(next))
      return next
    })

    setStepError(null)
  }

  function goTo(step: number) {
    if (step > draft.step) {
      const refusal = validate(draft.step, draft, availableTemplates, extended)
      if (refusal) {
        setStepError(refusal)
        return
      }
    }

    update({ step })
  }

  function reset() {
    sessionStorage.removeItem(draftKey())
    setCreated(null)
    setSubmitted(false)
    setScheduled(false)
    setSendMode('now')
    setSendDate('')
    setSendTime('09:00')
    setRestored(false)
    setStepError(null)
    setDraft(EMPTY)
  }

  async function send() {
    const refusal = validate(4, draft, availableTemplates, extended)
    if (refusal) {
      setStepError(refusal)
      return
    }

    setSaving(true)
    setFailure(null)

    try {
      const saved = await createRequest(currentToken(), payload(draft, extended))
      sessionStorage.removeItem(draftKey())
      setCreated(saved)
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
      }
    } finally {
      setSaving(false)
    }
  }

  async function submit(forceNow = false) {
    if (!created) {
      return
    }

    let sendAt: string | undefined

    if (!forceNow && sendMode === 'endOfDay') {
      const end = new Date()
      end.setHours(18, 0, 0, 0)

      if (end.getTime() <= Date.now()) {
        end.setDate(end.getDate() + 1)
      }

      sendAt = end.toISOString()
    } else if (!forceNow && sendMode === 'date') {
      if (!sendDate) {
        setStepError('Elige la fecha en que se enviará la solicitud.')
        return
      }

      sendAt = new Date(`${sendDate}T${sendTime || '09:00'}:00`).toISOString()
    }

    setSaving(true)
    setFailure(null)
    setStepError(null)

    try {
      const updated = await submitRequest(currentToken(), created.id, sendAt)
      setCreated(updated)
      setSubmitted(updated.status === 'pending_approval')
      setScheduled(Boolean(updated.scheduledAt))
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
      }
    } finally {
      setSaving(false)
    }
  }

  async function cancelSchedule() {
    if (!created) {
      return
    }

    setSaving(true)
    setFailure(null)

    try {
      const updated = await cancelRequestSchedule(currentToken(), created.id)
      setCreated(updated)
      setScheduled(false)
      setSubmitted(false)
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
      }
    } finally {
      setSaving(false)
    }
  }

  if (loading) {
    return (
      <article className="page" aria-busy="true">
        <span className="skeleton skeleton--title" />
        <span className="skeleton skeleton--field" />
        <span className="skeleton skeleton--field" />
        <span className="skeleton skeleton--button" />
      </article>
    )
  }

  if (created) {
    return (
      <article className="page">
        <header className="page__head">
          <div>
            <h1>{scheduled ? 'Solicitud programada' : submitted ? 'Solicitud enviada' : 'Solicitud creada'}</h1>
            <p className="meta">
              {scheduled && created.scheduledAt
                ? `Se enviará el ${dateTime(created.scheduledAt)}. Puedes cancelar la programación antes de esa fecha.`
                : submitted
                  ? 'Quedó pendiente de aprobación. La bandeja de quien debe decidir ya la tiene.'
                  : 'Quedó en borrador. Enviarla la pone en la bandeja de aprobación.'}
            </p>
          </div>
        </header>

        <dl className="summary">
          <div>
            <dt>Tipo</dt>
            <dd>{requestKind(created.kind)}</dd>
          </div>
          <div>
            <dt>Puesto</dt>
            <dd>{positionLabel(chosenPosition)}</dd>
          </div>
          {created.kind === 'new' || created.kind === 'replacement' || created.kind === 'temporary' ? (
            <div>
              <dt>Personas</dt>
              <dd className="mono">{created.headcount}</dd>
            </div>
          ) : null}
          <div>
            <dt>Presupuesto mensual</dt>
            <dd className="mono">{money(created.budgetMonthly)}</dd>
          </div>
          <div>
            <dt>Estado</dt>
            <dd className="mono">{created.status}</dd>
          </div>
          <div>
            <dt>Folio</dt>
            <dd className="mono">{folio(created.id)}</dd>
          </div>
        </dl>

        {!submitted ? (
          <fieldset className="choice">
            <legend className="field__label">Envío</legend>
            <div className="choice__options">
              {[
                { value: 'now', label: 'Enviar ahora', help: 'La bandeja recibe la solicitud en este momento.' },
                { value: 'date', label: 'Elegir fecha y hora', help: 'Se envía en la fecha que elijas.' },
                { value: 'endOfDay', label: 'Al final del día', help: 'A las 18:00 de hoy; si ya pasó, mañana.' },
              ].map((option) => (
                <label
                  key={option.value}
                  className={`choice__option${sendMode === option.value ? ' choice__option--chosen' : ''}`}
                >
                  <input
                    type="radio"
                    name="envio"
                    value={option.value}
                    checked={sendMode === option.value}
                    onChange={() => setSendMode(option.value as 'now' | 'date' | 'endOfDay')}
                  />
                  <span>{option.label}</span>
                  <span className="meta">{option.help}</span>
                </label>
              ))}
            </div>

            {sendMode === 'date' ? (
              <div className="inline-fields">
                <div className="field">
                  <label className="field__label" htmlFor="envio-fecha">
                    Fecha de envío
                  </label>
                  <input
                    id="envio-fecha"
                    className="field__input"
                    type="date"
                    value={sendDate}
                    onChange={(event) => setSendDate(event.target.value)}
                  />
                </div>
                <div className="field">
                  <label className="field__label" htmlFor="envio-hora">
                    Hora de envío
                  </label>
                  <input
                    id="envio-hora"
                    className="field__input"
                    type="time"
                    value={sendTime}
                    onChange={(event) => setSendTime(event.target.value)}
                  />
                </div>
              </div>
            ) : null}
          </fieldset>
        ) : null}

        {stepError ? (
          <p className="field__error" role="alert">
            {stepError}
          </p>
        ) : null}

        {failure ? <ErrorNotice failure={failure} message="No se pudo enviar la solicitud." /> : null}

        <div className="actions">
          {!submitted && !scheduled ? (
            <Button loading={saving} onClick={() => void submit()}>
              {sendMode === 'now' ? 'Enviar a aprobación' : 'Programar envío'}
            </Button>
          ) : null}
          {scheduled ? (
            <>
              <Button loading={saving} onClick={() => void submit(true)}>
                Enviar ahora
              </Button>
              <Button variant="quiet" loading={saving} onClick={() => void cancelSchedule()}>
                Cancelar programación
              </Button>
            </>
          ) : null}
          <Button variant="quiet" onClick={reset}>
            Empezar otra
          </Button>
        </div>
      </article>
    )
  }

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>Nueva solicitud</h1>
          <p className="meta">
            Cuatro pasos. El borrador se guarda en esta pestaña, así que puedes salir y volver sin
            perderlo.
          </p>
        </div>
      </header>

      <ol className="steps" aria-label="Pasos de la solicitud">
        {steps.map((step) => (
          <li
            key={step.number}
            className={`steps__item${draft.step === step.number ? ' steps__item--current' : ''}${draft.step > step.number ? ' steps__item--done' : ''}`}
            aria-current={draft.step === step.number ? 'step' : undefined}
          >
            <span className="steps__number mono">{String(step.number).padStart(2, '0')}</span>
            <span>{step.label}</span>
          </li>
        ))}
      </ol>

      {restored ? <p className="note">Se restauró el borrador que quedó de tu última visita.</p> : null}

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'NOT_IN_REPORTING_CHAIN'
              ? 'Solo puedes pedir a favor de alguien que dependa de ti, directa o indirectamente.'
              : failure.code === 'REPLACEMENT_EMPLOYEE_REQUIRED'
                ? 'Un reemplazo necesita a la persona que salió.'
                : 'No se pudo crear la solicitud.'
          }
        />
      ) : null}

      <form
        className="form"
        onSubmit={(event) => {
          event.preventDefault()
          if (draft.step < 4) {
            goTo(draft.step + 1)
          } else {
            void send()
          }
        }}
      >
        {draft.step === 1 ? (
          <>
            <fieldset className="choice">
              <legend className="field__label">¿Qué se pide?</legend>
              <div className="choice__options">
                {([
                  { value: 'new', label: 'Plaza nueva', help: 'Un puesto que todavía no existe o no está ocupado.' },
                  { value: 'replacement', label: 'Reemplazo', help: 'Alguien que salió y deja su puesto vacante.' },
                  { value: 'temporary', label: 'Temporal', help: 'Una plaza con fecha de inicio y de fin.' },
                  { value: 'extension', label: 'Extensión', help: 'Prolonga un temporal aprobado.' },
                  { value: 'termination', label: 'Baja', help: 'Termina la relación de una persona del personal.' },
                ] as const).map((option) => (
                  <label key={option.value} className={`choice__option${draft.kind === option.value ? ' choice__option--chosen' : ''}`}>
                    <input
                      type="radio"
                      name="tipo"
                      value={option.value}
                      checked={draft.kind === option.value}
                      onChange={() => update({ kind: option.value })}
                    />
                    <span>{option.label}</span>
                    <span className="meta">{option.help}</span>
                  </label>
                ))}
              </div>
            </fieldset>

            {draft.kind === 'new' || draft.kind === 'temporary' ? (
              <div className="field">
                <label className="field__label" htmlFor="puesto">
                  Puesto
                </label>
                <select
                  id="puesto"
                  className="field__input"
                  value={draft.positionId}
                  onChange={(event) => update({ positionId: event.target.value, templateId: '' })}
                  required
                >
                  <option value="">Elige un puesto</option>
                  {positions.map((position) => (
                    <option key={position.id} value={position.id}>
                      {position.code} · {position.title}
                    </option>
                  ))}
                </select>
              </div>
            ) : null}

            {draft.kind === 'replacement' ? (
              <>
                <div className="field">
                  <label className="field__label" htmlFor="salio">
                    Persona que salió
                  </label>
                  <select
                    id="salio"
                    className="field__input"
                    value={draft.replacesEmployeeId}
                    onChange={(event) => update({ replacesEmployeeId: event.target.value, templateId: '' })}
                    required
                  >
                    <option value="">Elige a la persona</option>
                    {departed.map((person) => (
                      <option key={person.id} value={person.id}>
                        {person.employeeNumber} · {person.fullName}
                      </option>
                    ))}
                  </select>
                  {departed.length === 0 ? (
                    <p className="field__error">
                      No hay bajas registradas. Un reemplazo necesita a alguien que haya salido.
                    </p>
                  ) : null}
                </div>

                {employee ? (
                  <dl className="summary summary--inline">
                    <div>
                      <dt>Puesto heredado</dt>
                      <dd>{positionLabel(chosenPosition)}</dd>
                    </div>
                    <div>
                      <dt>Fecha de salida</dt>
                      <dd className="mono">{dateLabel(employee.terminationDate)}</dd>
                    </div>
                  </dl>
                ) : null}
              </>
            ) : null}

            {draft.kind === 'extension' ? (
              <>
                <div className="field">
                  <label className="field__label" htmlFor="extiende">
                    Temporal aprobado que se prolonga
                  </label>
                  <select
                    id="extiende"
                    className="field__input"
                    value={draft.extendsRequestId}
                    onChange={(event) => update({ extendsRequestId: event.target.value })}
                    required
                  >
                    <option value="">Elige la solicitud temporal</option>
                    {possibleExtensions.map((row) => (
                      <option key={row.request.id} value={row.request.id}>
                        {folio(row.request.id)} · hasta {dateLabel(row.request.temporaryEndDate)}
                      </option>
                    ))}
                  </select>
                  {possibleExtensions.length === 0 ? (
                    <p className="field__error">
                      No hay solicitudes temporales aprobadas. Aprueba una antes de prolongarla.
                    </p>
                  ) : null}
                </div>

                <div className="field">
                  <label className="field__label" htmlFor="nuevo-fin">
                    Nueva fecha de fin
                  </label>
                  <input
                    id="nuevo-fin"
                    className="field__input"
                    type="date"
                    value={draft.temporaryEndDate}
                    onChange={(event) => update({ temporaryEndDate: event.target.value })}
                  />
                </div>
              </>
            ) : null}

            {draft.kind === 'termination' ? (
              <>
                <div className="field">
                  <label className="field__label" htmlFor="baja-persona">
                    Persona que sale
                  </label>
                  <select
                    id="baja-persona"
                    className="field__input"
                    value={draft.terminatesEmployeeId}
                    onChange={(event) => update({ terminatesEmployeeId: event.target.value })}
                    required
                  >
                    <option value="">Elige a la persona activa</option>
                    {colleagues.map((person) => (
                      <option key={person.id} value={person.id}>
                        {person.employeeNumber} · {person.fullName}
                      </option>
                    ))}
                  </select>
                </div>

                <div className="field">
                  <label className="field__label" htmlFor="baja-fecha">
                    Fecha efectiva de la baja
                  </label>
                  <input
                    id="baja-fecha"
                    className="field__input"
                    type="date"
                    value={draft.terminationDate}
                    onChange={(event) => update({ terminationDate: event.target.value })}
                  />
                </div>

                <div className="field">
                  <label className="field__label" htmlFor="baja-tipo">
                    Tipo de baja
                  </label>
                  <select
                    id="baja-tipo"
                    className="field__input"
                    value={draft.terminationKind}
                    onChange={(event) =>
                      update({ terminationKind: event.target.value as 'voluntary' | 'involuntary' })
                    }
                  >
                    <option value="voluntary">Voluntaria</option>
                    <option value="involuntary">Involuntaria</option>
                  </select>
                </div>
              </>
            ) : null}

            {draft.kind === 'new' || draft.kind === 'replacement' || draft.kind === 'temporary' ? (
              <div className="field">
                <label className="field__label" htmlFor="plantilla">
                  Plantilla del puesto
                </label>
                <select
                  id="plantilla"
                  className="field__input"
                  value={draft.templateId}
                  onChange={(event) => update({ templateId: event.target.value })}
                  required
                  disabled={availableTemplates.length === 0}
                >
                  <option value="">{availableTemplates.length === 0 ? 'Sin plantillas activas para este puesto' : 'Elige una plantilla'}</option>
                  {availableTemplates.map((template) => (
                    <option key={template.id} value={template.id}>
                      {template.name} · versión {template.version}
                    </option>
                  ))}
                </select>
                {availableTemplates.length === 0 ? (
                  <p className="meta">
                    Un puesto sin plantilla no se puede publicar.{' '}
                    <Link className="link" to="/catalogos/plantillas/nueva">
                      Crea una en Plantillas
                    </Link>
                    .
                  </p>
                ) : null}
              </div>
            ) : null}

            {draft.kind === 'temporary' ? (
              <div className="inline-fields">
                <div className="field">
                  <label className="field__label" htmlFor="temporal-inicio">
                    Primer día
                  </label>
                  <input
                    id="temporal-inicio"
                    className="field__input"
                    type="date"
                    value={draft.targetStartDate}
                    onChange={(event) => update({ targetStartDate: event.target.value })}
                  />
                </div>
                <div className="field">
                  <label className="field__label" htmlFor="temporal-fin">
                    Último día
                  </label>
                  <input
                    id="temporal-fin"
                    className="field__input"
                    type="date"
                    value={draft.temporaryEndDate}
                    onChange={(event) => update({ temporaryEndDate: event.target.value })}
                  />
                </div>
              </div>
            ) : null}
          </>
        ) : null}

        {draft.step === 2 ? (
          <>
            {draft.kind === 'new' || draft.kind === 'replacement' || draft.kind === 'temporary' ? (
              <>
                <Field
                  label="¿Cuántas personas?"
                  type="text"
                  value={draft.headcount}
                  onChange={(headcount) => update({ headcount: headcount.replace(/\D/g, '') })}
                  autoComplete="off"
                />
                <p className="meta">Entre 1 y 50. El presupuesto del paso siguiente es el total mensual.</p>
              </>
            ) : (
              <p className="note">
                {draft.kind === 'extension'
                  ? 'La extensión prolonga una plaza temporal, así que no pide personas.'
                  : 'La baja se refiere a una persona del personal.'}
              </p>
            )}

            {draft.kind !== 'termination' ? (
              <div className="field">
                <label className="field__label" htmlFor="favor">
                  ¿A favor de alguien? (opcional)
                </label>
                <select
                  id="favor"
                  className="field__input"
                  value={draft.onBehalfOfEmployeeId}
                  onChange={(event) => update({ onBehalfOfEmployeeId: event.target.value })}
                >
                  <option value="">No, la solicitud es mía o de mi área</option>
                  {colleagues
                    .filter((person) => person.id !== draft.replacesEmployeeId)
                    .map((person) => (
                      <option key={person.id} value={person.id}>
                        {person.employeeNumber} · {person.fullName}
                      </option>
                    ))}
                </select>
                <p className="meta">
                  Solo puedes pedir a favor de alguien que dependa de ti, directa o indirectamente.
                </p>
              </div>
            ) : null}
          </>
        ) : null}

        {draft.step === 3 ? (
          <>
            <Field
              label="Presupuesto mensual"
              type="text"
              value={draft.budgetMonthly}
              onChange={(budgetMonthly) => update({ budgetMonthly: budgetMonthly.replace(/[^\d.]/g, '') })}
              autoComplete="off"
            />
            <Field
              label="Fuente de fondeo"
              type="text"
              value={draft.fundingSource}
              onChange={(fundingSource) => update({ fundingSource })}
              autoComplete="off"
            />

            {draft.kind === 'new' ? (
              <div className="field">
                <label className="field__label" htmlFor="inicio">
                  Fecha objetivo de inicio (opcional)
                </label>
                <input
                  id="inicio"
                  type="date"
                  className="field__input"
                  value={draft.targetStartDate}
                  onChange={(event) => update({ targetStartDate: event.target.value })}
                />
              </div>
            ) : (
              <p className="note">
                {draft.kind === 'replacement'
                  ? 'La fecha de inicio de un reemplazo es la fecha de salida de la persona: se hereda y no se captura aquí.'
                  : draft.kind === 'temporary'
                    ? 'La vigencia del temporal se capturó en el primer paso.'
                    : draft.kind === 'extension'
                      ? 'La extensión empieza el día siguiente al fin del temporal que prolonga.'
                      : 'La fecha efectiva de la baja se capturó en el primer paso.'}
              </p>
            )}
          </>
        ) : null}

        {draft.step === 4 ? (
          <>
            <div className="field">
              <label className="field__label" htmlFor="justificacion">
                Justificación
              </label>
              <textarea
                id="justificacion"
                className="field__input field__textarea"
                rows={6}
                value={draft.justification}
                onChange={(event) => update({ justification: event.target.value })}
                required
              />
              <p className="meta">
                {draft.justification.trim().length} caracteres; el mínimo es 40. «Necesitamos gente» no
                es una razón que dirección pueda aprobar.
              </p>
            </div>

            <dl className="summary">
              <div>
                <dt>Tipo</dt>
                <dd>{requestKind(draft.kind)}</dd>
              </div>
              <div>
                <dt>Puesto</dt>
                <dd>{positionLabel(chosenPosition)}</dd>
              </div>
              <div>
                <dt>Plantilla</dt>
                <dd>{chosenTemplate ? `${chosenTemplate.name} · versión ${chosenTemplate.version}` : '—'}</dd>
              </div>
              {draft.kind === 'new' || draft.kind === 'replacement' || draft.kind === 'temporary' ? (
                <div>
                  <dt>Personas</dt>
                  <dd className="mono">{draft.headcount || '1'}</dd>
                </div>
              ) : null}
              <div>
                <dt>Presupuesto mensual</dt>
                <dd className="mono">{money(draft.budgetMonthly || '0')}</dd>
              </div>
              <div>
                <dt>Fondeo</dt>
                <dd>{draft.fundingSource || '—'}</dd>
              </div>
              {draft.kind === 'temporary' ? (
                <div>
                  <dt>Vigencia</dt>
                  <dd className="mono">
                    {draft.targetStartDate || '—'} — {draft.temporaryEndDate || '—'}
                  </dd>
                </div>
              ) : null}
              {draft.kind === 'extension' ? (
                <div>
                  <dt>Temporal que prolonga</dt>
                  <dd>
                    {extended ? folio(extended.id) : '—'} · hasta {draft.temporaryEndDate || '—'}
                  </dd>
                </div>
              ) : null}
              {draft.kind === 'termination' ? (
                <>
                  <div>
                    <dt>Persona que sale</dt>
                    <dd>{leaving ? `${leaving.employeeNumber} · ${leaving.fullName}` : '—'}</dd>
                  </div>
                  <div>
                    <dt>Fecha efectiva</dt>
                    <dd className="mono">{draft.terminationDate || '—'}</dd>
                  </div>
                  <div>
                    <dt>Tipo de baja</dt>
                    <dd>{draft.terminationKind === 'voluntary' ? 'Voluntaria' : 'Involuntaria'}</dd>
                  </div>
                </>
              ) : null}
            </dl>
          </>
        ) : null}

        {stepError ? (
          <p className="field__error" role="alert">
            {stepError}
          </p>
        ) : null}

        <div className="actions">
          {draft.step > 1 ? (
            <Button variant="quiet" onClick={() => update({ step: draft.step - 1 })}>
              Atrás
            </Button>
          ) : null}

          {draft.step < 4 ? (
            <Button onClick={() => goTo(draft.step + 1)}>Continuar</Button>
          ) : (
            <Button type="submit" loading={saving}>
              Crear solicitud
            </Button>
          )}
        </div>
      </form>
    </article>
  )
}

/** What each step refuses before it lets the person move on. The API checks the same rules again. */
function validate(
  step: number,
  draft: Draft,
  templates: JobTemplate[],
  extended: RequestView | null,
): string | null {
  if (step === 1) {
    switch (draft.kind) {
      case 'new':
      case 'temporary':
        if (!draft.positionId) {
          return 'Elige el puesto que se abre.'
        }
        break

      case 'replacement':
        if (!draft.replacesEmployeeId) {
          return 'Un reemplazo necesita a la persona que salió.'
        }
        break

      case 'extension':
        if (!draft.extendsRequestId) {
          return 'Elige el temporal aprobado que se prolonga.'
        }

        if (!draft.temporaryEndDate) {
          return 'Escribe la nueva fecha de fin de la extensión.'
        }

        if (extended?.temporaryEndDate && draft.temporaryEndDate <= extended.temporaryEndDate) {
          return 'La extensión tiene que terminar después del temporal que prolonga.'
        }

        return null

      default:
        if (!draft.terminatesEmployeeId) {
          return 'Elige a la persona que sale.'
        }

        if (!draft.terminationDate) {
          return 'Escribe la fecha efectiva de la baja.'
        }

        return null
    }

    if (templates.length === 0) {
      return 'Este puesto no tiene plantilla activa; sin plantilla no se puede publicar.'
    }

    if (!draft.templateId) {
      return 'Elige la plantilla con la que se describirá el puesto.'
    }

    if (draft.kind === 'temporary') {
      if (!draft.targetStartDate || !draft.temporaryEndDate) {
        return 'Un temporal necesita su primer y su último día.'
      }

      if (draft.temporaryEndDate <= draft.targetStartDate) {
        return 'El último día del temporal tiene que ser posterior al primero.'
      }
    }
  }

  if (step === 2 && draft.kind !== 'extension' && draft.kind !== 'termination') {
    const headcount = Number.parseInt(draft.headcount, 10)
    if (!Number.isFinite(headcount) || headcount < 1 || headcount > 50) {
      return 'La solicitud pide entre 1 y 50 personas.'
    }
  }

  if (step === 3) {
    const budget = Number.parseFloat(draft.budgetMonthly)
    if (!Number.isFinite(budget) || budget <= 0) {
      return 'El presupuesto mensual tiene que ser mayor que cero.'
    }

    if (!draft.fundingSource.trim()) {
      return 'Falta la fuente de fondeo: de dónde sale el dinero.'
    }
  }

  if (step === 4 && draft.justification.trim().length < 40) {
    return 'La justificación necesita al menos 40 caracteres.'
  }

  return null
}

function payload(draft: Draft, extended: RequestView | null): CreateRequest {
  const shared = {
    kind: draft.kind,
    templateId: draft.templateId,
    headcount: Number.parseInt(draft.headcount, 10) || 1,
    justification: draft.justification,
    budgetMonthly: draft.budgetMonthly,
    fundingSource: draft.fundingSource,
    onBehalfOfEmployeeId: draft.onBehalfOfEmployeeId || undefined,
  }

  switch (draft.kind) {
    case 'replacement':
      return { ...shared, replacesEmployeeId: draft.replacesEmployeeId }

    case 'temporary':
      return {
        ...shared,
        positionId: draft.positionId,
        targetStartDate: draft.targetStartDate,
        temporaryEndDate: draft.temporaryEndDate,
      }

    case 'extension':
      return {
        ...shared,
        templateId: extended?.templateId ?? '',
        extendsRequestId: draft.extendsRequestId,
        temporaryEndDate: draft.temporaryEndDate,
      }

    case 'termination':
      return {
        ...shared,
        templateId: '00000000-0000-0000-0000-000000000000',
        terminatesEmployeeId: draft.terminatesEmployeeId,
        terminationDate: draft.terminationDate,
        terminationKind: draft.terminationKind,
      }

    default:
      return {
        ...shared,
        positionId: draft.positionId,
        targetStartDate: draft.targetStartDate || undefined,
      }
  }
}
