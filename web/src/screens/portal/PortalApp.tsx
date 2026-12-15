import { useEffect, useState, type FormEvent } from 'react'
import { BrowserRouter, Navigate, Route, Routes, useNavigate } from 'react-router'
import { ApiFailure } from '../../api/client'
import {
  clearPortalSession,
  portalContract,
  portalDocuments,
  portalHealth,
  portalPhotoUrl,
  portalRecord,
  portalSignIn,
  portalToken,
  savePortalHealth,
  updatePortalRecord,
  uploadPortalDocument,
  uploadPortalPhoto,
  type PortalChecklist,
  type PortalChecklistItem,
  type PortalContract,
  type PortalHealth,
  type PortalRecord,
} from '../../api/portal'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { Field } from '../../components/Field'
import { contractTypeLabel, dateTime, finalistState, unlockAt } from '../../i18n/labels'
import { t } from '../../i18n/language'
import { PortalHealthSection, type HealthAnswerDraft } from './PortalHealthSection'

/**
 * V2-022 and V2-023. The public portal lives outside the shell: its own routes, its own token and no
 * internal rail. The access sheet asks for the identifier in the link and the CURP; every failure
 * answers the same way, because a screen that says which half was wrong enumerates the other half.
 */
export function PortalApp() {
  return (
    <BrowserRouter>
      <Routes>
        <Route path="/portal" element={<PortalAccess />} />
        <Route path="/portal/expediente" element={<PortalHome />} />
        <Route path="*" element={<Navigate to="/portal" replace />} />
      </Routes>
    </BrowserRouter>
  )
}

function describe(failure: ApiFailure): string {
  switch (failure.code) {
    case 'UNAUTHORIZED':
      return t('El identificador de acceso o la CURP no coinciden.', 'The access identifier or CURP do not match.')
    case 'ACCOUNT_LOCKED':
      return failure.retryAfterSeconds
        ? t(
            `El acceso está bloqueado por demasiados intentos. Se abre a las ${unlockAt(failure.retryAfterSeconds)}.`,
            `Sign-in is locked after too many attempts. It opens at ${unlockAt(failure.retryAfterSeconds)}.`,
          )
        : t(
            'El acceso está bloqueado por demasiados intentos. Intenta de nuevo más tarde.',
            'Sign-in is locked after too many attempts. Try again later.',
          )
    case 'RATE_LIMITED':
      return t(
        'Demasiados intentos seguidos. Espera un minuto y vuelve a intentarlo.',
        'Too many attempts in a row. Wait a minute and try again.',
      )
    case 'NETWORK_UNREACHABLE':
      return t(
        'Sin conexión con el servidor. Revisa que el servicio esté encendido.',
        'No connection to the server. Check that the service is running.',
      )
    case 'VALIDATION_FAILED':
      return t(
        'Revisa los datos marcados: la solicitud no se pudo guardar.',
        'Check the highlighted fields: the request could not be saved.',
      )
    case 'FILE_REJECTED':
      return t(
        'El archivo no es un PDF, DOCX u ODT válido, o pasa de 15 MB.',
        'The file is not a valid PDF, DOCX or ODT, or it exceeds 15 MB.',
      )
    case 'CANDIDATE_BLOCKED':
      return t(
        'Tu expediente está bloqueado para contacto. Habla con Recursos Humanos.',
        'Your record is blocked for contact. Talk to Human Resources.',
      )
    case 'CONFLICT':
      return t(
        'El cuestionario ya fue enviado. Recarga la página para verlo.',
        'The questionnaire was already submitted. Reload the page to view it.',
      )
    default:
      return t('No fue posible completar la operación.', 'The operation could not be completed.')
  }
}

