import { useId, type Ref } from 'react'

interface FieldProps {
  label: string
  type: 'text' | 'email' | 'password' | 'date'
  value: string
  onChange: (value: string) => void
  autoComplete: string
  error?: string
  disabled?: boolean
  inputRef?: Ref<HTMLInputElement>
}

/**
 * Label above, help below, error replaces help. Never a placeholder as label, and the
 * error is linked with aria-describedby so a screen reader reads it with the field.
 */
export function Field({ label, type, value, onChange, autoComplete, error, disabled, inputRef }: FieldProps) {
  const id = useId()
  const describedBy = `${id}-help`

  return (
    <div className="field">
      <label className="field__label" htmlFor={id}>
        {label}
      </label>
      <input
        ref={inputRef}
        id={id}
        className="field__input"
        type={type}
        value={value}
        onChange={(event) => onChange(event.target.value)}
        autoComplete={autoComplete}
        aria-invalid={error ? true : undefined}
        aria-describedby={error ? describedBy : undefined}
        disabled={disabled}
        required
      />
      {error ? (
        <p className="field__error" id={describedBy}>
          {error}
        </p>
      ) : null}
    </div>
  )
}

