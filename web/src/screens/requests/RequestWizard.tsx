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
import { dateTime, money, requestKind, requestState } from '../../i18n/labels'
import { t } from '../../i18n/language'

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
  { number: 1, label: t('Tipo y plantilla', 'Type and template') },
  { number: 2, label: t('Personas', 'People') },
  { number: 3, label: t('Dinero', 'Money') },
  { number: 4, label: t('Justificación', 'Justification') },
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
        setStepError(t('Elige la fecha en que se enviará la solicitud.', 'Choose the date the request will be sent.'))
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
            <h1>
              {scheduled
                ? t('Solicitud programada', 'Request scheduled')
                : submitted
                  ? t('Solicitud enviada', 'Request sent')
                  : t('Solicitud creada', 'Request created')}
            </h1>
            <p className="meta">
              {scheduled && created.scheduledAt
                ? t(
                    `Se enviará el ${dateTime(created.scheduledAt)}. Puedes cancelar la programación antes de esa fecha.`,
                    `It will be sent on ${dateTime(created.scheduledAt)}. You can cancel the schedule before that date.`,
                  )
                : submitted
                  ? t(
                      'Quedó pendiente de aprobación. La bandeja de quien debe decidir ya la tiene.',
                      'It is pending approval. The inbox of the person who must decide already has it.',
                    )
                  : t(
                      'Quedó en borrador. Enviarla la pone en la bandeja de aprobación.',
                      'It was saved as a draft. Sending it places it in the approval inbox.',
                    )}
            </p>
          </div>
        </header>

        <dl className="summary">
          <div>
            <dt>{t('Tipo', 'Type')}</dt>
            <dd>{requestKind(created.kind)}</dd>
          </div>
          <div>
            <dt>{t('Puesto', 'Position')}</dt>
            <dd>{positionLabel(chosenPosition)}</dd>
          </div>
          {created.kind === 'new' || created.kind === 'replacement' || created.kind === 'temporary' ? (
            <div>
              <dt>{t('Personas', 'People')}</dt>
              <dd className="mono">{created.headcount}</dd>
            </div>
          ) : null}
          <div>
            <dt>{t('Presupuesto mensual', 'Monthly budget')}</dt>
            <dd className="mono">{money(created.budgetMonthly)}</dd>
          </div>
          <div>
            <dt>{t('Estado', 'Status')}</dt>
            <dd className="mono">{requestState(created.status)}</dd>
          </div>
          <div>
            <dt>{t('Folio', 'Reference')}</dt>
            <dd className="mono">{created.folio}</dd>
          </div>
        </dl>

        {!submitted ? (
          <fieldset className="choice">
            <legend className="field__label">{t('Envío', 'Sending')}</legend>
            <div className="choice__options">
              {[
                {
                  value: 'now',
                  label: t('Enviar ahora', 'Send now'),
                  help: t('La bandeja recibe la solicitud en este momento.', 'The inbox receives the request right now.'),
                },
                {
                  value: 'date',
                  label: t('Elegir fecha y hora', 'Choose date and time'),
                  help: t('Se envía en la fecha que elijas.', 'It is sent on the date you choose.'),
                },
                {
                  value: 'endOfDay',
                  label: t('Al final del día', 'At the end of the day'),
                  help: t('A las 18:00 de hoy; si ya pasó, mañana.', 'At 18:00 today; if that time has passed, tomorrow.'),
                },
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
                    {t('Fecha de envío', 'Send date')}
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
                    {t('Hora de envío', 'Send time')}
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

        {failure ? (
          <ErrorNotice
            failure={failure}
            message={t('No se pudo enviar la solicitud.', 'The request could not be sent.')}
          />
        ) : null}

        <div className="actions">
          {!submitted && !scheduled ? (
            <Button loading={saving} onClick={() => void submit()}>
              {sendMode === 'now'
                ? t('Enviar a aprobación', 'Send for approval')
                : t('Programar envío', 'Schedule send')}
            </Button>
          ) : null}
          {scheduled ? (
            <>
              <Button loading={saving} onClick={() => void submit(true)}>
                {t('Enviar ahora', 'Send now')}
              </Button>
              <Button variant="quiet" loading={saving} onClick={() => void cancelSchedule()}>
                {t('Cancelar programación', 'Cancel schedule')}
              </Button>
            </>
          ) : null}
          <Button variant="quiet" onClick={reset}>
            {t('Empezar otra', 'Start another')}
          </Button>
        </div>
      </article>
    )
  }

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>{t('Nueva solicitud', 'New request')}</h1>
          <p className="meta">
            {t(
              'Cuatro pasos. El borrador se guarda en esta pestaña, así que puedes salir y volver sin perderlo.',
              'Four steps. The draft is saved in this tab, so you can leave and come back without losing it.',
            )}
          </p>
        </div>
      </header>

      <ol className="steps" aria-label={t('Pasos de la solicitud', 'Request steps')}>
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

      {restored ? (
        <p className="note">
          {t(
            'Se restauró el borrador que quedó de tu última visita.',
            'The draft from your last visit was restored.',
          )}
        </p>
      ) : null}

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'NOT_IN_REPORTING_CHAIN'
              ? t(
                  'Solo puedes pedir a favor de alguien que dependa de ti, directa o indirectamente.',
                  'You can only request on behalf of someone who reports to you, directly or indirectly.',
                )
              : failure.code === 'REPLACEMENT_EMPLOYEE_REQUIRED'
                ? t(
                    'Un reemplazo necesita a la persona que salió.',
                    'A replacement needs the person who left.',
                  )
                : t('No se pudo crear la solicitud.', 'The request could not be created.')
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
              <legend className="field__label">{t('¿Qué se pide?', 'What is being requested?')}</legend>
              <div className="choice__options">
                {([
                  {
                    value: 'new',
                    label: t('Plaza nueva', 'New position'),
                    help: t('Un puesto que todavía no existe o no está ocupado.', 'A position that does not exist yet or is not filled.'),
                  },
                  {
                    value: 'replacement',
                    label: t('Reemplazo', 'Replacement'),
                    help: t('Alguien que salió y deja su puesto vacante.', 'Someone who left and leaves their position vacant.'),
                  },
                  {
                    value: 'temporary',
                    label: t('Temporal', 'Temporary'),
                    help: t('Una plaza con fecha de inicio y de fin.', 'A position with a start and end date.'),
                  },
                  {
                    value: 'extension',
                    label: t('Extensión', 'Extension'),
                    help: t('Prolonga un temporal aprobado.', 'Extends an approved temporary position.'),
                  },
                  {
                    value: 'termination',
                    label: t('Baja', 'Termination'),
                    help: t('Termina la relación de una persona del personal.', 'Ends the employment relationship of a staff member.'),
                  },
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
                  {t('Puesto', 'Position')}
                </label>
                <select
                  id="puesto"
                  className="field__input"
                  value={draft.positionId}
                  onChange={(event) => update({ positionId: event.target.value, templateId: '' })}
                  required
                >
                  <option value="">{t('Elige un puesto', 'Choose a position')}</option>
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
                    {t('Persona que salió', 'Person who left')}
                  </label>
                  <select
                    id="salio"
                    className="field__input"
                    value={draft.replacesEmployeeId}
                    onChange={(event) => update({ replacesEmployeeId: event.target.value, templateId: '' })}
                    required
                  >
                    <option value="">{t('Elige a la persona', 'Choose the person')}</option>
                    {departed.map((person) => (
                      <option key={person.id} value={person.id}>
                        {person.employeeNumber} · {person.fullName}
                      </option>
                    ))}
                  </select>
                  {departed.length === 0 ? (
                    <p className="field__error">
                      {t(
                        'No hay bajas registradas. Un reemplazo necesita a alguien que haya salido.',
                        'There are no terminations on record. A replacement needs someone who has left.',
                      )}
                    </p>
                  ) : null}
                </div>

                {employee ? (
                  <dl className="summary summary--inline">
                    <div>
                      <dt>{t('Puesto heredado', 'Inherited position')}</dt>
                      <dd>{positionLabel(chosenPosition)}</dd>
                    </div>
                    <div>
                      <dt>{t('Fecha de salida', 'Exit date')}</dt>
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
                    {t('Temporal aprobado que se prolonga', 'Approved temporary position being extended')}
                  </label>
                  <select
                    id="extiende"
                    className="field__input"
                    value={draft.extendsRequestId}
                    onChange={(event) => update({ extendsRequestId: event.target.value })}
                    required
                  >
                    <option value="">{t('Elige la solicitud temporal', 'Choose the temporary request')}</option>
                    {possibleExtensions.map((row) => (
                      <option key={row.request.id} value={row.request.id}>
                        {row.request.folio} · {t('hasta', 'until')} {dateLabel(row.request.temporaryEndDate)}
                      </option>
                    ))}
                  </select>
                  {possibleExtensions.length === 0 ? (
                    <p className="field__error">
                      {t(
                        'No hay solicitudes temporales aprobadas. Aprueba una antes de prolongarla.',
                        'There are no approved temporary requests. Approve one before extending it.',
                      )}
                    </p>
                  ) : null}
                </div>

                <div className="field">
                  <label className="field__label" htmlFor="nuevo-fin">
                    {t('Nueva fecha de fin', 'New end date')}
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
                    {t('Persona que sale', 'Person leaving')}
                  </label>
                  <select
                    id="baja-persona"
                    className="field__input"
                    value={draft.terminatesEmployeeId}
                    onChange={(event) => update({ terminatesEmployeeId: event.target.value })}
                    required
                  >
                    <option value="">{t('Elige a la persona activa', 'Choose the active person')}</option>
                    {colleagues.map((person) => (
                      <option key={person.id} value={person.id}>
                        {person.employeeNumber} · {person.fullName}
                      </option>
                    ))}
                  </select>
                </div>

                <div className="field">
                  <label className="field__label" htmlFor="baja-fecha">
                    {t('Fecha efectiva de la baja', 'Effective termination date')}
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
                    {t('Tipo de baja', 'Termination type')}
                  </label>
                  <select
                    id="baja-tipo"
                    className="field__input"
                    value={draft.terminationKind}
                    onChange={(event) =>
                      update({ terminationKind: event.target.value as 'voluntary' | 'involuntary' })
                    }
                  >
                    <option value="voluntary">{t('Voluntaria', 'Voluntary')}</option>
                    <option value="involuntary">{t('Involuntaria', 'Involuntary')}</option>
                  </select>
                </div>
              </>
            ) : null}

            {draft.kind === 'new' || draft.kind === 'replacement' || draft.kind === 'temporary' ? (
              <div className="field">
                <label className="field__label" htmlFor="plantilla">
                  {t('Plantilla del puesto', 'Position template')}
                </label>
                <select
                  id="plantilla"
                  className="field__input"
                  value={draft.templateId}
                  onChange={(event) => update({ templateId: event.target.value })}
                  required
                  disabled={availableTemplates.length === 0}
                >
                  <option value="">
                    {availableTemplates.length === 0
                      ? t('Sin plantillas activas para este puesto', 'No active templates for this position')
                      : t('Elige una plantilla', 'Choose a template')}
                  </option>
                  {availableTemplates.map((template) => (
                    <option key={template.id} value={template.id}>
                      {template.name} · {t('versión', 'version')} {template.version}
                    </option>
                  ))}
                </select>
                {availableTemplates.length === 0 ? (
                  <p className="meta">
                    {t(
                      'Un puesto sin plantilla no se puede publicar.',
                      'A position without a template cannot be published.',
                    )}{' '}
                    <Link className="link" to="/catalogos/plantillas/nueva">
                      {t('Crea una en Plantillas', 'Create one in Templates')}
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
                    {t('Primer día', 'First day')}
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
                    {t('Último día', 'Last day')}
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
                  label={t('¿Cuántas personas?', 'How many people?')}
                  type="text"
                  value={draft.headcount}
                  onChange={(headcount) => update({ headcount: headcount.replace(/\D/g, '') })}
                  autoComplete="off"
                />
                <p className="meta">
                  {t(
                    'Entre 1 y 50. El presupuesto del paso siguiente es el total mensual.',
                    'Between 1 and 50. The budget in the next step is the monthly total.',
                  )}
                </p>
              </>
            ) : (
              <p className="note">
                {draft.kind === 'extension'
                  ? t(
                      'La extensión prolonga una plaza temporal, así que no pide personas.',
                      'An extension lengthens a temporary position, so it does not ask for people.',
                    )
                  : t(
                      'La baja se refiere a una persona del personal.',
                      'A termination refers to one staff member.',
                    )}
              </p>
            )}

            {draft.kind !== 'termination' ? (
              <div className="field">
                <label className="field__label" htmlFor="favor">
                  {t('¿A favor de alguien? (opcional)', 'On behalf of someone? (optional)')}
                </label>
                <select
                  id="favor"
                  className="field__input"
                  value={draft.onBehalfOfEmployeeId}
                  onChange={(event) => update({ onBehalfOfEmployeeId: event.target.value })}
                >
                  <option value="">
                    {t('No, la solicitud es mía o de mi área', 'No, the request is mine or my area\'s')}
                  </option>
                  {colleagues
                    .filter((person) => person.id !== draft.replacesEmployeeId)
                    .map((person) => (
                      <option key={person.id} value={person.id}>
                        {person.employeeNumber} · {person.fullName}
                      </option>
                    ))}
                </select>
                <p className="meta">
                  {t(
                    'Solo puedes pedir a favor de alguien que dependa de ti, directa o indirectamente.',
                    'You can only request on behalf of someone who reports to you, directly or indirectly.',
                  )}
                </p>
              </div>
            ) : null}
          </>
        ) : null}

        {draft.step === 3 ? (
          <>
            <Field
              label={t('Presupuesto mensual', 'Monthly budget')}
              type="text"
              value={draft.budgetMonthly}
              onChange={(budgetMonthly) => update({ budgetMonthly: budgetMonthly.replace(/[^\d.]/g, '') })}
              autoComplete="off"
            />
            <Field
              label={t('Fuente de fondeo', 'Funding source')}
              type="text"
              value={draft.fundingSource}
              onChange={(fundingSource) => update({ fundingSource })}
              autoComplete="off"
            />

            {draft.kind === 'new' ? (
              <div className="field">
                <label className="field__label" htmlFor="inicio">
                  {t('Fecha objetivo de inicio (opcional)', 'Target start date (optional)')}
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
                  ? t(
                      'La fecha de inicio de un reemplazo es la fecha de salida de la persona: se hereda y no se captura aquí.',
                      'A replacement starts on the date the person left: it is inherited and not entered here.',
                    )
                  : draft.kind === 'temporary'
                    ? t(
                        'La vigencia del temporal se capturó en el primer paso.',
                        'The temporary period was entered in the first step.',
                      )
                    : draft.kind === 'extension'
                      ? t(
                          'La extensión empieza el día siguiente al fin del temporal que prolonga.',
                          'The extension starts the day after the temporary position it extends ends.',
                        )
                      : t(
                          'La fecha efectiva de la baja se capturó en el primer paso.',
                          'The effective termination date was entered in the first step.',
                        )}
              </p>
            )}
          </>
        ) : null}

        {draft.step === 4 ? (
          <>
            <div className="field">
              <label className="field__label" htmlFor="justificacion">
                {t('Justificación', 'Justification')}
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
                {draft.justification.trim().length}{' '}
                {t(
                  'caracteres; el mínimo es 40. «Necesitamos gente» no es una razón que dirección pueda aprobar.',
                  'characters; the minimum is 40. “We need people” is not a reason leadership can approve.',
                )}
              </p>
            </div>

            <dl className="summary">
              <div>
                <dt>{t('Tipo', 'Type')}</dt>
                <dd>{requestKind(draft.kind)}</dd>
              </div>
              <div>
                <dt>{t('Puesto', 'Position')}</dt>
                <dd>{positionLabel(chosenPosition)}</dd>
              </div>
              <div>
                <dt>{t('Plantilla', 'Template')}</dt>
                <dd>
                  {chosenTemplate
                    ? t(
                        `${chosenTemplate.name} · versión ${chosenTemplate.version}`,
                        `${chosenTemplate.name} · version ${chosenTemplate.version}`,
                      )
                    : '—'}
                </dd>
              </div>
              {draft.kind === 'new' || draft.kind === 'replacement' || draft.kind === 'temporary' ? (
                <div>
                  <dt>{t('Personas', 'People')}</dt>
                  <dd className="mono">{draft.headcount || '1'}</dd>
                </div>
              ) : null}
              <div>
                <dt>{t('Presupuesto mensual', 'Monthly budget')}</dt>
                <dd className="mono">{money(draft.budgetMonthly || '0')}</dd>
              </div>
              <div>
                <dt>{t('Fondeo', 'Funding')}</dt>
                <dd>{draft.fundingSource || '—'}</dd>
              </div>
              {draft.kind === 'temporary' ? (
                <div>
                  <dt>{t('Vigencia', 'Term')}</dt>
                  <dd className="mono">
                    {draft.targetStartDate || '—'} — {draft.temporaryEndDate || '—'}
                  </dd>
                </div>
              ) : null}
              {draft.kind === 'extension' ? (
                <div>
                  <dt>{t('Temporal que prolonga', 'Temporary position extended')}</dt>
                  <dd>
                    {extended ? extended.folio : '-'} · {t('hasta', 'until')}{' '}
                    {draft.temporaryEndDate || '—'}
                  </dd>
                </div>
              ) : null}
              {draft.kind === 'termination' ? (
                <>
                  <div>
                    <dt>{t('Persona que sale', 'Person leaving')}</dt>
                    <dd>{leaving ? `${leaving.employeeNumber} · ${leaving.fullName}` : '—'}</dd>
                  </div>
                  <div>
                    <dt>{t('Fecha efectiva', 'Effective date')}</dt>
                    <dd className="mono">{draft.terminationDate || '—'}</dd>
                  </div>
                  <div>
                    <dt>{t('Tipo de baja', 'Termination type')}</dt>
                    <dd>
                      {draft.terminationKind === 'voluntary'
                        ? t('Voluntaria', 'Voluntary')
                        : t('Involuntaria', 'Involuntary')}
                    </dd>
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
              {t('Atrás', 'Back')}
            </Button>
          ) : null}

          {draft.step < 4 ? (
            <Button onClick={() => goTo(draft.step + 1)}>{t('Continuar', 'Continue')}</Button>
          ) : (
            <Button type="submit" loading={saving}>
              {t('Crear solicitud', 'Create request')}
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
          return t('Elige el puesto que se abre.', 'Choose the position being opened.')
        }
        break

      case 'replacement':
        if (!draft.replacesEmployeeId) {
          return t('Un reemplazo necesita a la persona que salió.', 'A replacement needs the person who left.')
        }
        break

      case 'extension':
        if (!draft.extendsRequestId) {
          return t('Elige el temporal aprobado que se prolonga.', 'Choose the approved temporary position being extended.')
        }

        if (!draft.temporaryEndDate) {
          return t('Escribe la nueva fecha de fin de la extensión.', 'Enter the new end date of the extension.')
        }

        if (extended?.temporaryEndDate && draft.temporaryEndDate <= extended.temporaryEndDate) {
          return t(
            'La extensión tiene que terminar después del temporal que prolonga.',
            'The extension must end after the temporary position it extends.',
          )
        }

        return null

      default:
        if (!draft.terminatesEmployeeId) {
          return t('Elige a la persona que sale.', 'Choose the person leaving.')
        }

        if (!draft.terminationDate) {
          return t('Escribe la fecha efectiva de la baja.', 'Enter the effective termination date.')
        }

        return null
    }

    if (templates.length === 0) {
      return t(
        'Este puesto no tiene plantilla activa; sin plantilla no se puede publicar.',
        'This position has no active template; without a template it cannot be published.',
      )
    }

    if (!draft.templateId) {
      return t(
        'Elige la plantilla con la que se describirá el puesto.',
        'Choose the template that will describe the position.',
      )
    }

    if (draft.kind === 'temporary') {
      if (!draft.targetStartDate || !draft.temporaryEndDate) {
        return t('Un temporal necesita su primer y su último día.', 'A temporary position needs its first and last day.')
      }

      if (draft.temporaryEndDate <= draft.targetStartDate) {
        return t(
          'El último día del temporal tiene que ser posterior al primero.',
          'The last day of the temporary position must be after the first.',
        )
      }
    }
  }

  if (step === 2 && draft.kind !== 'extension' && draft.kind !== 'termination') {
    const headcount = Number.parseInt(draft.headcount, 10)
    if (!Number.isFinite(headcount) || headcount < 1 || headcount > 50) {
      return t('La solicitud pide entre 1 y 50 personas.', 'The request must ask for between 1 and 50 people.')
    }
  }

  if (step === 3) {
    const budget = Number.parseFloat(draft.budgetMonthly)
    if (!Number.isFinite(budget) || budget <= 0) {
      return t('El presupuesto mensual tiene que ser mayor que cero.', 'The monthly budget must be greater than zero.')
    }

    if (!draft.fundingSource.trim()) {
      return t(
        'Falta la fuente de fondeo: de dónde sale el dinero.',
        'The funding source is missing: where the money comes from.',
      )
    }
  }

  if (step === 4 && draft.justification.trim().length < 40) {
    return t('La justificación necesita al menos 40 caracteres.', 'The justification needs at least 40 characters.')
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
