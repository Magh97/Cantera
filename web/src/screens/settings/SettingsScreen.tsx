import { useEffect, useState } from 'react'
import { Link } from 'react-router'
import { ApiFailure } from '../../api/client'
import {
  createTemplate,
  downloadExport,
  listStages,
  listTemplates,
  readSettings,
  testSmtp,
  updateSettings,
  updateStage,
  updateTemplate,
  type NotificationTemplate,
  type PipelineStage,
  type SettingsPatch,
  type SettingsView,
  type SmtpTestResult,
} from '../../api/settings'
import { currentToken, signedInProfile } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { Table } from '../../components/Table'
import { t } from '../../i18n/language'

type Tab = 'organization' | 'operation' | 'smtp' | 'oidc' | 'stages' | 'templates' | 'export'

const tabs: { key: Tab; label: string }[] = [
  { key: 'organization', label: t('Organización', 'Organization') },
  { key: 'operation', label: t('Operación', 'Operation') },
  { key: 'smtp', label: t('Correo', 'Email') },
  { key: 'oidc', label: t('Directorio', 'Directory') },
  { key: 'stages', label: t('Etapas y SLA', 'Stages and SLA') },
  { key: 'templates', label: t('Plantillas', 'Templates') },
  { key: 'export', label: t('Exportación', 'Export') },
]

const kindLabel: Record<PipelineStage['kind'], string> = {
  active: t('Activa', 'Active'),
  rejected: t('Rechazo', 'Rejection'),
  withdrawn: t('Retiro', 'Withdrawal'),
}

/**
 * T-120 and TEN-02/NOT-01/NOT-03/PIP-04. The configuration screen: the organization record, the
 * operating numbers, the SMTP with its test, the stage SLAs, the mail templates and the export.
 * A secret is written and never read back; the screen only learns whether one exists.
 */
