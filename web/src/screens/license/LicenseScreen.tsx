import { useEffect, useRef, useState } from 'react'
import { Link } from 'react-router'
import { ApiFailure } from '../../api/client'
import { activateLicense, readLicense, type LicenseStatus } from '../../api/license'
import { currentToken, signedInProfile } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { dateOnly } from '../../i18n/labels'
import { t } from '../../i18n/language'

type LoadState =
  | { status: 'loading' }
  | { status: 'ready'; license: LicenseStatus }
  | { status: 'error'; failure: ApiFailure }

const stateLabel: Record<LicenseStatus['state'], string> = {
  unlicensed: t('Sin licencia', 'Unlicensed'),
  valid: t('Válida', 'Valid'),
  invalid: t('Inválida', 'Invalid'),
  expired: t('Vencida', 'Expired'),
  not_yet_valid: t('Aún no vigente', 'Not yet valid'),
}

/**
 * TEN-05 and SYS-07. The licence screen: what the file on disk says, and the one action that
 * changes it. The browser reads the chosen file as text; the API verifies the signature before
 * writing anything, so an altered file leaves the current licence untouched.
 */
export function LicenseScreen() {
  const profile = signedInProfile()
  const isAdministrator = profile?.roles.includes('administrator') ?? false

  const [state, setState] = useState<LoadState>({ status: 'loading' })
  const [document, setDocument] = useState('')
  const [fileName, setFileName] = useState('')
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<ApiFailure | null>(null)
  const [activated, setActivated] = useState<LicenseStatus | null>(null)
  const input = useRef<HTMLInputElement>(null)

  useEffect(() => {
    if (!isAdministrator) {
      return
    }

    let alive = true

    readLicense(currentToken())
      .then((license) => alive && setState({ status: 'ready', license }))
      .catch((error) => alive && setState({ status: 'error', failure: unexpected(error) }))

    return () => {
      alive = false
    }
  }, [isAdministrator])

  async function choose(file: File | undefined) {
    setActivated(null)
    setFailure(null)

    if (!file) {
      setDocument('')
      setFileName('')
      return
    }

    setFileName(file.name)
    setDocument(await file.text())
  }

  async function activate() {
    setBusy(true)
    setFailure(null)
    setActivated(null)

    try {
      const license = await activateLicense(currentToken(), document)
      setState({ status: 'ready', license })
      setActivated(license)
      setDocument('')
      setFileName('')

      if (input.current) {
        input.current.value = ''
      }
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : unexpected(error))
    } finally {
      setBusy(false)
    }
  }

  if (!isAdministrator) {
    return (
      <article className="page">
        <header className="page__head">
          <h1>{t('Licencia', 'License')}</h1>
        </header>
        <div className="empty">
          <p>{t('Solo un administrador activa o consulta la licencia de la instalación.', 'Only an administrator can activate or view the installation license.')}</p>
        </div>
      </article>
    )
  }

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>{t('Licencia', 'License')}</h1>
          <p className="meta">
            {t('La verificación es local: el archivo firmado se lee del disco y la instalación no consulta ningún servicio. Un archivo vencido o alterado impide iniciar sesión.', 'Verification is local: the signed file is read from disk and the installation does not contact any service. An expired or altered file prevents signing in.')}
          </p>
        </div>
        <div className="row-actions">
          <Link className="button button--quiet" to="/administracion">
            <span className="button__label">{t('Volver a la configuración', 'Back to settings')}</span>
          </Link>
        </div>
      </header>

      {state.status === 'error' ? (
        <ErrorNotice failure={state.failure} message={t('No se pudo leer el estado de la licencia.', 'The license status could not be read.')} />
      ) : null}

      {state.status === 'loading' ? (
        <div className="sheet-loading" aria-busy="true">
          <span className="skeleton skeleton--field" />
          <span className="skeleton skeleton--field" />
        </div>
      ) : null}

      {state.status === 'ready' ? (
        <section className="panel" aria-labelledby="license-facts">
          <h2 id="license-facts">{t('Estado', 'Status')}</h2>
          <dl className="facts">
            <div className="facts__row">
              <dt>{t('Estado', 'Status')}</dt>
              <dd>{stateLabel[state.license.state]}</dd>
            </div>
            <div className="facts__row">
              <dt>{t('Asientos', 'Seats')}</dt>
              <dd className="mono">{state.license.seats ?? '—'}</dd>
            </div>
            <div className="facts__row">
              <dt>{t('Emitida', 'Issued')}</dt>
              <dd className="mono">
                {state.license.issuedOn ? dateOnly(state.license.issuedOn) : t('Sin fecha de emisión', 'No issue date')}
              </dd>
            </div>
            <div className="facts__row">
              <dt>{t('Vence', 'Expires')}</dt>
              <dd className="mono">
                {state.license.expiresOn ? dateOnly(state.license.expiresOn) : t('Sin vencimiento', 'No expiration')}
              </dd>
            </div>
            <div className="facts__row">
              <dt>{t('Clave', 'Key')}</dt>
              <dd className="mono">{state.license.key ?? t('Sin clave registrada', 'No key recorded')}</dd>
            </div>
            <div className="facts__row">
              <dt>{t('Instalación', 'Installation')}</dt>
              <dd className="mono">{state.license.tenant ?? t('Sin tenant en la licencia', 'No tenant in the license')}</dd>
            </div>
          </dl>

          {state.license.detail ? <p className="meta">{state.license.detail}</p> : null}
          {state.license.code ? (
            <p className="notice__code mono">{state.license.code}</p>
          ) : null}
        </section>
      ) : null}

      <section className="panel" aria-labelledby="license-activate">
        <h2 id="license-activate">{t('Activar un archivo', 'Activate a file')}</h2>
        <p className="meta">
          {t('El archivo se valida antes de guardarse; si la firma o las fechas no coinciden, la licencia que ya está en uso no cambia.', 'The file is validated before it is saved; if the signature or the dates do not match, the license already in use does not change.')}
        </p>

        <div className="field">
          <label className="field__label" htmlFor="license-file">
            {t('Archivo de licencia', 'License file')}
          </label>
          <input
            ref={input}
            id="license-file"
            className="field__input"
            type="file"
            accept=".json,application/json"
            onChange={(event) => void choose(event.target.files?.[0])}
          />
          <p className="meta">{fileName || t('Ningún archivo elegido.', 'No file chosen.')}</p>
        </div>

        <div className="form__actions">
          <Button loading={busy} disabled={document.length === 0} onClick={() => void activate()}>
            {t('Activar la licencia', 'Activate license')}
          </Button>
        </div>

        {activated ? (
          <p className="meta">
            {t('Licencia activada con', 'License activated with')} {activated.seats}{' '}
            {t('asientos; vence el', 'seats; it expires on')}{' '}
            {activated.expiresOn ? dateOnly(activated.expiresOn) : t('sin vencimiento', 'no expiration')}.
          </p>
        ) : null}
      </section>

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'LICENSE_INVALID'
              ? t('El archivo no es válido para esta instalación: revisa la firma, el tenant y las fechas.', 'The file is not valid for this installation: check the signature, the tenant and the dates.')
              : t('No se pudo activar la licencia.', 'The license could not be activated.')
          }
        />
      ) : null}
    </article>
  )
}

function unexpected(error: unknown): ApiFailure {
  return error instanceof ApiFailure
    ? error
    : new ApiFailure({
        code: 'UNEXPECTED_RESPONSE',
        message: t('La licencia no se pudo leer.', 'The license could not be read.'),
        correlationId: '',
      })
}
