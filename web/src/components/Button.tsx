import type { ButtonHTMLAttributes } from 'react'

interface ButtonProps extends ButtonHTMLAttributes<HTMLButtonElement> {
  /** Loading keeps the label and disables the button; the bar underneath is the only motion. */
  loading?: boolean
  variant?: 'primary' | 'quiet'
}

export function Button({ loading = false, variant = 'primary', children, ...rest }: ButtonProps) {
  return (
    <button
      {...rest}
      className={`button button--${variant}`}
      disabled={rest.disabled || loading}
      aria-busy={loading || undefined}
      type={rest.type ?? 'button'}
    >
      <span className="button__label">{children}</span>
      {loading ? <span className="button__progress" aria-hidden="true" /> : null}
    </button>
  )
}
