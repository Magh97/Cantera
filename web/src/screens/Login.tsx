import { useState, type FormEvent } from 'react'
import { ApiFailure } from '../api/client'
import { signIn, type Profile } from '../api/session'
import { Button } from '../components/Button'
import { ErrorNotice } from '../components/ErrorNotice'
import { Field } from '../components/Field'
import { unlockAt } from '../i18n/labels'

/**
 * UI.md section 2: idle, submitting, INVALID_CREDENTIALS, ACCOUNT_LOCKED with the exact
 * unlock minute, LICENSE_INVALID. The API speaks in codes; the interface translates them
 * and keeps the code visible underneath.
 */
function describe(failure: ApiFailure): string {
  switch (failure.code) {
    case 'INVALID_CREDENTIALS':
      return 'El correo o la contraseña no coinciden.'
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

export function Login({ onSignedIn }: { onSignedIn: (profile: Profile) => void }) {
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [submitting, setSubmitting] = useState(false)
  const [failure, setFailure] = useState<ApiFailure | null>(null)

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setSubmitting(true)
    setFailure(null)

    try {
      onSignedIn(await signIn(email, password))
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : new ApiFailure({
        code: 'UNEXPECTED_RESPONSE',
        message: '',
        correlationId: '',
      }))
    } finally {
      setSubmitting(false)
    }
  }

  return (
    <main className="login">
      <section className="login__sheet" aria-labelledby="login-title">
        <header className="login__header">
          <p className="mono login__folio">CANTERA</p>
          <h1 id="login-title">Acceso al sistema</h1>
          <p className="meta login__note">Usa la cuenta que te entregó el administrador.</p>
        </header>

        {failure ? <ErrorNotice failure={failure} message={describe(failure)} /> : null}

        <form className="login__form" onSubmit={submit} noValidate>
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
      </section>
    </main>
  )
}
