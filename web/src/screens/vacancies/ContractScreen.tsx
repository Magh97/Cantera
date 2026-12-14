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
import { Table } from '../../components/Table'
import { t } from '../../i18n/language'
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
  // ISO dates compare as strings: YYYY-MM-DD sorts chronologically.
  const datesValid = signatureDate === '' || startDate === '' || startDate >= signatureDate
  const canRegister =
    canManage &&
    complete &&
    hasSigning &&
    !templateNeeded &&
    !endNeeded &&
    datesValid &&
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
          message: t(
            'El cambio necesita un motivo de al menos 10 caracteres.',
            'The change needs a reason of at least 10 characters.',
          ),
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
          <h1>
            {vacancy
              ? t(
                  `Contrato — ${vacancy.vacancy.snapshot.positionTitle}`,
                  `Contract — ${vacancy.vacancy.snapshot.positionTitle}`,
                )
              : t('Contrato', 'Contract')}
          </h1>
          <p className="meta">
            {contract?.candidateName
              ? `${contract.candidateName}. `
              : applicationId
                ? t(`Prospecto ${folio(applicationId)}. `, `Prospect ${folio(applicationId)}. `)
                : ''}
            {t(
              'La plantilla de la vacante decide qué documentos se deben; sin ellos el registro no se habilita.',
              'The vacancy template decides which documents are required; without them registration is not enabled.',
            )}
          </p>
        </div>
        <div className="row-actions">
          {id ? (
            <Link className="link" to={`/vacantes/${id}/finalistas`}>
              {t('Volver a finalistas', 'Back to finalists')}
            </Link>
          ) : null}
          {id && applicationId ? (
            <Link className="link" to={`/vacantes/${id}/postulaciones/${applicationId}/oferta`}>
              {t('Ver la oferta', 'View the offer')}
            </Link>
          ) : null}
        </div>
      </header>

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'CONTRACT_TAMPERED'
              ? t(
                  'El archivo cambió después de firmarse. Llama a soporte con el identificador de correlación antes de continuar.',
                  'The file changed after signing. Call support with the correlation identifier before continuing.',
                )
              : failure.code === 'HIRING_DOCUMENTS_MISSING'
                ? failure.message
                : failure.code === 'CONFLICT'
                  ? t(
                      'Este prospecto ya tiene un contrato registrado.',
                      'This prospect already has a registered contract.',
                    )
                  : failure.code === 'VALIDATION_FAILED'
                    ? failure.message
                    : t('No se pudo guardar el contrato.', 'The contract could not be saved.')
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
          <p>
            {t(
              'Solo un reclutador o un administrador registra contratos.',
              'Only a recruiter or an administrator registers contracts.',
            )}
          </p>
        </div>
      ) : null}

      {!loading && canManage && !contract ? (
        <section className="panel" aria-labelledby="signing-title">
          <h2 id="signing-title">{t('Cita de firma', 'Signing appointment')}</h2>

          {signing ? (
            <>
              <p>
                <span className="chip chip--open">{t('Agendada', 'Scheduled')}</span>{' '}
                <strong className="mono">{dateTime(signing.scheduledAt)}</strong>
                {signing.place ? <span className="meta"> · {signing.place}</span> : null}
              </p>
              <p className="meta">
                {t('Modalidad', 'Mode:')} {signingModeLabel(signing.mode)}.
              </p>

              {rescheduling ? (
                <>
                  <div className="inline-fields">
                    <div className="field">
                      <label className="field__label" htmlFor="signing-date">
                        {t('Nueva fecha', 'New date')}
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
                        {t('Hora', 'Time')}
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
                        {t('Lugar o enlace', 'Place or link')}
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
                      {t('Motivo del cambio', 'Change reason')}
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
                      {t('Guardar nueva fecha', 'Save new date')}
                    </Button>
                    <Button variant="quiet" onClick={() => setRescheduling(false)}>
                      {t('Cancelar', 'Cancel')}
                    </Button>
                  </div>
                </>
              ) : cancelling ? (
                <div className="field">
                  <label className="field__label" htmlFor="signing-reason-cancel">
                    {t('Motivo de la cancelación', 'Cancellation reason')}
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
                      {t('Confirmar cancelación', 'Confirm cancellation')}
                    </Button>
                    <Button variant="quiet" onClick={() => setCancelling(false)}>
                      {t('Volver', 'Back')}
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
                    {t('Reagendar', 'Reschedule')}
                  </Button>
                  <Button
                    variant="quiet"
                    onClick={() => {
                      setCancelling(true)
                      setSigningReason('')
                    }}
                  >
                    {t('Cancelar cita', 'Cancel appointment')}
                  </Button>
                </div>
              )}
            </>
          ) : (
            <>
              <p className="meta">
                {t(
                  'El contrato se registra desde una cita de firma. Agenda la cita antes de cargar los documentos.',
                  'The contract is registered from a signing appointment. Schedule the appointment before uploading the documents.',
                )}
              </p>
              <div className="inline-fields">
                <div className="field">
                  <label className="field__label" htmlFor="signing-date-new">
                    {t('Fecha', 'Date')}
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
                    {t('Hora', 'Time')}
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
                    {t('Modalidad', 'Mode')}
                  </label>
                  <select
                    id="signing-mode"
                    className="field__input"
                    value={signingMode}
                    onChange={(event) => setSigningMode(event.target.value)}
                  >
                    <option value="in_person">{t('Presencial', 'In person')}</option>
                    <option value="video">{t('Videollamada', 'Video call')}</option>
                    <option value="phone">{t('Teléfono', 'Phone')}</option>
                  </select>
                </div>
                <div className="field">
                  <label className="field__label" htmlFor="signing-place-new">
                    {t('Lugar o enlace', 'Place or link')}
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
                  {t('Agendar cita', 'Schedule appointment')}
                </Button>
              </div>
            </>
          )}

          {appointments.filter((appointment) => appointment.status !== 'scheduled').length > 0 ? (
            <>
              <h3>{t('Historial', 'History')}</h3>
              <ul className="portal__sections">
                {appointments
                  .filter((appointment) => appointment.status !== 'scheduled')
                  .map((appointment) => (
                    <li className="portal__section" key={appointment.id}>
                      <div>
                        <p className="mono">{dateTime(appointment.scheduledAt)}</p>
                        <p className="meta">
                          {appointment.reason ?? t('Sin motivo registrado.', 'No reason recorded.')}
                        </p>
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
          <h2 id="contract-checklist">{t('Documentos de contratación', 'Hiring documents')}</h2>

          {complete ? (
            <p className="meta">
              {t(
                'Los documentos obligatorios están completos.',
                'The required documents are complete.',
              )}
            </p>
          ) : (
            <p className="notice__message">
              {t('Faltan obligatorios:', 'Missing required documents:')} {missing.join(', ')}.{' '}
              {t(
                'El registro está deshabilitado hasta que se carguen.',
                'Registration is disabled until they are uploaded.',
              )}
            </p>
          )}

          <Table>
            <caption className="visually-hidden">
              {t('Documentos que la plantilla pide', 'Documents the template requires')}
            </caption>
            <thead>
              <tr>
                <th scope="col">{t('Documento', 'Document')}</th>
                <th scope="col">{t('Tipo', 'Type')}</th>
                <th scope="col">{t('Estado', 'Status')}</th>
                <th scope="col">{t('Cargar', 'Upload')}</th>
              </tr>
            </thead>
            <tbody>
              {items.map((item) => (
                <tr key={item.documentTypeId}>
                  <td>{item.name}</td>
                  <td>
                    {item.required ? (
                      <span className="chip">{t('Obligatorio', 'Required')}</span>
                    ) : (
                      <span className="meta">{t('Opcional', 'Optional')}</span>
                    )}
                  </td>
                  <td>
                    {item.present ? (
                      <span>
                        {item.fileName} <span className="mono">v{item.version}</span>
                      </span>
                    ) : (
                      <span className="meta">{t('Falta', 'Missing')}</span>
                    )}
                  </td>
                  <td>
                    <input
                      type="file"
                      aria-label={t(`Subir ${item.name}`, `Upload ${item.name}`)}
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
                        {t('Subiendo…', 'Uploading…')}
                      </span>
                    ) : null}
                  </td>
                </tr>
              ))}
            </tbody>
          </Table>
        </section>
      ) : null}

      {!loading && canManage && checklist && !contract ? (
        <section className="panel" aria-labelledby="contract-register">
          <h2 id="contract-register">
            {t('Registrar el contrato firmado', 'Register the signed contract')}
          </h2>

          {!complete ? (
            <p className="notice__message">
              {t(
                'El botón está deshabilitado. Faltan documentos obligatorios:',
                'The button is disabled. Missing required documents:',
              )}{' '}
              {missing.join(', ')}.
            </p>
          ) : null}

          {!hasSigning ? (
            <p className="notice__message">
              {t(
                'El botón está deshabilitado. Agenda la cita de firma para registrar el contrato.',
                'The button is disabled. Schedule the signing appointment to register the contract.',
              )}
            </p>
          ) : null}

          <div className="field">
            <label className="field__label" htmlFor="contract-file">
              {t('Archivo del contrato', 'Contract file')}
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
                {t('Fecha de firma', 'Signature date')}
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
                {t('Fecha de inicio', 'Start date')}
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
                {t('Tipo de contrato', 'Contract type')}
              </label>
              <select
                id="contract-type"
                className="field__input"
                value={contractType}
                onChange={(event) => setContractType(event.target.value)}
              >
                <option value="permanent">{t('Permanente', 'Permanent')}</option>
                <option value="temporary">{t('Temporal', 'Temporary')}</option>
                <option value="internship">{t('Prácticas', 'Internship')}</option>
                <option value="other">{t('Otro', 'Other')}</option>
              </select>
            </div>
          </div>

          <div className="inline-fields">
            {typeTemplates.length > 0 ? (
              <div className="field">
                <label className="field__label" htmlFor="contract-template">
                  {t('Plantilla de contrato', 'Contract template')}
                </label>
                <select
                  id="contract-template"
                  className="field__input"
                  value={templateId}
                  onChange={(event) => setTemplateId(event.target.value)}
                >
                  <option value="">{t('Elige una plantilla', 'Choose a template')}</option>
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
                  {t('Fecha de término', 'End date')}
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
              {t('Firmante', 'Signer')}
            </label>
            <input
              id="contract-signer"
              className="field__input"
              type="text"
              value={signerName}
              onChange={(event) => setSignerName(event.target.value)}
            />
          </div>

          {datesValid ? (
            <p className="meta">
              {t(
                'La fecha de inicio debe ser igual o posterior a la firma.',
                'The start date must be the same as or later than the signature date.',
              )}
            </p>
          ) : (
            <p className="field__error" role="alert">
              {t(
                'La fecha de inicio no puede ser anterior a la firma.',
                'The start date cannot be earlier than the signature date.',
              )}
            </p>
          )}

          <div className="form__actions">
            <Button loading={registering} disabled={!canRegister} onClick={() => void register()}>
              {t('Registrar el contrato', 'Register the contract')}
            </Button>
          </div>
        </section>
      ) : null}

      {!loading && contract ? (
        <section className="panel" aria-labelledby="contract-registered">
          <h2 id="contract-registered">{t('Contrato registrado', 'Registered contract')}</h2>

          <dl className="facts">
            <div className="facts__row">
              <dt>{t('Firma', 'Signature')}</dt>
              <dd>{dateOnly(contract.signatureDate)}</dd>
            </div>
            <div className="facts__row">
              <dt>{t('Inicio', 'Start')}</dt>
              <dd>{dateOnly(contract.startDate)}</dd>
            </div>
            <div className="facts__row">
              <dt>{t('Firmante', 'Signer')}</dt>
              <dd>{contract.signerName}</dd>
            </div>
            <div className="facts__row">
              <dt>{t('Tipo', 'Type')}</dt>
              <dd>{contractTypeLabel(contract.contractType)}</dd>
            </div>
            <div className="facts__row">
              <dt>{t('Registrado', 'Registered')}</dt>
              <dd>{dateTime(contract.registeredAt)}</dd>
            </div>
            <div className="facts__row">
              <dt>Hash</dt>
              <dd className="mono">{contract.contentHash}</dd>
            </div>
            <div className="facts__row">
              <dt>{t('Vacante', 'Vacancy')}</dt>
              <dd>
                {vacancyState(contract.vacancyStatus)} · {contract.filledCount} {t('de', 'of')}{' '}
                {contract.filledCount + contract.openings} {t('plazas', 'positions')}
              </dd>
            </div>
            {contract.requestFilled ? (
              <div className="facts__row">
                <dt>{t('Solicitud', 'Request')}</dt>
                <dd>{t('Cubierta', 'Filled')}</dd>
              </div>
            ) : null}
          </dl>

          <div className="form__actions">
            <Button variant="quiet" loading={verifying} onClick={() => void verify()}>
              {t('Verificar el hash', 'Verify the hash')}
            </Button>
            {id ? (
              <Link className="link" to={`/vacantes/${id}`}>
                {t('Ver la vacante', 'View the vacancy')}
              </Link>
            ) : null}
          </div>

          {verification?.matches ? (
            <p className="meta">
              {t(
                'El archivo coincide con el hash registrado.',
                'The file matches the registered hash.',
              )}{' '}
              <span className="mono">{verification.computedHash}</span>
            </p>
          ) : null}
        </section>
      ) : null}

      {!loading && canManage && contract && complete ? (
        <p className="meta">
          {t(
            'La vacante se cierra cuando se ocupa la última plaza.',
            'The vacancy closes when the last position is filled.',
          )}
        </p>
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
  return mode === 'in_person'
    ? t('presencial', 'in person')
    : mode === 'phone'
      ? t('teléfono', 'phone')
      : t('videollamada', 'video call')
}

function signingState(status: SigningAppointment['status']): string {
  return status === 'completed'
    ? t('Firmada', 'Signed')
    : status === 'cancelled'
      ? t('Cancelada', 'Cancelled')
      : t('Reagendada', 'Rescheduled')
}
