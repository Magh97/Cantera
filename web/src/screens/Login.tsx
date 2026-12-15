import { useEffect, useState, type FormEvent } from 'react'
import { ApiFailure } from '../api/client'
import { confirmMfa, enrollMfa, type MfaEnrollment } from '../api/mfa'
import {
  acceptInvitation,
  exchangeOidc,
  oidcEnabled,
  signIn,
  verifyMfa,
  type Profile,
} from '../api/session'
import { Button } from '../components/Button'
import { ErrorNotice } from '../components/ErrorNotice'
import { Field } from '../components/Field'
import { LanguageSwitch } from '../components/LanguageSwitch'
import { unlockAt } from '../i18n/labels'
import { t } from '../i18n/language'

/**
 * UI.md section 2 and IAM-09: idle, submitting, INVALID_CREDENTIALS, ACCOUNT_LOCKED with the exact
 * unlock minute, LICENSE_INVALID, and the second step — a code for an account that has a factor, or
 * the one-time secret for an administrator who does not. The API speaks in codes; the interface
 * translates them and keeps the code visible underneath.
 */
function describe(failure: ApiFailure): string {
  switch (failure.code) {
    case 'INVALID_CREDENTIALS':
      return t('El correo o la contraseña no coinciden.', 'The email or password do not match.')
    case 'MFA_CODE_INVALID':
      return t(
        'El código no es válido o ya venció. Vuelve a leerlo en tu aplicación.',
        'The code is invalid or expired. Read it again in your app.',
      )
    case 'INVITATION_INVALID':
      return t(
        'La invitación no es válida o ya venció. Pide una nueva.',
        'The invitation is invalid or expired. Ask for a new one.',
      )
    case 'OIDC_ACCOUNT_NOT_FOUND':
      return t(
        'El directorio no corresponde a una cuenta de esta instalación.',
        'The directory does not match an account of this installation.',
      )
    case 'OIDC_STATE_INVALID':
      return t(
        'El intento del directorio venció. Vuelve a intentarlo.',
        'The directory attempt expired. Try again.',
      )
    case 'OIDC_TICKET_INVALID':
      return t(
        'El acceso del directorio venció. Vuelve a entrar.',
        'The directory access expired. Sign in again.',
      )
    case 'OIDC_NOT_CONFIGURED':
      return t(
        'Esta instalación no tiene directorio configurado.',
        'This installation has no directory configured.',
      )
    case 'OIDC_PROVIDER_ERROR':
      return t(
        'El directorio no respondió. Intenta más tarde.',
        'The directory did not respond. Try later.',
      )
    case 'ACCOUNT_LOCKED':
      return failure.retryAfterSeconds
        ? t(
            `La cuenta está bloqueada. Se desbloquea a las ${unlockAt(failure.retryAfterSeconds)}.`,
            `The account is locked. It unlocks at ${unlockAt(failure.retryAfterSeconds)}.`,
          )
        : t(
            'La cuenta está bloqueada por demasiados intentos. Intenta de nuevo más tarde.',
            'The account is locked after too many attempts. Try again later.',
          )
    case 'LICENSE_INVALID':
      return t(
        'La licencia de esta instalación no es válida.',
        'The license of this installation is not valid.',
      )
    case 'NETWORK_UNREACHABLE':
      return t(
        'Sin conexión con el servidor. Revisa que el servicio esté encendido.',
        'No connection to the server. Check that the service is running.',
      )
    case 'VALIDATION_FAILED':
      return t(
        'Revisa el correo y la contraseña: la solicitud no se pudo leer.',
        'Check the email and password: the request could not be read.',
      )
    default:
      return t('No fue posible entrar.', 'Sign-in was not possible.')
  }
}

type Phase = 'credentials' | 'code' | 'enroll' | 'invitation'

