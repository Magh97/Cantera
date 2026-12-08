import { useState, type FormEvent } from 'react'
import { Link } from 'react-router'
import { ApiFailure } from '../../api/client'
import { confirmMfa, enrollMfa, type MfaEnrollment } from '../../api/mfa'
import { currentToken, signedInProfile } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { Field } from '../../components/Field'
import { t } from '../../i18n/language'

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
          <h1>{t('Seguridad de la cuenta', 'Account security')}</h1>
          <p className="meta">
            {t('El segundo factor es un código de seis dígitos que cambia cada treinta segundos. Sin él, la contraseña sola no abre tu sesión.', 'The second factor is a six-digit code that changes every thirty seconds. Without it, the password alone does not open your session.')}
          </p>
        </div>
        <div className="row-actions">
          <Link className="button button--quiet" to="/">
            <span className="button__label">{t('Volver al inicio', 'Back to home')}</span>
          </Link>
        </div>
      </header>

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'MFA_CODE_INVALID'
              ? t('El código no es válido o ya venció.', 'The code is not valid or has already expired.')
              : failure.code === 'MFA_ALREADY_ENABLED'
                ? t('Tu cuenta ya tiene un segundo factor activo.', 'Your account already has an active second factor.')
                : t('No se pudo completar la inscripción.', 'The enrollment could not be completed.')
          }
        />
      ) : null}

      {enabled ? (
        <section className="panel" aria-labelledby="mfa-active">
          <h2 id="mfa-active">{t('Segundo factor activo', 'Second factor active')}</h2>
          <p>
            {t('Cada vez que entres se te pedirá el código de tu aplicación de autenticación. Si pierdes el dispositivo, un operador restablece el factor.', 'Every time you sign in you will be asked for the code from your authenticator app. If you lose the device, an operator resets the factor.')}
          </p>
        </section>
      ) : (
        <section className="panel" aria-labelledby="mfa-enroll">
          <h2 id="mfa-enroll">{t('Activar el segundo factor', 'Activate the second factor')}</h2>

          {enrollment ? (
            <form onSubmit={confirm} noValidate>
              <div className="field">
                <p className="field__label">{t('Secreto de inscripción', 'Enrollment secret')}</p>
                <p className="mono login__secret">{enrollment.secret}</p>
                <p className="meta">
                  {t('Agrégalo a tu aplicación de autenticación; este secreto no se vuelve a mostrar.', 'Add it to your authenticator app; this secret is not shown again.')}
                </p>
              </div>
              <Field
                label={t('Código de verificación', 'Verification code')}
                type="text"
                value={code}
                onChange={setCode}
                autoComplete="one-time-code"
                disabled={busy}
              />
              <div className="form__actions">
                <Button type="submit" loading={busy} disabled={code.length === 0}>
                  {t('Confirmar el segundo factor', 'Confirm the second factor')}
                </Button>
              </div>
            </form>
          ) : (
            <div className="form__actions">
              <Button loading={busy} onClick={() => void start()}>
                {t('Inscribir el segundo factor', 'Enroll the second factor')}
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