// S-14. New links carry the access id in the fragment, so it never reaches server or proxy logs;
// the query fallback keeps a link issued before the change working.
function accessFromUrl(): string {
  const fromHash = new URLSearchParams(window.location.hash.replace(/^#/, '')).get('acceso')

  if (fromHash !== null) {
    return fromHash
  }

  return new URLSearchParams(window.location.search).get('acceso') ?? ''
}

function PortalAccess() {
  const navigate = useNavigate()
  const [accessId, setAccessId] = useState(() => accessFromUrl())
  const [curp, setCurp] = useState('')
  const [submitting, setSubmitting] = useState(false)
  const [failure, setFailure] = useState<ApiFailure | null>(null)

  useEffect(() => {
    const hash = new URLSearchParams(window.location.hash.replace(/^#/, ''))
    const query = new URLSearchParams(window.location.search)

    if (hash.has('acceso') || query.has('acceso')) {
      window.history.replaceState(window.history.state, '', window.location.pathname)
    }
  }, [])

  useEffect(() => {
    if (portalToken()) {
      navigate('/portal/expediente', { replace: true })
    }
  }, [navigate])

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setSubmitting(true)
    setFailure(null)

    try {
      await portalSignIn(accessId.trim(), curp.trim().toUpperCase())
      navigate('/portal/expediente', { replace: true })
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    } finally {
      setSubmitting(false)
    }
  }

  return (
    <main className="login">
      <section className="login__sheet" aria-labelledby="portal-access-title">
        <header className="login__header">
          <p className="mono login__folio">CANTERA · PORTAL</p>
          <h1 id="portal-access-title">{t('Acceso al portal', 'Portal access')}</h1>
          <p className="meta login__note">
            {t(
              'Usa el identificador que viene en tu enlace y tu CURP. La sesión dura doce horas.',
              'Use the identifier from your link and your CURP. The session lasts twelve hours.',
            )}
          </p>
        </header>

        {failure ? <ErrorNotice failure={failure} message={describe(failure)} /> : null}

        <form className="login__form" onSubmit={submit} noValidate>
          <Field
            label={t('Identificador de acceso', 'Access identifier')}
            type="text"
            value={accessId}
            onChange={setAccessId}
            autoComplete="off"
            disabled={submitting}
          />
          <Field
            label="CURP"
            type="text"
            value={curp}
            onChange={(value) => setCurp(value.toUpperCase())}
            autoComplete="off"
            disabled={submitting}
          />
          <Button type="submit" loading={submitting}>
            {t('Entrar al portal', 'Enter the portal')}
          </Button>
        </form>

        <p className="meta">
          {t(
            'Si el enlace venció, pide uno nuevo a Recursos Humanos. No compartas tu CURP con nadie.',
            'If the link expired, ask Human Resources for a new one. Do not share your CURP with anyone.',
          )}
        </p>
      </section>
    </main>
  )
}

interface PersonalForm {
  curp: string
  nss: string
  birthDate: string
  street: string
  exteriorNumber: string
  interiorNumber: string
  neighborhood: string
  city: string
  state: string
  postalCode: string
  emergencyName: string
  emergencyRelationship: string
  emergencyPhone: string
}

const EmptyForm: PersonalForm = {
  curp: '',
  nss: '',
  birthDate: '',
  street: '',
  exteriorNumber: '',
  interiorNumber: '',
  neighborhood: '',
  city: '',
  state: '',
  postalCode: '',
  emergencyName: '',
  emergencyRelationship: '',
  emergencyPhone: '',
}

function FormOf(record: PortalRecord): PersonalForm {
  return {
    curp: '',
    nss: '',
    birthDate: record.personal.birthDate ?? '',
    street: record.personal.street ?? '',
    exteriorNumber: record.personal.exteriorNumber ?? '',
    interiorNumber: record.personal.interiorNumber ?? '',
    neighborhood: record.personal.neighborhood ?? '',
    city: record.personal.city ?? '',
    state: record.personal.state ?? '',
    postalCode: record.personal.postalCode ?? '',
    emergencyName: record.personal.emergencyName ?? '',
    emergencyRelationship: record.personal.emergencyRelationship ?? '',
    emergencyPhone: record.personal.emergencyPhone ?? '',
  }
}

function documentStatus(item: PortalChecklistItem): string {
  switch (item.status) {
    case 'approved':
      return t('Aprobado', 'Approved')
    case 'pending':
      return t('En revisión', 'Under review')
    case 'rejected':
      return t('Rechazado', 'Rejected')
    default:
      return t('Falta', 'Missing')
  }
}

function HealthDraftOf(health: PortalHealth): Record<string, HealthAnswerDraft> {
  const draft: Record<string, HealthAnswerDraft> = {}

  for (const row of health.questions) {
    draft[row.question.id] = {
      optionId: row.answer?.optionId ?? null,
      textValue: row.answer?.textValue ?? '',
      numberValue: row.answer?.numberValue != null ? String(row.answer.numberValue) : '',
      booleanValue: row.answer?.booleanValue ?? null,
    }
  }

  return draft
}

function PortalHome() {
  const navigate = useNavigate()
  const [record, setRecord] = useState<PortalRecord | null>(null)
  const [checklist, setChecklist] = useState<PortalChecklist | null>(null)
  const [form, setForm] = useState<PersonalForm>(EmptyForm)
  const [photoUrl, setPhotoUrl] = useState<string | null>(null)
  const [failure, setFailure] = useState<ApiFailure | null>(null)
  const [notice, setNotice] = useState<string | null>(null)
  const [saving, setSaving] = useState(false)
  const [photoBusy, setPhotoBusy] = useState(false)
  const [documentBusy, setDocumentBusy] = useState<string | null>(null)
  const [health, setHealth] = useState<PortalHealth | null>(null)
  const [healthAnswers, setHealthAnswers] = useState<Record<string, HealthAnswerDraft>>({})
  const [contract, setContract] = useState<PortalContract | null>(null)
  const [healthBusy, setHealthBusy] = useState(false)

  useEffect(() => {
    if (!portalToken()) {
      navigate('/portal', { replace: true })
      return
    }

    let alive = true

    refresh().catch((error) => {
      if (!alive) {
        return
      }

      if (error instanceof ApiFailure && error.code === 'UNAUTHORIZED') {
        clearPortalSession()
        navigate('/portal', { replace: true })
        return
      }

      setFailure(error instanceof ApiFailure ? error : null)
    })

    return () => {
      alive = false
    }
  }, [navigate])

  useEffect(() => () => {
    if (photoUrl) {
      URL.revokeObjectURL(photoUrl)
    }
  }, [photoUrl])

  async function refresh() {
    const [nextRecord, nextChecklist, nextContract] = await Promise.all([
      portalRecord(),
      portalDocuments(),
      portalContract(),
    ])
    setRecord(nextRecord)
    setChecklist(nextChecklist)
    setContract(nextContract)
    setForm(FormOf(nextRecord))
    setPhotoUrl(await portalPhotoUrl())

    try {
      const nextHealth = await portalHealth()
      setHealth(nextHealth)
      setHealthAnswers(HealthDraftOf(nextHealth))
    } catch (error) {
      // The health section can fail without taking the rest of the record down.
      setHealth(null)
      setFailure(error instanceof ApiFailure ? error : null)
    }
  }

  function set(field: keyof PersonalForm) {
    return (value: string) => setForm((current) => ({ ...current, [field]: value }))
  }

  async function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setSaving(true)
    setFailure(null)
    setNotice(null)

    try {
      await updatePortalRecord({
        ...form,
        curp: form.curp.trim() || undefined,
        nss: form.nss.trim() || undefined,
        interiorNumber: form.interiorNumber.trim() || undefined,
      })
      setNotice(t('Datos guardados.', 'Data saved.'))
      await refresh()
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    } finally {
      setSaving(false)
    }
  }

  async function changePhoto(file: File | null) {
    if (!file) {
      return
    }

    setPhotoBusy(true)
    setFailure(null)
    setNotice(null)

    try {
      await uploadPortalPhoto(file)
      setNotice(t('Foto actualizada.', 'Photo updated.'))
      await refresh()
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    } finally {
      setPhotoBusy(false)
    }
  }

  async function changeDocument(documentTypeId: string, file: File | null) {
    if (!file) {
      return
    }

    setDocumentBusy(documentTypeId)
    setFailure(null)
    setNotice(null)

    try {
      await uploadPortalDocument(documentTypeId, file)
      setNotice(t('Documento enviado; queda en revisión de Recursos Humanos.', 'Document sent; it is pending Human Resources review.'))
      await refresh()
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    } finally {
      setDocumentBusy(null)
    }
  }

  function changeHealthAnswer(questionId: string, patch: Partial<HealthAnswerDraft>) {
    setHealthAnswers((current) => ({
      ...current,
      [questionId]: {
        ...(current[questionId] ?? {
          optionId: null,
          textValue: '',
          numberValue: '',
          booleanValue: null,
        }),
        ...patch,
      },
    }))
  }

  async function saveHealth(submit: boolean) {
    if (!health) {
      return
    }

    setHealthBusy(true)
    setFailure(null)
    setNotice(null)

    try {
      const answers = health.questions.map((row) => {
        const draft = healthAnswers[row.question.id]
        const raw = draft?.numberValue.trim() ?? ''
        const number = raw.length > 0 ? Number(raw) : null

        return {
          questionId: row.question.id,
          optionId: draft?.optionId ?? null,
          textValue: draft?.textValue.trim() ? draft.textValue.trim() : null,
          numberValue: number !== null && Number.isFinite(number) ? number : null,
          booleanValue: draft?.booleanValue ?? null,
        }
      })

      const next = await savePortalHealth(answers, submit)
      setHealth(next)
      setHealthAnswers(HealthDraftOf(next))
      setRecord(await portalRecord())
      setNotice(
        submit
          ? t('Cuestionario de salud enviado.', 'Health questionnaire submitted.')
          : t('Borrador de salud guardado.', 'Health draft saved.'),
      )
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    } finally {
      setHealthBusy(false)
    }
  }

  function leave() {
    clearPortalSession()
    navigate('/portal', { replace: true })
  }

  return (
    <main className="portal">
      <section className="portal__sheet" aria-labelledby="portal-record-title">
        <header className="portal__head">
          <div>
            <p className="mono login__folio">CANTERA · PORTAL</p>
            <h1 id="portal-record-title">{record ? t(`Hola, ${record.fullName}`, `Hello, ${record.fullName}`) : t('Tu expediente', 'Your record')}</h1>
            <p className="meta">
              {record
                ? t(
                    `${record.email} · ${record.progress.completed} de ${record.progress.total} secciones`,
                    `${record.email} · ${record.progress.completed} of ${record.progress.total} sections`,
                  )
                : t('Cargando tu expediente…', 'Loading your record…')}
            </p>
          </div>
          <Button variant="quiet" onClick={leave}>
            {t('Salir', 'Sign out')}
          </Button>
        </header>

        {failure ? <ErrorNotice failure={failure} message={describe(failure)} /> : null}
        {notice ? <p className="notice__message" role="status">{notice}</p> : null}

        {record ? (
          <>
            <div className="portal__progress">
              <progress
                className="portal__bar"
                max={100}
                value={record.progress.percent}
                aria-label={t('Avance del expediente', 'Record progress')}
              />
              <p className="meta">
                {t(
                  `${record.progress.percent}% completado. Siguiente paso: ${record.nextStep}.`,
                  `${record.progress.percent}% completed. Next step: ${record.nextStep}.`,
                )}
              </p>
            </div>

            {record.finalist ? (
              <section aria-labelledby="portal-finalist-title">
                <h2 id="portal-finalist-title">{t('Tu proceso', 'Your process')}</h2>
                <p>
                  <span className={finalistChip(record.finalist.status)}>
                    {finalistState(record.finalist.status)}
                  </span>{' '}
                  <span className="meta">{t('en ', 'at ')}{record.finalist.vacancy}</span>
                </p>
                <p className="meta">
                  {t('Última actualización: ', 'Last updated: ')}{dateTime(record.finalist.updatedAt)}.
                </p>
              </section>
            ) : null}

            <section aria-labelledby="portal-personal-title">
              <h2 id="portal-personal-title">{t('Datos personales', 'Personal data')}</h2>
              <form className="portal__form" onSubmit={save} noValidate>
                <div className="portal__grid">
                  <Field
                    label={
                      record.personal.hasCurp
                        ? t('CURP (déjala vacía para conservarla)', 'CURP (leave it empty to keep it)')
                        : 'CURP'
                    }
                    type="text"
                    value={form.curp}
                    onChange={(value) => set('curp')(value.toUpperCase())}
                    autoComplete="off"
                    error={failure?.field === 'curp' ? t('Revisa la CURP.', 'Check the CURP.') : undefined}
                    disabled={saving}
                  />
                  <Field
                    label={
                      record.personal.hasNss
                        ? t('NSS (déjalo vacío para conservarlo)', 'NSS (leave it empty to keep it)')
                        : 'NSS'
                    }
                    type="text"
                    value={form.nss}
                    onChange={set('nss')}
                    autoComplete="off"
                    error={
                      failure?.field === 'nss'
                        ? t('El NSS son once dígitos.', 'The NSS is eleven digits.')
                        : undefined
                    }
                    disabled={saving}
                  />
                  <Field
                    label={t('Fecha de nacimiento', 'Date of birth')}
                    type="date"
                    value={form.birthDate}
                    onChange={set('birthDate')}
                    autoComplete="bday"
                    error={failure?.field === 'birthDate' ? t('Revisa la fecha.', 'Check the date.') : undefined}
                    disabled={saving}
                  />
                  <Field label={t('Calle', 'Street')} type="text" value={form.street} onChange={set('street')} autoComplete="address-line1" disabled={saving} />
                  <Field label={t('Número exterior', 'Exterior number')} type="text" value={form.exteriorNumber} onChange={set('exteriorNumber')} autoComplete="address-line2" disabled={saving} />
                  <Field label={t('Número interior', 'Interior number')} type="text" value={form.interiorNumber} onChange={set('interiorNumber')} autoComplete="address-line3" disabled={saving} />
                  <Field label={t('Colonia', 'Neighborhood')} type="text" value={form.neighborhood} onChange={set('neighborhood')} autoComplete="address-level3" disabled={saving} />
                  <Field label={t('Ciudad', 'City')} type="text" value={form.city} onChange={set('city')} autoComplete="address-level2" disabled={saving} />
                  <Field label={t('Estado', 'State')} type="text" value={form.state} onChange={set('state')} autoComplete="address-level1" disabled={saving} />
                  <Field label={t('Código postal', 'Postal code')} type="text" value={form.postalCode} onChange={set('postalCode')} autoComplete="postal-code" disabled={saving} />
                  <Field label={t('Contacto de emergencia', 'Emergency contact')} type="text" value={form.emergencyName} onChange={set('emergencyName')} autoComplete="off" disabled={saving} />
                  <Field label={t('Parentesco', 'Relationship')} type="text" value={form.emergencyRelationship} onChange={set('emergencyRelationship')} autoComplete="off" disabled={saving} />
                  <Field label={t('Teléfono de emergencia', 'Emergency phone')} type="text" value={form.emergencyPhone} onChange={set('emergencyPhone')} autoComplete="tel" disabled={saving} />
                </div>
                <Button type="submit" loading={saving}>
                  {t('Guardar datos', 'Save data')}
                </Button>
              </form>
            </section>

            <section aria-labelledby="portal-photo-title">
              <h2 id="portal-photo-title">{t('Foto', 'Photo')}</h2>
              {photoUrl ? <img className="portal__photo" src={photoUrl} alt={t('Tu foto', 'Your photo')} /> : <p className="empty">{t('Aún no tienes foto.', 'You do not have a photo yet.')}</p>}
              <label className="field__label" htmlFor="portal-photo">
                {record.photo ? t('Reemplazar la foto', 'Replace the photo') : t('Subir una foto', 'Upload a photo')}
              </label>
              <input
                id="portal-photo"
                className="field__input"
                type="file"
                accept="image/jpeg,image/png"
                disabled={photoBusy}
                onChange={(event) => void changePhoto(event.target.files?.[0] ?? null)}
              />
              <p className="meta">{t('JPEG o PNG, máximo 5 MB.', 'JPEG or PNG, 5 MB max.')}</p>
            </section>

            <section aria-labelledby="portal-documents-title">
              <h2 id="portal-documents-title">{t('Documentos', 'Documents')}</h2>
              <p className="meta">
                {checklist?.complete
                  ? t('Todos los documentos obligatorios están aprobados.', 'All required documents are approved.')
                  : t(
                      `${checklist?.approved ?? 0} de ${checklist?.required ?? 0} obligatorios aprobados.`,
                      `${checklist?.approved ?? 0} of ${checklist?.required ?? 0} required documents approved.`,
                    )}
              </p>
              <ul className="portal__sections">
                {(checklist?.items ?? []).map((item) => (
                  <li className="portal__section" key={item.documentTypeId}>
                    <div>
                      <p>
                        {item.name} {item.required ? <span className="tag">{t('Obligatorio', 'Required')}</span> : null}
                      </p>
                      <p className="meta">
                        {documentStatus(item)}
                        {item.reason ? ` · ${item.reason}` : ''}
                      </p>
                      {item.status !== 'approved' ? (
                        <input
                          className="field__input"
                          type="file"
                          accept="application/pdf,.docx,.odt"
                          aria-label={t(`Subir ${item.name}`, `Upload ${item.name}`)}
                          disabled={documentBusy === item.documentTypeId}
                          onChange={(event) =>
                            void changeDocument(item.documentTypeId, event.target.files?.[0] ?? null)
                          }
                        />
                      ) : null}
                    </div>
                  </li>
                ))}
              </ul>
            </section>

            <section aria-labelledby="portal-contract-title">
              <h2 id="portal-contract-title">{t('Cita y contrato', 'Appointment and contract')}</h2>
              {contract?.contract ? (
                <dl className="facts">
                  <div className="facts__row">
                    <dt className="meta">{t('Tipo de contrato', 'Contract type')}</dt>
                    <dd>{contractTypeLabel(contract.contract.contractType)}</dd>
                  </div>
                  <div className="facts__row">
                    <dt className="meta">{t('Firma', 'Signature')}</dt>
                    <dd>{contract.contract.signatureDate}</dd>
                  </div>
                  <div className="facts__row">
                    <dt className="meta">{t('Inicio', 'Start')}</dt>
                    <dd>{contract.contract.startDate}</dd>
                  </div>
                  {contract.contract.endDate ? (
                    <div className="facts__row">
                      <dt className="meta">{t('Término', 'End')}</dt>
                      <dd>{contract.contract.endDate}</dd>
                    </div>
                  ) : null}
                </dl>
              ) : contract?.appointment ? (
                <p>
                  {t('Tu cita de firma: ', 'Your signing appointment: ')}<strong className="mono">{dateTime(contract.appointment.scheduledAt)}</strong>
                  <span className="meta">
                    {' '}
                    · {contract.appointment.place ?? contract.appointment.mode}
                  </span>
                </p>
              ) : (
                <p className="meta">{t('Recursos Humanos te avisará cuando agende la cita de firma.', 'Human Resources will notify you when the signing appointment is scheduled.')}</p>
              )}
            </section>

            <section aria-labelledby="portal-health-title">
              <h2 id="portal-health-title">{t('Salud', 'Health')}</h2>
              {health ? (
                <PortalHealthSection
                  health={health}
                  answers={healthAnswers}
                  busy={healthBusy}
                  onChange={changeHealthAnswer}
                  onSave={(submit) => void saveHealth(submit)}
                />
              ) : (
                <p className="meta">{t('Cargando tu cuestionario de salud…', 'Loading your health questionnaire…')}</p>
              )}
            </section>

            <section aria-labelledby="portal-progress-title">
              <h2 id="portal-progress-title">{t('Avance', 'Progress')}</h2>
              <ul className="portal__sections">
                {record.progress.sections.map((section) => (
                  <li className="portal__section" key={section.key}>
                    <div>
                      <p>{section.name}</p>
                      <p className="meta">{section.detail ?? (section.status === 'complete' ? t('Completado', 'Completed') : t('Pendiente', 'Pending'))}</p>
                    </div>
                    <span className="tag">{section.status === 'complete' ? t('Listo', 'Ready') : t('Pendiente', 'Pending')}</span>
                  </li>
                ))}
              </ul>
            </section>
          </>
        ) : null}
      </section>
    </main>
  )
}

function finalistChip(status: string): string {
  if (status === 'rejected') {
    return 'chip chip--paused'
  }

  if (status === 'confirmed' || status === 'validated') {
    return 'chip chip--open'
  }

  if (status === 'contracted') {
    return 'chip chip--closed_filled'
  }

  return 'chip'
}
