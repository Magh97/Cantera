const roles: Record<string, string> = {
  requester: 'Solicitante',
  recruiter: 'Reclutador',
  approver: 'Aprobador',
  direction: 'Dirección',
  administrator: 'Administrador',
}

/** The API stores keys in English; the interface speaks Spanish. One map, one place. */
export function roleLabel(key: string): string {
  return roles[key] ?? key
}

/** 14:35, es-MX, because the lockout message states the exact unlock minute. */
export function clock(instant: Date): string {
  return new Intl.DateTimeFormat('es-MX', { hour: '2-digit', minute: '2-digit' }).format(instant)
}

export function unlockAt(retryAfterSeconds: number): string {
  return clock(new Date(Date.now() + retryAfterSeconds * 1000))
}

/**
 * Money arrives as a string with four decimals. The screen shows it with two, grouped and with
 * tabular numerals, because a column of salaries that does not align is a column nobody scans.
 */
export function money(value: string, currency = 'MXN'): string {
  const amount = Number.parseFloat(value)

  if (!Number.isFinite(amount)) {
    return value
  }

  const symbol = currency === 'MXN' ? '$' : `${currency} `

  return `${symbol}${amount.toLocaleString('es-MX', {
    minimumFractionDigits: 2,
    maximumFractionDigits: 2,
  })}`
}
