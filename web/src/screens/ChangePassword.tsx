import { useState, type FormEvent } from 'react'
import { ApiFailure } from '../api/client'
import { changePassword, signOut, type Profile } from '../api/session'
import { Button } from '../components/Button'
import { ErrorNotice } from '../components/ErrorNotice'
import { Field } from '../components/Field'
import { LanguageSwitch } from '../components/LanguageSwitch'
import { unlockAt } from '../i18n/labels'
import { t } from '../i18n/language'

/**
 * S-08. An account created by an administrator or whose password was reset carries a temporary
 * credential: the API refuses every business route with PASSWORD_CHANGE_REQUIRED until it is
 * replaced, and this sheet is the only thing between the person and the rest of the system.
 */
function describe(failure: ApiFailure): string {
  switch (failure.code) {
    case 'INVALID_CREDENTIALS':
      return t('La contraseña actual no coincide.', 'The current password does not match.')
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
    case 'VALIDATION_FAILED':
      return t(
        'La nueva contraseña debe tener entre 12 y 128 caracteres y ser distinta de la actual.',
        'The new password must be between 12 and 128 characters and differ from the current one.',
      )
    case 'NETWORK_UNREACHABLE':
      return t(
        'Sin conexión con el servidor. Revisa que el servicio esté encendido.',
        'No connection to the server. Check that the service is running.',
      )
    default:
      return t('No fue posible cambiar la contraseña.', 'The password could not be changed.')
  }
}

interface ChangePasswordProps {
  profile: Profile
  onChanged: (profile: Profile) => void
  onSignedOut: () => void
}

export function ChangePassword({ profile, onChanged, onSignedOut }: ChangePasswordProps) {
  const [current, setCurrent] = useState('')
  const [next, setNext] = useState('')
  const [confirm, setConfirm] = useState('')
  const [submitting, setSubmitting] = useState(false)
  const [failure, setFailure] = useState<ApiFailure | null>(null)

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()

    if (next.length < 12 || next.length > 128) {
      setFailure(
        new ApiFailure({
          code: 'VALIDATION_FAILED',
          message: t(
            'La nueva contraseña debe tener entre 12 y 128 caracteres.',
            'The new password must be between 12 and 128 characters.',
          ),
          correlationId: '',
        }),
      )
      return
    }

    if (next !== confirm) {
      setFailure(
        new ApiFailure({
          code: 'VALIDATION_FAILED',
          message: t('Las dos contraseñas no coinciden.', 'The two passwords do not match.'),
          correlationId: '',
        }),
      )
      return
    }

    setSubmitting(true)
    setFailure(null)

    try {
      onChanged(await changePassword(current, next))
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

  async function leave() {
    await signOut().catch(() => undefined)
    onSignedOut()
  }

  return (
    <main className="login">
      <section className="login__sheet" aria-labelledby="change-password-title">
        <div className="login__switch">
          <LanguageSwitch />
        </div>
        <header className="login__header">
          <p className="mono login__folio">CANTERA</p>
          <h1 id="change-password-title">
            {t('Cambia tu contraseña', 'Change your password')}
          </h1>
          <p className="meta login__note">
            {t(
              `La cuenta ${profile.email} usa una contraseña temporal. Elige una propia de al menos 12 caracteres para continuar.`,
              `The account ${profile.email} uses a temporary password. Choose your own of at least 12 characters to continue.`,
            )}
          </p>
        </header>

        {failure ? <ErrorNotice failure={failure} message={describe(failure)} /> : null}

        <form className="login__form" onSubmit={submit} noValidate>
          <Field
            label={t('Contraseña actual', 'Current password')}
            type="password"
            value={current}
            onChange={setCurrent}
            autoComplete="current-password"
            disabled={submitting}
          />
          <Field
            label={t('Nueva contraseña', 'New password')}
            type="password"
            value={next}
            onChange={setNext}
            autoComplete="new-password"
            disabled={submitting}
          />
          <Field
            label={t('Repite la nueva contraseña', 'Repeat the new password')}
            type="password"
            value={confirm}
            onChange={setConfirm}
            autoComplete="new-password"
            disabled={submitting}
          />
          <Button type="submit" loading={submitting}>
            {t('Cambiar contraseña', 'Change password')}
          </Button>
          <Button type="button" variant="quiet" onClick={leave} disabled={submitting}>
            {t('Cerrar sesión', 'Sign out')}
          </Button>
        </form>
      </section>
    </main>
  )
}