// S-14. The directory callback leaves the one-time ticket (or an error code) in the fragment so
// it never reaches the server; the query fallback keeps an older callback working.
function urlSecret(name: string): string | null {
  const fromHash = new URLSearchParams(window.location.hash.replace(/^#/, '')).get(name)

  if (fromHash !== null) {
    return fromHash
  }

  return new URLSearchParams(window.location.search).get(name)
}

export function Login({ onSignedIn }: { onSignedIn: (profile: Profile) => void }) {
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [initialInvitation] = useState(() => new URLSearchParams(window.location.search).get('invitacion'))
  const [phase, setPhase] = useState<Phase>(() => (initialInvitation ? 'invitation' : 'credentials'))
  const [invitationPassword, setInvitationPassword] = useState('')
  const [invitationConfirm, setInvitationConfirm] = useState('')
  const [challenge, setChallenge] = useState('')
  const [ticket, setTicket] = useState('')
  const [enrollment, setEnrollment] = useState<MfaEnrollment | null>(null)
  const [code, setCode] = useState('')
  const [submitting, setSubmitting] = useState(() => urlSecret('oidc_ticket') !== null)
  const [failure, setFailure] = useState<ApiFailure | null>(() => {
    const error = urlSecret('oidc_error')

    return error
      ? new ApiFailure({ code: error, message: '', correlationId: '' })
      : null
  })
  const [directory, setDirectory] = useState(false)

  useEffect(() => {
    if (initialInvitation) {
      window.history.replaceState({}, '', window.location.pathname)
    }
  }, [initialInvitation])

  useEffect(() => {
    let alive = true

    oidcEnabled()
      .then((enabled) => alive && setDirectory(enabled))
      .catch(() => alive && setDirectory(false))

    return () => {
      alive = false
    }
  }, [])

  // The directory returns with a one-time ticket (or an error code) in the fragment. The ticket is
  // exchanged here and removed from the address bar before anything else can read it.
  useEffect(() => {
    const ticket = urlSecret('oidc_ticket')
    const error = urlSecret('oidc_error')

    if (!ticket && !error) {
      return
    }

    window.history.replaceState({}, '', window.location.pathname)

    if (ticket) {
      exchangeOidc(ticket)
        .then((result) => {
          if (result.kind === 'session') {
            onSignedIn(result.profile)
            return
          }

          setChallenge(result.challenge)
          setCode('')
          setPhase('code')
          setSubmitting(false)
        })
        .catch((reason) => {
          setFailure(describeFailure(reason))
          setSubmitting(false)
        })
    }
  }, [onSignedIn])

  async function submitCredentials(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setSubmitting(true)
    setFailure(null)

    try {
      const result = await signIn(email, password)

      if (result.kind === 'session') {
        onSignedIn(result.profile)
        return
      }

      if (result.kind === 'challenge') {
        setChallenge(result.challenge)
        setPhase('code')
        return
      }

      setTicket(result.ticket)
      setPhase('enroll')
      setEnrollment(await enrollMfa(result.ticket))
    } catch (error) {
      setFailure(describeFailure(error))
    } finally {
      setSubmitting(false)
    }
  }

  async function submitInvitation(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()

    if (invitationPassword.length < 12 || invitationPassword !== invitationConfirm) {
      setFailure(
        new ApiFailure({
          code: 'VALIDATION_FAILED',
          message: t(
            'La contraseña es de al menos 12 caracteres y ambos campos deben coincidir.',
            'The password is at least 12 characters and both fields must match.',
          ),
          correlationId: '',
        }),
      )
      return
    }

    setSubmitting(true)
    setFailure(null)

    try {
      const profile = await acceptInvitation(initialInvitation!, invitationPassword)
      onSignedIn(profile)
    } catch (error) {
      setFailure(describeFailure(error))
    } finally {
      setSubmitting(false)
    }
  }

  async function submitCode(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setSubmitting(true)
    setFailure(null)

    try {
      onSignedIn(await verifyMfa(challenge, code))
    } catch (error) {
      setFailure(describeFailure(error))
    } finally {
      setSubmitting(false)
    }
  }

  async function submitEnrollment(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()

    if (!enrollment) {
      return
    }

    setSubmitting(true)
    setFailure(null)

    try {
      await confirmMfa(ticket, enrollment.secret, code)

      // The factor is stored; from here the sign-in is the normal second step. Asking for the
      // password again would lose the challenge, and reusing the confirmation code can miss its
      // window, so the login is restarted and the fresh challenge is shown.
      const result = await signIn(email, password)

      if (result.kind === 'session') {
        onSignedIn(result.profile)
        return
      }

      if (result.kind !== 'challenge') {
        throw new ApiFailure({ code: 'UNEXPECTED_RESPONSE', message: '', correlationId: '' })
      }

      setChallenge(result.challenge)
      setCode('')
      setPhase('code')
    } catch (error) {
      setFailure(describeFailure(error))
    } finally {
      setSubmitting(false)
    }
  }

  function backToCredentials() {
    setPhase('credentials')
    setChallenge('')
    setTicket('')
    setEnrollment(null)
    setCode('')
    setFailure(null)
  }

  return (
    <main className="login">
      <section className="login__sheet" aria-labelledby="login-title">
        <div className="login__switch">
          <LanguageSwitch />
        </div>
        <header className="login__header">
          <p className="mono login__folio">CANTERA</p>
          <h1 id="login-title">
            {phase === 'invitation'
              ? t('Acepta la invitación', 'Accept the invitation')
              : phase === 'enroll'
                ? t('Inscribe tu segundo factor', 'Enroll your second factor')
                : t('Acceso al sistema', 'System sign-in')}
          </h1>
          <p className="meta login__note">
            {phase === 'invitation'
              ? t(
                  'Elige una contraseña de al menos 12 caracteres para activar tu cuenta.',
                  'Choose a password of at least 12 characters to activate your account.',
                )
              : phase === 'credentials'
                ? t(
                    'Usa la cuenta que te entregó el administrador.',
                    'Use the account the administrator gave you.',
                  )
                : phase === 'code'
                  ? t(
                      'Escribe el código de seis dígitos de tu aplicación de autenticación.',
                      'Enter the six-digit code from your authenticator app.',
                    )
                  : t(
                      'Agrega esta cuenta a tu aplicación de autenticación con el secreto de abajo; se muestra una sola vez.',
                      'Add this account to your authenticator app with the secret below; it is shown once.',
                    )}
          </p>
        </header>

        {failure ? <ErrorNotice failure={failure} message={describe(failure)} /> : null}

        {phase === 'invitation' ? (
          <form className="login__form" onSubmit={submitInvitation} noValidate>
            <Field
              label={t('Contraseña', 'Password')}
              type="password"
              value={invitationPassword}
              onChange={setInvitationPassword}
              autoComplete="new-password"
              disabled={submitting}
            />
            <Field
              label={t('Repite la contraseña', 'Repeat the password')}
              type="password"
              value={invitationConfirm}
              onChange={setInvitationConfirm}
              autoComplete="new-password"
              disabled={submitting}
            />
            <Button type="submit" loading={submitting}>
              {t('Activar la cuenta', 'Activate the account')}
            </Button>
          </form>
        ) : null}

        {phase === 'credentials' ? (
          <form className="login__form" onSubmit={submitCredentials} noValidate>
            <Field
              label={t('Correo corporativo', 'Company email')}
              type="email"
              value={email}
              onChange={setEmail}
              autoComplete="username"
              disabled={submitting}
            />
            <Field
              label={t('Contraseña', 'Password')}
              type="password"
              value={password}
              onChange={setPassword}
              autoComplete="current-password"
              disabled={submitting}
            />
            <Button type="submit" loading={submitting}>
              {t('Entrar', 'Sign in')}
            </Button>
          </form>
        ) : null}

        {phase === 'credentials' && directory ? (
          <Button
            variant="quiet"
            onClick={() =>
              window.location.assign(
                `/api/v1/auth/oidc/start?origin=${encodeURIComponent(window.location.origin)}`,
              )
            }
          >
            {t('Acceso con el directorio', 'Sign in with the directory')}
          </Button>
        ) : null}

        {phase === 'code' ? (
          <form className="login__form" onSubmit={submitCode} noValidate>
            <Field
              label={t('Código de verificación', 'Verification code')}
              type="text"
              value={code}
              onChange={setCode}
              autoComplete="one-time-code"
              disabled={submitting}
            />
            <Button type="submit" loading={submitting}>
              {t('Verificar el código', 'Verify the code')}
            </Button>
            <Button variant="quiet" onClick={backToCredentials} disabled={submitting}>
              {t('Volver', 'Back')}
            </Button>
          </form>
        ) : null}

        {phase === 'enroll' ? (
          <form className="login__form" onSubmit={submitEnrollment} noValidate>
            {enrollment ? (
              <>
                <div className="field">
                  <p className="field__label">{t('Secreto de inscripción', 'Enrollment secret')}</p>
                  <p className="mono login__secret">{enrollment.secret}</p>
                  <p className="meta">
                    {t('Ábrelo en la aplicación o usa el enlace:', 'Open it in the app or use the link:')}{' '}
                    <span className="mono login__secret">{enrollment.otpauthUri}</span>
                  </p>
                </div>
                <Field
                  label={t('Código de verificación', 'Verification code')}
                  type="text"
                  value={code}
                  onChange={setCode}
                  autoComplete="one-time-code"
                  disabled={submitting}
                />
                <Button type="submit" loading={submitting} disabled={code.length === 0}>
                  {t('Confirmar y entrar', 'Confirm and sign in')}
                </Button>
              </>
            ) : (
              <p className="meta">{t('Preparando el secreto de inscripción…', 'Preparing the enrollment secret…')}</p>
            )}
            <Button variant="quiet" onClick={backToCredentials} disabled={submitting}>
              {t('Volver', 'Back')}
            </Button>
          </form>
        ) : null}
      </section>
    </main>
  )
}

function describeFailure(error: unknown): ApiFailure {
  return error instanceof ApiFailure
    ? error
    : new ApiFailure({
        code: 'UNEXPECTED_RESPONSE',
        message: '',
        correlationId: '',
      })
}
