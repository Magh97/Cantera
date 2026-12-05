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
import { unlockAt } from '../i18n/labels'

/**
 * UI.md section 2 and IAM-09: idle, submitting, INVALID_CREDENTIALS, ACCOUNT_LOCKED with the exact
 * unlock minute, LICENSE_INVALID, and the second step — a code for an account that has a factor, or
 * the one-time secret for an administrator who does not. The API speaks in codes; the interface
 * translates them and keeps the code visible underneath.
 */
function describe(failure: ApiFailure): string {
  switch (failure.code) {
    case 'INVALID_CREDENTIALS':
      return 'El correo o la contraseña no coinciden.'
    case 'MFA_CODE_INVALID':
      return 'El código no es válido o ya venció. Vuelve a leerlo en tu aplicación.'
    case 'INVITATION_INVALID':
      return 'La invitación no es válida o ya venció. Pide una nueva.'
    case 'OIDC_ACCOUNT_NOT_FOUND':
      return 'El directorio no corresponde a una cuenta de esta instalación.'
    case 'OIDC_STATE_INVALID':
      return 'El intento del directorio venció. Vuelve a intentarlo.'
    case 'OIDC_TICKET_INVALID':
      return 'El acceso del directorio venció. Vuelve a entrar.'
    case 'OIDC_NOT_CONFIGURED':
      return 'Esta instalación no tiene directorio configurado.'
    case 'OIDC_PROVIDER_ERROR':
      return 'El directorio no respondió. Intenta más tarde.'
    case 'ACCOUNT_LOCKED':
      return failure.retryAfterSeconds
        ? `La cuenta está bloqueada. Se desbloquea a las ${unlockAt(failure.retryAfterSeconds)}.`
        : 'La cuenta está bloqueada por demasiados intentos. Intenta de nuevo más tarde.'
    case 'LICENSE_INVALID':
      return 'La licencia de esta instalación no es válida.'
    case 'NETWORK_UNREACHABLE':
      return 'Sin conexión con el servidor. Revisa que el servicio esté encendido.'
    case 'VALIDATION_FAILED':
      return 'Revisa el correo y la contraseña: la solicitud no se pudo leer.'
    default:
      return 'No fue posible entrar.'
  }
}

type Phase = 'credentials' | 'code' | 'enroll' | 'invitation'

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
  const [submitting, setSubmitting] = useState(
    () => new URLSearchParams(window.location.search).has('oidc_ticket'),
  )
  const [failure, setFailure] = useState<ApiFailure | null>(() => {
    const error = new URLSearchParams(window.location.search).get('oidc_error')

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

  // The directory returns with a one-time ticket (or an error code) in the URL. The ticket is
  // exchanged here and removed from the address bar before anything else can read it.
  useEffect(() => {
    const params = new URLSearchParams(window.location.search)
    const ticket = params.get('oidc_ticket')
    const error = params.get('oidc_error')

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
          message: 'The password is at least 12 characters and both fields must match.',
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
        <header className="login__header">
          <p className="mono login__folio">CANTERA</p>
          <h1 id="login-title">
            {phase === 'invitation'
              ? 'Acepta la invitación'
              : phase === 'enroll'
                ? 'Inscribe tu segundo factor'
                : 'Acceso al sistema'}
          </h1>
          <p className="meta login__note">
            {phase === 'invitation'
              ? 'Elige una contraseña de al menos 12 caracteres para activar tu cuenta.'
              : phase === 'credentials'
                ? 'Usa la cuenta que te entregó el administrador.'
                : phase === 'code'
                  ? 'Escribe el código de seis dígitos de tu aplicación de autenticación.'
                  : 'Agrega esta cuenta a tu aplicación de autenticación con el secreto de abajo; se muestra una sola vez.'}
          </p>
        </header>

        {failure ? <ErrorNotice failure={failure} message={describe(failure)} /> : null}

        {phase === 'invitation' ? (
          <form className="login__form" onSubmit={submitInvitation} noValidate>
            <Field
              label="Contraseña"
              type="password"
              value={invitationPassword}
              onChange={setInvitationPassword}
              autoComplete="new-password"
              disabled={submitting}
            />
            <Field
              label="Repite la contraseña"
              type="password"
              value={invitationConfirm}
              onChange={setInvitationConfirm}
              autoComplete="new-password"
              disabled={submitting}
            />
            <Button type="submit" loading={submitting}>
              Activar la cuenta
            </Button>
          </form>
        ) : null}

        {phase === 'credentials' ? (
          <form className="login__form" onSubmit={submitCredentials} noValidate>
            <Field
              label="Correo corporativo"
              type="email"
              value={email}
              onChange={setEmail}
              autoComplete="username"
              disabled={submitting}
            />
            <Field
              label="Contraseña"
              type="password"
              value={password}
              onChange={setPassword}
              autoComplete="current-password"
              disabled={submitting}
            />
            <Button type="submit" loading={submitting}>
              Entrar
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
            Acceso con el directorio
          </Button>
        ) : null}

        {phase === 'code' ? (
          <form className="login__form" onSubmit={submitCode} noValidate>
            <Field
              label="Código de verificación"
              type="text"
              value={code}
              onChange={setCode}
              autoComplete="one-time-code"
              disabled={submitting}
            />
            <Button type="submit" loading={submitting}>
              Verificar el código
            </Button>
            <Button variant="quiet" onClick={backToCredentials} disabled={submitting}>
              Volver
            </Button>
          </form>
        ) : null}

        {phase === 'enroll' ? (
          <form className="login__form" onSubmit={submitEnrollment} noValidate>
            {enrollment ? (
              <>
                <div className="field">
                  <p className="field__label">Secreto de inscripción</p>
                  <p className="mono login__secret">{enrollment.secret}</p>
                  <p className="meta">
                    Ábrelo en la aplicación o usa el enlace:{' '}
                    <span className="mono login__secret">{enrollment.otpauthUri}</span>
                  </p>
                </div>
                <Field
                  label="Código de verificación"
                  type="text"
                  value={code}
                  onChange={setCode}
                  autoComplete="one-time-code"
                  disabled={submitting}
                />
                <Button type="submit" loading={submitting} disabled={code.length === 0}>
                  Confirmar y entrar
                </Button>
              </>
            ) : (
              <p className="meta">Preparando el secreto de inscripción…</p>
            )}
            <Button variant="quiet" onClick={backToCredentials} disabled={submitting}>
              Volver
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
