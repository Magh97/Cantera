import { useEffect, useRef, useState } from 'react'
import { Link } from 'react-router'
import { ApiFailure } from '../../api/client'
import { activateLicense, readLicense, type LicenseStatus } from '../../api/license'
import { currentToken, signedInProfile } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { dateOnly } from '../../i18n/labels'

type LoadState =
  | { status: 'loading' }
  | { status: 'ready'; license: LicenseStatus }
  | { status: 'error'; failure: ApiFailure }

const stateLabel: Record<LicenseStatus['state'], string> = {
  unlicensed: 'Sin licencia',
  valid: 'Válida',
  invalid: 'Inválida',
  expired: 'Vencida',
  not_yet_valid: 'Aún no vigente',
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
          <h1>Licencia</h1>
        </header>
        <div className="empty">
          <p>Solo un administrador activa o consulta la licencia de la instalación.</p>
        </div>
      </article>
    )
  }

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>Licencia</h1>
          <p className="meta">
            La verificación es local: el archivo firmado se lee del disco y la instalación no
            consulta ningún servicio. Un archivo vencido o alterado impide iniciar sesión.
          </p>
        </div>
        <div className="row-actions">
          <Link className="button button--quiet" to="/administracion">
            <span className="button__label">Volver a la configuración</span>
          </Link>
        </div>
      </header>

      {state.status === 'error' ? (
        <ErrorNotice failure={state.failure} message="No se pudo leer el estado de la licencia." />
      ) : null}

      {state.status === 'loading' ? (
        <div className="sheet-loading" aria-busy="true">
          <span className="skeleton skeleton--field" />
          <span className="skeleton skeleton--field" />
        </div>
      ) : null}

      {state.status === 'ready' ? (
        <section className="panel" aria-labelledby="license-facts">
          <h2 id="license-facts">Estado</h2>
          <dl className="facts">
            <div className="facts__row">
              <dt>Estado</dt>
              <dd>{stateLabel[state.license.state]}</dd>
            </div>
            <div className="facts__row">
              <dt>Asientos</dt>
              <dd className="mono">{state.license.seats ?? '—'}</dd>
            </div>
            <div className="facts__row">
              <dt>Emitida</dt>
              <dd className="mono">
                {state.license.issuedOn ? dateOnly(state.license.issuedOn) : 'Sin fecha de emisión'}
              </dd>
            </div>
            <div className="facts__row">
              <dt>Vence</dt>
              <dd className="mono">
                {state.license.expiresOn ? dateOnly(state.license.expiresOn) : 'Sin vencimiento'}
              </dd>
            </div>
            <div className="facts__row">
              <dt>Clave</dt>
              <dd className="mono">{state.license.key ?? 'Sin clave registrada'}</dd>
            </div>
            <div className="facts__row">
              <dt>Instalación</dt>
              <dd className="mono">{state.license.tenant ?? 'Sin tenant en la licencia'}</dd>
            </div>
          </dl>

          {state.license.detail ? <p className="meta">{state.license.detail}</p> : null}
          {state.license.code ? (
            <p className="notice__code mono">{state.license.code}</p>
          ) : null}
        </section>
      ) : null}

      <section className="panel" aria-labelledby="license-activate">
        <h2 id="license-activate">Activar un archivo</h2>
        <p className="meta">
          El archivo se valida antes de guardarse; si la firma o las fechas no coinciden, la licencia
          que ya está en uso no cambia.
        </p>

        <div className="field">
          <label className="field__label" htmlFor="license-file">
            Archivo de licencia
          </label>
          <input
            ref={input}
            id="license-file"
            className="field__input"
            type="file"
            accept=".json,application/json"
            onChange={(event) => void choose(event.target.files?.[0])}
          />
          <p className="meta">{fileName || 'Ningún archivo elegido.'}</p>
        </div>

        <div className="form__actions">
          <Button loading={busy} disabled={document.length === 0} onClick={() => void activate()}>
            Activar la licencia
          </Button>
        </div>

        {activated ? (
          <p className="meta">
            Licencia activada con {activated.seats} asientos; vence el{' '}
            {activated.expiresOn ? dateOnly(activated.expiresOn) : 'sin vencimiento'}.
          </p>
        ) : null}
      </section>

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'LICENSE_INVALID'
              ? 'El archivo no es válido para esta instalación: revisa la firma, el tenant y las fechas.'
              : 'No se pudo activar la licencia.'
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
        message: 'La licencia no se pudo leer.',
        correlationId: '',
      })
}