export function SettingsScreen() {
  const profile = signedInProfile()
  const isAdministrator = profile?.roles.includes('administrator') ?? false

  const [loading, setLoading] = useState(true)
  const [failure, setFailure] = useState<ApiFailure | null>(null)
  const [busy, setBusy] = useState(false)
  const [saved, setSaved] = useState(false)
  const [tab, setTab] = useState<Tab>('organization')

  const [settings, setSettings] = useState<SettingsView | null>(null)
  const [legalName, setLegalName] = useState('')
  const [rfc, setRfc] = useState('')
  const [timezone, setTimezone] = useState('')
  const [currency, setCurrency] = useState('MXN')
  const [offerDays, setOfferDays] = useState('5')
  const [retention, setRetention] = useState('24')
  const [slaDays, setSlaDays] = useState('5')
  const [approvalLevels, setApprovalLevels] = useState('2')
  const [smtpHost, setSmtpHost] = useState('')
  const [smtpPort, setSmtpPort] = useState('')
  const [smtpUser, setSmtpUser] = useState('')
  const [smtpSender, setSmtpSender] = useState('')
  const [smtpReplyTo, setSmtpReplyTo] = useState('')
  const [smtpSecret, setSmtpSecret] = useState('')
  const [logoKey, setLogoKey] = useState('')
  const [oidcIssuer, setOidcIssuer] = useState('')
  const [oidcClientId, setOidcClientId] = useState('')
  const [oidcSecret, setOidcSecret] = useState('')
  const [smtpResult, setSmtpResult] = useState<SmtpTestResult | null>(null)

  const [stages, setStages] = useState<PipelineStage[]>([])
  const [stageDrafts, setStageDrafts] = useState<Record<string, { name: string; slaDays: string }>>({})
  const [templates, setTemplates] = useState<NotificationTemplate[]>([])
  const [editing, setEditing] = useState<string | null>(null)
  const [templateDraft, setTemplateDraft] = useState({ subject: '', body: '', active: true })
  const [newTemplate, setNewTemplate] = useState({ key: '', locale: 'es-MX', subject: '', body: '' })
  const [exported, setExported] = useState(false)

  useEffect(() => {
    if (!isAdministrator) {
      return
    }

    let alive = true

    Promise.all([readSettings(currentToken()), listStages(currentToken()), listTemplates(currentToken())])
      .then(([loadedSettings, loadedStages, loadedTemplates]) => {
        if (!alive) {
          return
        }

        apply(loadedSettings)
        setStages(loadedStages)
        setStageDrafts(
          Object.fromEntries(
            loadedStages.map((stage) => [stage.id, { name: stage.name, slaDays: String(stage.slaDays) }]),
          ),
        )
        setTemplates(loadedTemplates)
        setLoading(false)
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
  }, [isAdministrator])

  function apply(loaded: SettingsView) {
    setSettings(loaded)
    setLegalName(loaded.legalName)
    setRfc(loaded.rfc ?? '')
    setTimezone(loaded.timezone)
    setCurrency(loaded.currency)
    setOfferDays(String(loaded.offerValidityDays))
    setRetention(String(loaded.retentionMonths))
    setSlaDays(String(loaded.slaBusinessDays))
    setApprovalLevels(String(loaded.approvalLevels))
    setSmtpHost(loaded.smtpHost ?? '')
    setSmtpPort(loaded.smtpPort === null ? '' : String(loaded.smtpPort))
    setSmtpUser(loaded.smtpUser ?? '')
    setSmtpSender(loaded.smtpSender ?? '')
    setSmtpReplyTo(loaded.smtpReplyTo ?? '')
    setLogoKey(loaded.logoKey ?? '')
    setOidcIssuer(loaded.oidcIssuer ?? '')
    setOidcClientId(loaded.oidcClientId ?? '')
  }

  function patch(): SettingsPatch {
    const body: SettingsPatch = {
      legalName: legalName.trim(),
      rfc: rfc.trim() === '' ? null : rfc.trim(),
      timezone: timezone.trim(),
      currency: currency.trim().toUpperCase(),
      offerValidityDays: Number(offerDays),
      retentionMonths: Number(retention),
      slaBusinessDays: Number(slaDays),
      approvalLevels: Number(approvalLevels),
      smtpHost: smtpHost.trim() === '' ? null : smtpHost.trim(),
      smtpPort: smtpPort.trim() === '' ? null : Number(smtpPort),
      smtpUser: smtpUser.trim() === '' ? null : smtpUser.trim(),
      smtpSender: smtpSender.trim() === '' ? null : smtpSender.trim(),
      smtpReplyTo: smtpReplyTo.trim() === '' ? null : smtpReplyTo.trim(),
      logoKey: logoKey.trim() === '' ? null : logoKey.trim(),
      oidcIssuer: oidcIssuer.trim() === '' ? null : oidcIssuer.trim(),
      oidcClientId: oidcClientId.trim() === '' ? null : oidcClientId.trim(),
    }

    if (smtpSecret.trim() !== '') {
      body.smtpSecret = smtpSecret.trim()
    }

    if (oidcSecret.trim() !== '') {
      body.oidcSecret = oidcSecret.trim()
    }

    return body
  }

  async function save() {
    setBusy(true)
    setFailure(null)
    setSaved(false)

    try {
      const updated = await updateSettings(currentToken(), patch())
      apply(updated)
      setSmtpSecret('')
      setOidcSecret('')
      setSaved(true)
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
      }
    } finally {
      setBusy(false)
    }
  }

  async function sendTest() {
    setBusy(true)
    setFailure(null)
    setSmtpResult(null)

    try {
      await updateSettings(currentToken(), patch())
      setSmtpResult(await testSmtp(currentToken()))
      setSmtpSecret('')
      setOidcSecret('')
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
      }
    } finally {
      setBusy(false)
    }
  }

  async function saveStage(stage: PipelineStage) {
    const draft = stageDrafts[stage.id]

    if (!draft) {
      return
    }

    setBusy(true)
    setFailure(null)

    try {
      const updated = await updateStage(currentToken(), stage.id, {
        name: draft.name.trim(),
        slaDays: Number(draft.slaDays),
      })

      setStages((current) => current.map((row) => (row.id === stage.id ? updated : row)))
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
      }
    } finally {
      setBusy(false)
    }
  }

  function editTemplate(template: NotificationTemplate) {
    setEditing(template.id)
    setTemplateDraft({ subject: template.subject, body: template.body, active: template.active })
  }

  async function saveTemplate(template: NotificationTemplate) {
    setBusy(true)
    setFailure(null)

    try {
      const updated = await updateTemplate(currentToken(), template.id, templateDraft)
      setTemplates((current) => current.map((row) => (row.id === template.id ? updated : row)))
      setEditing(null)
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
      }
    } finally {
      setBusy(false)
    }
  }

  async function addTemplate() {
    setBusy(true)
    setFailure(null)

    try {
      const created = await createTemplate(currentToken(), newTemplate)
      setTemplates((current) => [...current, created].sort((left, right) => left.key.localeCompare(right.key)))
      setNewTemplate({ key: '', locale: 'es-MX', subject: '', body: '' })
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
      }
    } finally {
      setBusy(false)
    }
  }

  async function runExport() {
    setBusy(true)
    setFailure(null)
    setExported(false)

    try {
      await downloadExport(currentToken())
      setExported(true)
    } catch (error) {
      setFailure(
        error instanceof ApiFailure
          ? error
          : new ApiFailure({
              code: 'UNEXPECTED_RESPONSE',
              message: t('No se pudo descargar la exportación.', 'The export could not be downloaded.'),
              correlationId: '',
            }),
      )
    } finally {
      setBusy(false)
    }
  }

  if (!isAdministrator) {
    return (
      <article className="page">
        <header className="page__head">
          <h1>{t('Configuración', 'Settings')}</h1>
        </header>
        <div className="empty">
          <p>{t('Solo un administrador cambia la configuración de la instalación.', 'Only an administrator can change the installation settings.')}</p>
        </div>
      </article>
    )
  }

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>{t('Configuración', 'Settings')}</h1>
          <p className="meta">
            {t('La organización, los números de operación, el correo, el SLA de cada etapa y las plantillas. Los cambios aplican en la siguiente operación, sin reiniciar.', 'The organization, the operating numbers, email, the SLA of each stage and the templates. Changes apply on the next operation, without a restart.')}
          </p>
        </div>
        <div className="row-actions">
          <Link className="button button--quiet" to="/administracion/aprobaciones">
            <span className="button__label">{t('Aprobaciones', 'Approvals')}</span>
          </Link>
          <Link className="button button--quiet" to="/administracion/licencia">
            <span className="button__label">{t('Licencia', 'License')}</span>
          </Link>
          <Link className="button button--quiet" to="/administracion/auditoria">
            <span className="button__label">{t('Auditoría', 'Audit')}</span>
          </Link>
          <Button loading={busy} onClick={() => void save()}>
            {t('Guardar los cambios', 'Save changes')}
          </Button>
        </div>
      </header>

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'VALIDATION_FAILED'
              ? failure.message
              : t('No se pudo guardar la configuración.', 'The settings could not be saved.')
          }
        />
      ) : null}

      {saved ? <p className="meta">{t('Configuración guardada.', 'Settings saved.')}</p> : null}

      {loading ? (
        <div className="sheet-loading" aria-busy="true">
          <span className="skeleton skeleton--field" />
          <span className="skeleton skeleton--field" />
        </div>
      ) : null}

      {!loading && settings ? (
        <>
          <div className="tabs" role="tablist" aria-label={t('Secciones de configuración', 'Settings sections')}>
            {tabs.map((item) => (
              <button
                key={item.key}
                type="button"
                role="tab"
                aria-selected={tab === item.key}
                className={tab === item.key ? 'tabs__item tabs__item--active' : 'tabs__item'}
                onClick={() => setTab(item.key)}
              >
                {item.label}
              </button>
            ))}
          </div>

          {tab === 'organization' ? (
            <section className="panel" aria-labelledby="organization-title">
              <h2 id="organization-title">{t('Organización', 'Organization')}</h2>
              <div className="inline-fields">
                <div className="field">
                  <label className="field__label" htmlFor="settings-legal">
                    {t('Razón social', 'Legal name')}
                  </label>
                  <input
                    id="settings-legal"
                    className="field__input"
                    type="text"
                    value={legalName}
                    onChange={(event) => setLegalName(event.target.value)}
                  />
                </div>
                <div className="field">
                  <label className="field__label" htmlFor="settings-rfc">
                    RFC
                  </label>
                  <input
                    id="settings-rfc"
                    className="field__input"
                    type="text"
                    value={rfc}
                    onChange={(event) => setRfc(event.target.value)}
                  />
                </div>
                <div className="field">
                  <label className="field__label" htmlFor="settings-timezone">
                    {t('Zona horaria', 'Time zone')}
                  </label>
                  <input
                    id="settings-timezone"
                    className="field__input"
                    type="text"
                    value={timezone}
                    onChange={(event) => setTimezone(event.target.value)}
                  />
                </div>
                <div className="field">
                  <label className="field__label" htmlFor="settings-currency">
                    {t('Moneda', 'Currency')}
                  </label>
                  <input
                    id="settings-currency"
                    className="field__input"
                    type="text"
                    maxLength={3}
                    value={currency}
                    onChange={(event) => setCurrency(event.target.value)}
                  />
                </div>
              </div>
              <div className="field">
                <label className="field__label" htmlFor="settings-logo">
                  {t('Logo (URL)', 'Logo (URL)')}
                </label>
                <input
                  id="settings-logo"
                  className="field__input"
                  type="text"
                  value={logoKey}
                  onChange={(event) => setLogoKey(event.target.value)}
                />
                <p className="meta">{t('Se muestra en la cabecera y en los correos cuando es una URL.', 'It appears in the header and in emails when it is a URL.')}</p>
              </div>
            </section>
          ) : null}

          {tab === 'operation' ? (
            <section className="panel" aria-labelledby="operation-title">
              <h2 id="operation-title">{t('Operación', 'Operation')}</h2>
              <div className="inline-fields">
                <div className="field">
                  <label className="field__label" htmlFor="settings-offer">
                    {t('Vigencia de la oferta (días)', 'Offer validity (days)')}
                  </label>
                  <input
                    id="settings-offer"
                    className="field__input"
                    type="number"
                    min={1}
                    max={60}
                    value={offerDays}
                    onChange={(event) => setOfferDays(event.target.value)}
                  />
                </div>
                <div className="field">
                  <label className="field__label" htmlFor="settings-retention">
                    {t('Retención de candidatos (meses)', 'Candidate retention (months)')}
                  </label>
                  <input
                    id="settings-retention"
                    className="field__input"
                    type="number"
                    min={1}
                    max={120}
                    value={retention}
                    onChange={(event) => setRetention(event.target.value)}
                  />
                </div>
                <div className="field">
                  <label className="field__label" htmlFor="settings-sla">
                    {t('SLA por omisión (días hábiles)', 'Default SLA (business days)')}
                  </label>
                  <input
                    id="settings-sla"
                    className="field__input"
                    type="number"
                    min={1}
                    max={30}
                    value={slaDays}
                    onChange={(event) => setSlaDays(event.target.value)}
                  />
                </div>
                <div className="field">
                  <label className="field__label" htmlFor="settings-levels">
                    {t('Niveles de aprobación', 'Approval levels')}
                  </label>
                  <select
                    id="settings-levels"
                    className="field__input"
                    value={approvalLevels}
                    onChange={(event) => setApprovalLevels(event.target.value)}
                  >
                    <option value="1">{t('Uno', 'One')}</option>
                    <option value="2">{t('Dos', 'Two')}</option>
                  </select>
                </div>
              </div>
            </section>
          ) : null}

          {tab === 'smtp' ? (
            <section className="panel" aria-labelledby="smtp-title">
              <h2 id="smtp-title">{t('Correo saliente', 'Outgoing email')}</h2>
              <div className="inline-fields">
                <div className="field">
                  <label className="field__label" htmlFor="settings-smtp-host">
                    {t('Servidor', 'Server')}
                  </label>
                  <input
                    id="settings-smtp-host"
                    className="field__input"
                    type="text"
                    value={smtpHost}
                    onChange={(event) => setSmtpHost(event.target.value)}
                  />
                </div>
                <div className="field">
                  <label className="field__label" htmlFor="settings-smtp-port">
                    {t('Puerto', 'Port')}
                  </label>
                  <input
                    id="settings-smtp-port"
                    className="field__input"
                    type="number"
                    min={1}
                    max={65535}
                    value={smtpPort}
                    onChange={(event) => setSmtpPort(event.target.value)}
                  />
                </div>
                <div className="field">
                  <label className="field__label" htmlFor="settings-smtp-user">
                    {t('Usuario', 'User')}
                  </label>
                  <input
                    id="settings-smtp-user"
                    className="field__input"
                    type="text"
                    value={smtpUser}
                    onChange={(event) => setSmtpUser(event.target.value)}
                  />
                </div>
                <div className="field">
                  <label className="field__label" htmlFor="settings-smtp-secret">
                    {t('Contraseña', 'Password')}
                  </label>
                  <input
                    id="settings-smtp-secret"
                    className="field__input"
                    type="password"
                    autoComplete="new-password"
                    placeholder={
                      settings.smtpHasSecret
                        ? t('Hay una guardada; escribe para reemplazarla', 'One is already saved; type to replace it')
                        : ''
                    }
                    value={smtpSecret}
                    onChange={(event) => setSmtpSecret(event.target.value)}
                  />
                </div>
              </div>
              <div className="inline-fields">
                <div className="field">
                  <label className="field__label" htmlFor="settings-smtp-sender">
                    {t('Remitente', 'Sender')}
                  </label>
                  <input
                    id="settings-smtp-sender"
                    className="field__input"
                    type="email"
                    value={smtpSender}
                    onChange={(event) => setSmtpSender(event.target.value)}
                  />
                </div>
                <div className="field">
                  <label className="field__label" htmlFor="settings-smtp-reply">
                    {t('Responder a', 'Reply to')}
                  </label>
                  <input
                    id="settings-smtp-reply"
                    className="field__input"
                    type="email"
                    value={smtpReplyTo}
                    onChange={(event) => setSmtpReplyTo(event.target.value)}
                  />
                </div>
              </div>

              <div className="form__actions">
                <Button loading={busy} onClick={() => void sendTest()}>
                  {t('Guardar y enviar prueba', 'Save and send test')}
                </Button>
              </div>

              {smtpResult ? (
                <p className={smtpResult.sent ? 'meta' : 'notice__message'}>
                  {smtpResult.sent
                    ? t('El servidor aceptó el mensaje de prueba.', 'The server accepted the test message.')
                    : t(
                        `El servidor rechazó la prueba: ${smtpResult.errorCode ?? 'error'} · ${smtpResult.detail ?? ''}`,
                        `The server rejected the test: ${smtpResult.errorCode ?? 'error'} · ${smtpResult.detail ?? ''}`,
                      )}
                </p>
              ) : null}
            </section>
          ) : null}

          {tab === 'oidc' ? (
            <section className="panel" aria-labelledby="oidc-title">
              <h2 id="oidc-title">{t('Directorio', 'Directory')}</h2>
              <p className="meta">
                {t('Si el tenant tiene un proveedor OIDC, el acceso ofrece “Entrar con el directorio”. El secreto se escribe y no se vuelve a leer.', 'If the tenant has an OIDC provider, the sign-in page offers “Sign in with the directory”. The secret is written and never read back.')}
              </p>

              <div className="inline-fields">
                <div className="field">
                  <label className="field__label" htmlFor="settings-oidc-issuer">
                    {t('Emisor', 'Issuer')}
                  </label>
                  <input
                    id="settings-oidc-issuer"
                    className="field__input"
                    type="url"
                    placeholder="https://directorio.example.com"
                    value={oidcIssuer}
                    onChange={(event) => setOidcIssuer(event.target.value)}
                  />
                </div>
                <div className="field">
                  <label className="field__label" htmlFor="settings-oidc-client">
                    {t('Cliente', 'Client')}
                  </label>
                  <input
                    id="settings-oidc-client"
                    className="field__input"
                    type="text"
                    value={oidcClientId}
                    onChange={(event) => setOidcClientId(event.target.value)}
                  />
                </div>
              </div>

              <div className="field">
                <label className="field__label" htmlFor="settings-oidc-secret">
                  {t('Secreto', 'Secret')}
                </label>
                <input
                  id="settings-oidc-secret"
                  className="field__input"
                  type="password"
                  autoComplete="new-password"
                  placeholder={
                    settings.oidcHasSecret
                      ? t('Hay uno guardado; escribe para reemplazarlo', 'One is already saved; type to replace it')
                      : ''
                  }
                  value={oidcSecret}
                  onChange={(event) => setOidcSecret(event.target.value)}
                />
              </div>

              <p className="meta">
                {t('El botón del directorio aparece en el acceso solo cuando el emisor y el cliente están guardados. Vaciar el emisor apaga el directorio.', 'The directory button appears on the sign-in page only when the issuer and the client are saved. Clearing the issuer turns the directory off.')}
              </p>
            </section>
          ) : null}

          {tab === 'stages' ? (
            <section className="panel" aria-labelledby="stages-title">
              <h2 id="stages-title">{t('Etapas y SLA', 'Stages and SLA')}</h2>
              <p className="meta">
                {t('El objetivo es en días hábiles; una postulación que lo pasa aparece vencida en el embudo.', 'The target is in business days; an application that passes it appears overdue in the funnel.')}
              </p>
              <Table>
                <thead>
                  <tr>
                    <th scope="col">{t('Etapa', 'Stage')}</th>
                    <th scope="col">{t('Tipo', 'Kind')}</th>
                    <th scope="col">{t('Nombre', 'Name')}</th>
                    <th scope="col" className="table__number">
                      {t('SLA (días)', 'SLA (days)')}
                    </th>
                    <th scope="col">{t('Acción', 'Action')}</th>
                  </tr>
                </thead>
                <tbody>
                  {stages.map((stage) => {
                    const draft = stageDrafts[stage.id] ?? { name: stage.name, slaDays: String(stage.slaDays) }

                    return (
                      <tr key={stage.id}>
                        <td className="mono">{stage.key}</td>
                        <td>{kindLabel[stage.kind]}</td>
                        <td>
                          <input
                            className="field__input"
                            type="text"
                            aria-label={t(`Nombre de ${stage.key}`, `Name of ${stage.key}`)}
                            value={draft.name}
                            onChange={(event) =>
                              setStageDrafts((current) => ({
                                ...current,
                                [stage.id]: { ...draft, name: event.target.value },
                              }))
                            }
                          />
                        </td>
                        <td>
                          <input
                            className="field__input"
                            type="number"
                            min={1}
                            max={30}
                            aria-label={t(`SLA de ${stage.key}`, `SLA of ${stage.key}`)}
                            value={draft.slaDays}
                            onChange={(event) =>
                              setStageDrafts((current) => ({
                                ...current,
                                [stage.id]: { ...draft, slaDays: event.target.value },
                              }))
                            }
                          />
                        </td>
                        <td>
                          <Button variant="quiet" loading={busy} onClick={() => void saveStage(stage)}>
                            {t('Guardar', 'Save')}
                          </Button>
                        </td>
                      </tr>
                    )
                  })}
                </tbody>
              </Table>
            </section>
          ) : null}

          {tab === 'templates' ? (
            <section className="panel" aria-labelledby="templates-title">
              <h2 id="templates-title">{t('Plantillas de correo', 'Email templates')}</h2>
              <p className="meta">
                {t('Una variable desconocida se envía visible; el texto del asunto y del cuerpo se guarda tal como se escribe.', 'An unknown variable is sent visible; the subject and body text are saved exactly as written.')}
              </p>

              {templates.map((template) => (
                <article className="panel" key={template.id}>
                  <p className="mono">
                    {template.key} · {template.locale} {template.active ? '' : t('· inactiva', '· inactive')}
                  </p>

                  {editing === template.id ? (
                    <>
                      <div className="field">
                        <label className="field__label" htmlFor={`subject-${template.id}`}>
                          {t('Asunto', 'Subject')}
                        </label>
                        <input
                          id={`subject-${template.id}`}
                          className="field__input"
                          type="text"
                          value={templateDraft.subject}
                          onChange={(event) =>
                            setTemplateDraft((current) => ({ ...current, subject: event.target.value }))
                          }
                        />
                      </div>
                      <div className="field">
                        <label className="field__label" htmlFor={`body-${template.id}`}>
                          {t('Cuerpo', 'Body')}
                        </label>
                        <textarea
                          id={`body-${template.id}`}
                          className="field__input field__textarea"
                          rows={5}
                          value={templateDraft.body}
                          onChange={(event) =>
                            setTemplateDraft((current) => ({ ...current, body: event.target.value }))
                          }
                        />
                      </div>
                      <label className="choice__option">
                        <input
                          type="checkbox"
                          checked={templateDraft.active}
                          onChange={(event) =>
                            setTemplateDraft((current) => ({ ...current, active: event.target.checked }))
                          }
                        />
                        <span>{t('Activa', 'Active')}</span>
                      </label>
                      <div className="form__actions">
                        <Button loading={busy} onClick={() => void saveTemplate(template)}>
                          {t('Guardar la plantilla', 'Save template')}
                        </Button>
                        <Button variant="quiet" onClick={() => setEditing(null)}>
                          {t('Cancelar', 'Cancel')}
                        </Button>
                      </div>
                    </>
                  ) : (
                    <>
                      <p>{template.subject}</p>
                      <Button variant="quiet" onClick={() => editTemplate(template)}>
                        {t('Editar', 'Edit')}
                      </Button>
                    </>
                  )}
                </article>
              ))}

              <article className="panel" aria-labelledby="new-template-title">
                <h3 id="new-template-title">{t('Nueva plantilla', 'New template')}</h3>
                <div className="inline-fields">
                  <div className="field">
                    <label className="field__label" htmlFor="new-template-key">
                      {t('Clave', 'Key')}
                    </label>
                    <input
                      id="new-template-key"
                      className="field__input"
                      type="text"
                      value={newTemplate.key}
                      onChange={(event) => setNewTemplate((current) => ({ ...current, key: event.target.value }))}
                    />
                  </div>
                  <div className="field">
                    <label className="field__label" htmlFor="new-template-locale">
                      {t('Idioma', 'Language')}
                    </label>
                    <input
                      id="new-template-locale"
                      className="field__input"
                      type="text"
                      value={newTemplate.locale}
                      onChange={(event) =>
                        setNewTemplate((current) => ({ ...current, locale: event.target.value }))
                      }
                    />
                  </div>
                </div>
                <div className="field">
                  <label className="field__label" htmlFor="new-template-subject">
                    {t('Asunto', 'Subject')}
                  </label>
                  <input
                    id="new-template-subject"
                    className="field__input"
                    type="text"
                    value={newTemplate.subject}
                    onChange={(event) =>
                      setNewTemplate((current) => ({ ...current, subject: event.target.value }))
                    }
                  />
                </div>
                <div className="field">
                  <label className="field__label" htmlFor="new-template-body">
                    {t('Cuerpo', 'Body')}
                  </label>
                  <textarea
                    id="new-template-body"
                    className="field__input field__textarea"
                    rows={4}
                    value={newTemplate.body}
                    onChange={(event) => setNewTemplate((current) => ({ ...current, body: event.target.value }))}
                  />
                </div>
                <div className="form__actions">
                  <Button loading={busy} onClick={() => void addTemplate()}>
                    {t('Crear la plantilla', 'Create template')}
                  </Button>
                </div>
              </article>
            </section>
          ) : null}

          {tab === 'export' ? (
            <section className="panel" aria-labelledby="export-title">
              <h2 id="export-title">{t('Exportación', 'Export')}</h2>
              <p className="meta">
                {t('Un zip con candidatos, postulaciones y contratos en CSV, los archivos almacenados y un manifiesto de conteos.', 'A zip with candidates, applications and contracts in CSV, the stored files and a manifest of counts.')}
              </p>
              <div className="form__actions">
                <Button loading={busy} onClick={() => void runExport()}>
                  {t('Descargar la exportación', 'Download the export')}
                </Button>
              </div>
              {exported ? <p className="meta">{t('El zip se descargó con el manifiesto.', 'The zip was downloaded with the manifest.')}</p> : null}
            </section>
          ) : null}
        </>
      ) : null}
    </article>
  )
}
