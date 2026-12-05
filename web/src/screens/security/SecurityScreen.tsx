import { useState, type FormEvent } from 'react'
import { Link } from 'react-router'
import { ApiFailure } from '../../api/client'
import { confirmMfa, enrollMfa, type MfaEnrollment } from '../../api/mfa'
import { currentToken, signedInProfile } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { Field } from '../../components/Field'

/**
 * IAM-09. Voluntary enrollment for accounts the installation does not force: the secret is shown
 * once, the code proves the authenticator has it, and from then on every sign-in asks for a code.
 */
export function SecurityScreen() {
  const profile = signedInProfile()
  const [enabled, setEnabled] = useState(profile?.mfaEnabled ?? false)
  const [enrollment, setEnrollment] = useState<MfaEnrollment | null>(null)
  const [code, setCode] = useState('')
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<ApiFailure | null>(null)

  async function start() {
    setBusy(true)
    setFailure(null)

    try {
      setEnrollment(await enrollMfa(currentToken()))
    } catch (error) {
      setFailure(failureOf(error))
    } finally {
      setBusy(false)
    }
  }

  async function confirm(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()

    if (!enrollment) {
      return
    }

    setBusy(true)
    setFailure(null)

    try {
      await confirmMfa(currentToken(), enrollment.secret, code)
      setEnabled(true)
      setEnrollment(null)
      setCode('')
    } catch (error) {
      setFailure(failureOf(error))
    } finally {
      setBusy(false)
    }
  }

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>Seguridad de la cuenta</h1>
          <p className="meta">
            El segundo factor es un código de seis dígitos que cambia cada treinta segundos. Sin él,
            la contraseña sola no abre tu sesión.
          </p>
        </div>
        <div className="row-actions">
          <Link className="button button--quiet" to="/">
            <span className="button__label">Volver al inicio</span>
          </Link>
        </div>
      </header>

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'MFA_CODE_INVALID'
              ? 'El código no es válido o ya venció.'
              : failure.code === 'MFA_ALREADY_ENABLED'
                ? 'Tu cuenta ya tiene un segundo factor activo.'
                : 'No se pudo completar la inscripción.'
          }
        />
      ) : null}

      {enabled ? (
        <section className="panel" aria-labelledby="mfa-active">
          <h2 id="mfa-active">Segundo factor activo</h2>
          <p>
            Cada vez que entres se te pedirá el código de tu aplicación de autenticación. Si pierdes
            el dispositivo, un operador restablece el factor.
          </p>
        </section>
      ) : (
        <section className="panel" aria-labelledby="mfa-enroll">
          <h2 id="mfa-enroll">Activar el segundo factor</h2>

          {enrollment ? (
            <form onSubmit={confirm} noValidate>
              <div className="field">
                <p className="field__label">Secreto de inscripción</p>
                <p className="mono login__secret">{enrollment.secret}</p>
                <p className="meta">
                  Agrégalo a tu aplicación de autenticación; este secreto no se vuelve a mostrar.
                </p>
              </div>
              <Field
                label="Código de verificación"
                type="text"
                value={code}
                onChange={setCode}
                autoComplete="one-time-code"
                disabled={busy}
              />
              <div className="form__actions">
                <Button type="submit" loading={busy} disabled={code.length === 0}>
                  Confirmar el segundo factor
                </Button>
              </div>
            </form>
          ) : (
            <div className="form__actions">
              <Button loading={busy} onClick={() => void start()}>
                Inscribir el segundo factor
              </Button>
            </div>
          )}
        </section>
      )}
    </article>
  )
}

function failureOf(error: unknown): ApiFailure {
  return error instanceof ApiFailure
    ? error
    : new ApiFailure({
        code: 'UNEXPECTED_RESPONSE',
        message: '',
        correlationId: '',
      })
}
