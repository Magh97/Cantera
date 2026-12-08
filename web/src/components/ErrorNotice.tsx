import { useState } from 'react'
import { ApiFailure } from '../api/client'
import { t } from '../i18n/language'

/**
 * The error display the shell specifies: the message the user can act on, the API code as
 * a secondary line, and the correlation id behind a copy button. Never a generic sentence:
 * a generic error is a support ticket with the useful part removed.
 */
export function ErrorNotice({ failure, message }: { failure: ApiFailure; message: string }) {
  const [copied, setCopied] = useState(false)

  async function copyCorrelationId() {
    try {
      await navigator.clipboard.writeText(failure.correlationId)
      setCopied(true)
      window.setTimeout(() => setCopied(false), 2000)
    } catch {
      setCopied(false)
    }
  }

  return (
    <div className="notice" role="alert">
      <p className="notice__message">{message}</p>
      <p className="notice__code mono">{failure.code}</p>
      {failure.correlationId ? (
        <p className="notice__correlation">
          <code>{failure.correlationId}</code>
          <button
            type="button"
            className="notice__copy"
            onClick={copyCorrelationId}
            aria-label={t('Copiar correlación', 'Copy correlation id')}
          >
            {copied ? t('Copiada', 'Copied') : t('Copiar', 'Copy')}
          </button>
        </p>
      ) : null}
    </div>
  )
}
