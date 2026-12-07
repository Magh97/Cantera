import { useEffect, useState } from 'react'
import { Link, useParams } from 'react-router'
import { ApiFailure } from '../../api/client'
import {
  cancelSigning,
  getChecklist,
  listSigningAppointments,
  readContract,
  registerContract,
  rescheduleSigning,
  scheduleSigning,
  uploadDocument,
  verifyContract,
  type ContractVerification,
  type ContractView,
  type DocumentChecklist,
  type DocumentChecklistItem,
  type SigningAppointment,
} from '../../api/contracts'
import { listContractTemplates, type ContractTemplate } from '../../api/contractTemplates'
import { currentToken, signedInProfile } from '../../api/session'
import { getVacancy, type VacancyDetail } from '../../api/vacancies'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import {
  contractTypeLabel,
  dateOnly,
  dateTime,
  folio,
  vacancyState,
} from '../../i18n/labels'

/**
 * T-097, CTR-01 to CTR-07. The contract screen is the checklist first: the template decides which
 * documents are owed, the register button stays disabled while one is missing and says which, and
 * registration closes the vacancy when the last chair is taken. The hash check proves the stored
 * file is still the one that was signed.
 */
export function ContractScreen() {
  const { id, applicationId } = useParams()
  const canManage =
    signedInProfile()?.roles.some((role) => role === 'recruiter' || role === 'administrator') ?? false

  const [vacancy, setVacancy] = useState<VacancyDetail | null>(null)
  const [checklist, setChecklist] = useState<DocumentChecklist | null>(null)
  const [contract, setContract] = useState<ContractView | null>(null)
  const [verification, setVerification] = useState<ContractVerification | null>(null)
  const [loading, setLoading] = useState(Boolean(id && applicationId))
  const [failure, setFailure] = useState<ApiFailure | null>(null)

  const [uploadingId, setUploadingId] = useState<string | null>(null)
  const [registering, setRegistering] = useState(false)
  const [verifying, setVerifying] = useState(false)

  const [file, setFile] = useState<File | null>(null)
  const [signatureDate, setSignatureDate] = useState('')
  const [signerName, setSignerName] = useState('')
  const [contractType, setContractType] = useState('permanent')
  const [startDate, setStartDate] = useState('')
  const [templates, setTemplates] = useState<ContractTemplate[]>([])
  const [templateId, setTemplateId] = useState('')
  const [endDate, setEndDate] = useState('')

  // V2-072. The signing appointment is scheduled from this screen, before the documents.
  const [appointments, setAppointments] = useState<SigningAppointment[]>([])
  const [signingDate, setSigningDate] = useState(isoDay(new Date(Date.now() + 3 * 86400000)))
  const [signingTime, setSigningTime] = useState('10:00')
  const [signingMode, setSigningMode] = useState('in_person')
  const [signingPlace, setSigningPlace] = useState('')
  const [signingReason, setSigningReason] = useState('')
  const [rescheduling, setRescheduling] = useState(false)
  const [cancelling, setCancelling] = useState(false)
  const [signingBusy, setSigningBusy] = useState(false)

  useEffect(() => {
    let alive = true

    if (!id || !applicationId) {
      return
    }

    Promise.all([
      getVacancy(currentToken(), id),
      getChecklist(currentToken(), applicationId),
      listSigningAppointments(currentToken(), applicationId),
      listContractTemplates(currentToken()),
    ])
      .then(async ([loadedVacancy, loadedChecklist, loadedAppointments, loadedTemplates]) => {
        if (!alive) {
          return
        }

        setVacancy(loadedVacancy)
        setChecklist(loadedChecklist)
        setAppointments(loadedAppointments)
        setTemplates(loadedTemplates.filter((template) => template.active))

        // T-098: the checklist names the contract when one was registered, so a reload reopens
        // the record instead of offering the registration form again.
        if (loadedChecklist.contractId) {
          const loadedContract = await readContract(currentToken(), loadedChecklist.contractId)
          if (alive) {
            setContract(loadedContract)
          }
        }

        if (alive) {
          setLoading(false)
        }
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
  }, [id, applicationId])

  const missing = checklist?.missingRequired ?? []
  const complete = checklist?.complete === true
  const hasSigning = appointments.some((appointment) => appointment.status === 'scheduled')
  const typeTemplates = templates.filter((template) => template.contractType === contractType)
  const templateNeeded = typeTemplates.length > 0 && templateId === ''
  const endNeeded = contractType === 'temporary' && endDate === ''
  const canRegister =
    canManage &&
    complete &&
    hasSigning &&
    !templateNeeded &&
    !endNeeded &&
    file !== null &&
    signatureDate !== '' &&
    signerName.trim() !== '' &&
    startDate !== ''

  const items = checklist
    ? [...checklist.items].sort((left, right) => Number(right.required) - Number(left.required))
    : []

  async function upload(item: DocumentChecklistItem, chosen: File, input: HTMLInputElement) {
    if (!applicationId) {
      return
    }

    setUploadingId(item.documentTypeId)
    setFailure(null)

    try {
      await uploadDocument(currentToken(), applicationId, item.documentTypeId, chosen)
      setChecklist(await getChecklist(currentToken(), applicationId))
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
      }
    } finally {
      setUploadingId(null)
      input.value = ''
    }
  }

  async function register() {
    if (!applicationId || !file) {
      return
    }

    setRegistering(true)
    setFailure(null)

    try {
      const registered = await registerContract(currentToken(), applicationId, {
        file,
        signatureDate,
        signerName,
        contractType,
        startDate,
        templateId: templateId || null,
        endDate: endDate || null,
      })
      setContract(registered)
      setChecklist(await getChecklist(currentToken(), applicationId))
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
      }
    } finally {
      setRegistering(false)
    }
  }

  async function verify() {
    if (!contract) {
      return
    }

    setVerifying(true)
    setFailure(null)
    setVerification(null)

    try {
      setVerification(await verifyContract(currentToken(), contract.id))
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
      }
    } finally {
      setVerifying(false)
    }
  }

  const signing = appointments.find((appointment) => appointment.status === 'scheduled')

  function signingAt(): string {
    return new Date(`${signingDate}T${signingTime || '10:00'}:00`).toISOString()
  }

  function reasonMissing(): boolean {
    if (signingReason.trim().length < 10) {
      setFailure(
        new ApiFailure({
          code: 'VALIDATION_FAILED',
          message: 'El cambio necesita un motivo de al menos 10 caracteres.',
          correlationId: '',
        }),
      )
      return true
    }

    return false
  }

  async function refreshAppointments() {
    if (applicationId) {
      setAppointments(await listSigningAppointments(currentToken(), applicationId))
    }
  }

  async function schedule() {
    if (!applicationId) {
      return
    }

    setSigningBusy(true)
    setFailure(null)

    try {
      await scheduleSigning(currentToken(), applicationId, {
        scheduledAt: signingAt(),
        durationMin: 30,
        mode: signingMode,
        place: signingPlace.trim() || null,
      })
      await refreshAppointments()
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    } finally {
      setSigningBusy(false)
    }
  }

  async function reschedule() {
    if (!signing || reasonMissing()) {
      return
    }

    setSigningBusy(true)
    setFailure(null)

    try {
      await rescheduleSigning(currentToken(), signing.id, {
        scheduledAt: signingAt(),
        durationMin: signing.durationMin,
        mode: signingMode,
        place: signingPlace.trim() || null,
        reason: signingReason.trim(),
      })
      setRescheduling(false)
      setSigningReason('')
      await refreshAppointments()
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    } finally {
      setSigningBusy(false)
    }
  }

  async function cancel() {
    if (!signing || reasonMissing()) {
      return
    }

    setSigningBusy(true)
    setFailure(null)

    try {
      await cancelSigning(currentToken(), signing.id, signingReason.trim())
      setCancelling(false)
      setSigningReason('')
      await refreshAppointments()
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    } finally {
      setSigningBusy(false)
    }
  }

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>{vacancy ? `Contrato — ${vacancy.vacancy.snapshot.positionTitle}` : 'Contrato'}</h1>
          <p className="meta">
            {applicationId ? `Postulación ${folio(applicationId)}. ` : ''}
            La plantilla de la vacante decide qué documentos se deben; sin ellos el registro no se
            habilita.
          </p>
        </div>
        <div className="row-actions">
          {id ? (
            <Link className="link" to={`/vacantes/${id}/finalistas`}>
              Volver a finalistas
            </Link>
          ) : null}
          {id && applicationId ? (
            <Link className="link" to={`/vacantes/${id}/postulaciones/${applicationId}/oferta`}>
              Ver la oferta
            </Link>
          ) : null}
        </div>
      </header>

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'CONTRACT_TAMPERED'
              ? 'El archivo cambió después de firmarse. Llama a soporte con el identificador de correlación antes de continuar.'
              : failure.code === 'HIRING_DOCUMENTS_MISSING'
                ? failure.message
                : failure.code === 'CONFLICT'
                  ? 'Esta postulación ya tiene un contrato registrado.'
                  : failure.code === 'VALIDATION_FAILED'
                    ? failure.message
                    : 'No se pudo guardar el contrato.'
          }
        />
      ) : null}

      {loading ? (
        <div className="sheet-loading" aria-busy="true">
          <span className="skeleton skeleton--field" />
          <span className="skeleton skeleton--field" />
        </div>
      ) : null}

      {!loading && !canManage ? (
        <div className="empty">
          <p>Solo un reclutador o un administrador registra contratos.</p>
        </div>
      ) : null}

      {!loading && canManage && !contract ? (
        <section className="panel" aria-labelledby="signing-title">
          <h2 id="signing-title">Cita de firma</h2>

          {signing ? (
            <>
              <p>
                <span className="chip chip--open">Agendada</span>{' '}
                <strong className="mono">{dateTime(signing.scheduledAt)}</strong>
                {signing.place ? <span className="meta"> · {signing.place}</span> : null}
              </p>
              <p className="meta">Modalidad {signingModeLabel(signing.mode)}.</p>

              {rescheduling ? (
                <>
                  <div className="inline-fields">
                    <div className="field">
                      <label className="field__label" htmlFor="signing-date">
                        Nueva fecha
                      </label>
                      <input
                        id="signing-date"
                        className="field__input"
                        type="date"
                        value={signingDate}
                        onChange={(event) => setSigningDate(event.target.value)}
                      />
                    </div>
                    <div className="field">
                      <label className="field__label" htmlFor="signing-time">
                        Hora
                      </label>
                      <input
                        id="signing-time"
                        className="field__input"
                        type="time"
                        value={signingTime}
                        onChange={(event) => setSigningTime(event.target.value)}
                      />
                    </div>
                    <div className="field">
                      <label className="field__label" htmlFor="signing-place">
                        Lugar o enlace
                      </label>
                      <input
                        id="signing-place"
                        className="field__input"
                        value={signingPlace}
                        onChange={(event) => setSigningPlace(event.target.value)}
                      />
                    </div>
                  </div>
                  <div className="field">
                    <label className="field__label" htmlFor="signing-reason">
                      Motivo del cambio
                    </label>
                    <textarea
                      id="signing-reason"
                      className="field__input field__textarea"
                      rows={3}
                      value={signingReason}
                      onChange={(event) => setSigningReason(event.target.value)}
                    />
                  </div>
                  <div className="row-actions">
                    <Button loading={signingBusy} onClick={() => void reschedule()}>
                      Guardar nueva fecha
                    </Button>
                    <Button variant="quiet" onClick={() => setRescheduling(false)}>
                      Cancelar
                    </Button>
                  </div>
                </>
              ) : cancelling ? (
                <div className="field">
                  <label className="field__label" htmlFor="signing-reason-cancel">
                    Motivo de la cancelación
                  </label>
                  <textarea
                    id="signing-reason-cancel"
                    className="field__input field__textarea"
                    rows={3}
                    value={signingReason}
                    onChange={(event) => setSigningReason(event.target.value)}
                  />
                  <div className="row-actions">
                    <Button loading={signingBusy} onClick={() => void cancel()}>
                      Confirmar cancelación
                    </Button>
                    <Button variant="quiet" onClick={() => setCancelling(false)}>
                      Volver
                    </Button>
                  </div>
                </div>
              ) : (
                <div className="row-actions">
                  <Button
                    variant="quiet"
                    onClick={() => {
                      setRescheduling(true)
                      setSigningDate(isoDay(new Date(signing.scheduledAt)))
                      setSigningTime(isoTime(new Date(signing.scheduledAt)))
                      setSigningMode(signing.mode)
                      setSigningPlace(signing.place ?? '')
                      setSigningReason('')
                    }}
                  >
                    Reagendar
                  </Button>
                  <Button
                    variant="quiet"
                    onClick={() => {
                      setCancelling(true)
                      setSigningReason('')
                    }}
                  >
                    Cancelar cita
                  </Button>
                </div>
              )}
            </>
          ) : (
            <>
              <p className="meta">
                El contrato se registra desde una cita de firma. Agenda la cita antes de cargar los
                documentos.
              </p>
              <div className="inline-fields">
                <div className="field">
                  <label className="field__label" htmlFor="signing-date-new">
                    Fecha
                  </label>
                  <input
                    id="signing-date-new"
                    className="field__input"
                    type="date"
                    value={signingDate}
                    onChange={(event) => setSigningDate(event.target.value)}
                  />
                </div>
                <div className="field">
                  <label className="field__label" htmlFor="signing-time-new">
                    Hora
                  </label>
                  <input
                    id="signing-time-new"
                    className="field__input"
                    type="time"
                    value={signingTime}
                    onChange={(event) => setSigningTime(event.target.value)}
                  />
                </div>
                <div className="field">
                  <label className="field__label" htmlFor="signing-mode">
                    Modalidad
                  </label>
                  <select
                    id="signing-mode"
                    className="field__input"
                    value={signingMode}
                    onChange={(event) => setSigningMode(event.target.value)}
                  >
                    <option value="in_person">Presencial</option>
                    <option value="video">Videollamada</option>
                    <option value="phone">Teléfono</option>
                  </select>
                </div>
                <div className="field">
                  <label className="field__label" htmlFor="signing-place-new">
                    Lugar o enlace
                  </label>
                  <input
                    id="signing-place-new"
                    className="field__input"
                    value={signingPlace}
                    onChange={(event) => setSigningPlace(event.target.value)}
                  />
                </div>
              </div>
              <div className="row-actions">
                <Button loading={signingBusy} onClick={() => void schedule()}>
                  Agendar cita
                </Button>
              </div>
            </>
          )}

          {appointments.filter((appointment) => appointment.status !== 'scheduled').length > 0 ? (
            <>
              <h3>Historial</h3>
              <ul className="portal__sections">
                {appointments
                  .filter((appointment) => appointment.status !== 'scheduled')
                  .map((appointment) => (
                    <li className="portal__section" key={appointment.id}>
                      <div>
                        <p className="mono">{dateTime(appointment.scheduledAt)}</p>
                        <p className="meta">{appointment.reason ?? 'Sin motivo registrado.'}</p>
                      </div>
                      <span className="tag">{signingState(appointment.status)}</span>
                    </li>
                  ))}
              </ul>
            </>
          ) : null}
        </section>
      ) : null}

      {!loading && canManage && checklist ? (
        <section className="panel" aria-labelledby="contract-checklist">
          <h2 id="contract-checklist">Documentos de contratación</h2>

          {complete ? (
            <p className="meta">Los documentos obligatorios están completos.</p>
          ) : (
            <p className="notice__message">
              Faltan obligatorios: {missing.join(', ')}. El registro está deshabilitado hasta que se
              carguen.
            </p>
          )}

          <table className="table">
            <caption className="visually-hidden">Documentos que la plantilla pide</caption>
            <thead>
              <tr>
                <th scope="col">Documento</th>
                <th scope="col">Tipo</th>
                <th scope="col">Estado</th>
                <th scope="col">Cargar</th>
              </tr>
            </thead>
            <tbody>
              {items.map((item) => (
                <tr key={item.documentTypeId}>
                  <td>{item.name}</td>
                  <td>
                    {item.required ? (
                      <span className="chip">Obligatorio</span>
                    ) : (
                      <span className="meta">Opcional</span>
                    )}
                  </td>
                  <td>
                    {item.present ? (
                      <span>
                        {item.fileName} <span className="mono">v{item.version}</span>
                      </span>
                    ) : (
                      <span className="meta">Falta</span>
                    )}
                  </td>
                  <td>
                    <input
                      type="file"
                      aria-label={`Subir ${item.name}`}
                      disabled={uploadingId !== null}
                      onChange={(event) => {
                        const chosen = event.target.files?.[0]
                        if (chosen) {
                          void upload(item, chosen, event.target)
                        }
                      }}
                    />
                    {uploadingId === item.documentTypeId ? (
                      <span className="meta" aria-busy="true">
                        Subiendo…
                      </span>
                    ) : null}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </section>
      ) : null}

      {!loading && canManage && checklist && !contract ? (
        <section className="panel" aria-labelledby="contract-register">
          <h2 id="contract-register">Registrar el contrato firmado</h2>

          {!complete ? (
            <p className="notice__message">
              El botón está deshabilitado. Faltan documentos obligatorios: {missing.join(', ')}.
            </p>
          ) : null}

          {!hasSigning ? (
            <p className="notice__message">
              El botón está deshabilitado. Agenda la cita de firma para registrar el contrato.
            </p>
          ) : null}

          <div className="field">
            <label className="field__label" htmlFor="contract-file">
              Archivo del contrato
            </label>
            <input
              id="contract-file"
              type="file"
              onChange={(event) => setFile(event.target.files?.[0] ?? null)}
            />
            {file ? <p className="meta">{file.name}</p> : null}
          </div>

          <div className="inline-fields">
            <div className="field">
              <label className="field__label" htmlFor="contract-signature">
                Fecha de firma
              </label>
              <input
                id="contract-signature"
                className="field__input"
                type="date"
                value={signatureDate}
                onChange={(event) => setSignatureDate(event.target.value)}
              />
            </div>

            <div className="field">
              <label className="field__label" htmlFor="contract-start">
                Fecha de inicio
              </label>
              <input
                id="contract-start"
                className="field__input"
                type="date"
                value={startDate}
                onChange={(event) => setStartDate(event.target.value)}
              />
            </div>

            <div className="field">
              <label className="field__label" htmlFor="contract-type">
                Tipo de contrato
              </label>
              <select
                id="contract-type"
                className="field__input"
                value={contractType}
                onChange={(event) => setContractType(event.target.value)}
              >
                <option value="permanent">Permanente</option>
                <option value="temporary">Temporal</option>
                <option value="internship">Prácticas</option>
                <option value="other">Otro</option>
              </select>
            </div>
          </div>

          <div className="inline-fields">
            {typeTemplates.length > 0 ? (
              <div className="field">
                <label className="field__label" htmlFor="contract-template">
                  Plantilla de contrato
                </label>
                <select
                  id="contract-template"
                  className="field__input"
                  value={templateId}
                  onChange={(event) => setTemplateId(event.target.value)}
                >
                  <option value="">Elige una plantilla</option>
                  {typeTemplates.map((template) => (
                    <option key={template.id} value={template.id}>
                      {template.name}
                    </option>
                  ))}
                </select>
              </div>
            ) : null}

            {contractType === 'temporary' ? (
              <div className="field">
                <label className="field__label" htmlFor="contract-end">
                  Fecha de término
                </label>
                <input
                  id="contract-end"
                  className="field__input"
                  type="date"
                  value={endDate}
                  onChange={(event) => setEndDate(event.target.value)}
                />
              </div>
            ) : null}
          </div>

          <div className="field">
            <label className="field__label" htmlFor="contract-signer">
              Firmante
            </label>
            <input
              id="contract-signer"
              className="field__input"
              type="text"
              value={signerName}
              onChange={(event) => setSignerName(event.target.value)}
            />
          </div>

          <p className="meta">El contrato no puede empezar antes de firmarse.</p>

          <div className="form__actions">
            <Button loading={registering} disabled={!canRegister} onClick={() => void register()}>
              Registrar el contrato
            </Button>
          </div>
        </section>
      ) : null}

      {!loading && contract ? (
        <section className="panel" aria-labelledby="contract-registered">
          <h2 id="contract-registered">Contrato registrado</h2>

          <dl className="facts">
            <div className="facts__row">
              <dt>Firma</dt>
              <dd>{dateOnly(contract.signatureDate)}</dd>
            </div>
            <div className="facts__row">
              <dt>Inicio</dt>
              <dd>{dateOnly(contract.startDate)}</dd>
            </div>
            <div className="facts__row">
              <dt>Firmante</dt>
              <dd>{contract.signerName}</dd>
            </div>
            <div className="facts__row">
              <dt>Tipo</dt>
              <dd>{contractTypeLabel(contract.contractType)}</dd>
            </div>
            <div className="facts__row">
              <dt>Registrado</dt>
              <dd>{dateTime(contract.registeredAt)}</dd>
            </div>
            <div className="facts__row">
              <dt>Hash</dt>
              <dd className="mono">{contract.contentHash}</dd>
            </div>
            <div className="facts__row">
              <dt>Vacante</dt>
              <dd>
                {vacancyState(contract.vacancyStatus)} · {contract.filledCount} de{' '}
                {contract.filledCount + contract.openings} plazas
              </dd>
            </div>
            {contract.requestFilled ? (
              <div className="facts__row">
                <dt>Solicitud</dt>
                <dd>Cubierta</dd>
              </div>
            ) : null}
          </dl>

          <div className="form__actions">
            <Button variant="quiet" loading={verifying} onClick={() => void verify()}>
              Verificar el hash
            </Button>
            {id ? (
              <Link className="link" to={`/vacantes/${id}`}>
                Ver la vacante
              </Link>
            ) : null}
          </div>

          {verification?.matches ? (
            <p className="meta">
              El archivo coincide con el hash registrado. <span className="mono">{verification.computedHash}</span>
            </p>
          ) : null}
        </section>
      ) : null}

      {!loading && canManage && contract && complete ? (
        <p className="meta">La vacante se cierra cuando se ocupa la última plaza.</p>
      ) : null}
    </article>
  )
}

function isoDay(value: Date): string {
  const month = String(value.getMonth() + 1).padStart(2, '0')
  const day = String(value.getDate()).padStart(2, '0')
  return `${value.getFullYear()}-${month}-${day}`
}

function isoTime(value: Date): string {
  return `${String(value.getHours()).padStart(2, '0')}:${String(value.getMinutes()).padStart(2, '0')}`
}

function signingModeLabel(mode: SigningAppointment['mode']): string {
  return mode === 'in_person' ? 'presencial' : mode === 'phone' ? 'teléfono' : 'videollamada'
}

function signingState(status: SigningAppointment['status']): string {
  return status === 'completed' ? 'Firmada' : status === 'cancelled' ? 'Cancelada' : 'Reagendada'
}
