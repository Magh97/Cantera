const roles: Record<string, string> = {
  requester: 'Solicitante',
  recruiter: 'Reclutador',
  approver: 'Aprobador',
  direction: 'Dirección',
  administrator: 'Administrador',
  rh_manager: 'Gerente de RH',
  manager: 'Jefatura directa',
  fixed: 'Aprobador fijo',
  client: 'Cliente',
  automatic: 'Automático',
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
 * The state travels as the schema's word; the screen speaks Spanish. One map, and the paper's
 * word for an unknown state is the word itself — a status nobody translated is a status to fix,
 * not to hide.
 */
const requestStates: Record<string, string> = {
  draft: 'Borrador',
  pending_approval: 'Pendiente',
  approved: 'Aprobada',
  rejected: 'Rechazada',
  cancelled: 'Cancelada',
  filled: 'Cubierta',
}

export function requestState(key: string): string {
  return requestStates[key] ?? key
}

/** V2-050. The five request kinds in the screen's words. */
const requestKinds: Record<string, string> = {
  new: 'Plaza nueva',
  replacement: 'Reemplazo',
  temporary: 'Temporal',
  extension: 'Extensión',
  termination: 'Baja',
}

export function requestKind(key: string): string {
  return requestKinds[key] ?? key
}

/** The vacancy states, in the screen's words. "closed_filled" is two words for a reason. */
const vacancyStates: Record<string, string> = {
  open: 'Abierta',
  paused: 'En pausa',
  closed_filled: 'Cubierta',
  closed_abandoned: 'Cerrada sin cubrir',
}

export function vacancyState(key: string): string {
  return vacancyStates[key] ?? key
}

/** OFF-04. An offer is a draft until it is extended, and then it ends one way or the other. */
const offerStates: Record<string, string> = {
  draft: 'Borrador',
  extended: 'Extendida',
  accepted: 'Aceptada',
  declined: 'Rechazada',
  expired: 'Vencida',
}

export function offerState(key: string): string {
  return offerStates[key] ?? key
}

/** V2-063. The finalist states, shared by the comparison, the ficha and the portal. */
const finalistStates: Record<string, string> = {
  proposed: 'Propuesto',
  confirmed: 'Confirmado',
  validated: 'Validado',
  rejected: 'Rechazado',
  contracted: 'Contratado',
}

export function finalistState(key: string): string {
  return finalistStates[key] ?? key
}

/** The four contract types the API accepts, in the screen's words. */
const contractTypes: Record<string, string> = {
  permanent: 'Permanente',
  temporary: 'Temporal',
  internship: 'Prácticas',
  other: 'Otro',
}

export function contractTypeLabel(key: string): string {
  return contractTypes[key] ?? key
}

/** CVS-07. What happened to a receipt, in the queue's words. */
const intakeStates: Record<string, string> = {
  unrouted: 'Sin enrutar',
  routed: 'Enrutada',
  rejected: 'Rechazada',
  duplicate: 'Duplicada',
}

export function intakeState(key: string): string {
  return intakeStates[key] ?? key
}

/** CAN-08. What happened, in the timeline's words. An unknown kind is shown as it came. */
const candidateEvents: Record<string, string> = {
  created: 'Alta del candidato',
  merged: 'Fusión de dos registros',
  contact_updated: 'Datos de contacto actualizados',
  screened: 'Filtro registrado',
  note: 'Nota',
  rejected: 'Postulación rechazada',
  reopened: 'Postulación reabierta',
  stage_moved: 'Cambio de etapa',
  finalist_rejected: 'Finalista rechazado',
}

export function candidateEventLabel(key: string): string {
  return candidateEvents[key] ?? key
}

const applicationStates: Record<string, string> = {
  active: 'Activa',
  closed: 'Cerrada',
}

export function applicationState(key: string): string {
  return applicationStates[key] ?? key
}

const screeningResults: Record<string, string> = {
  passed: 'Aprobado',
  failed: 'Rechazado',
  unknown: 'Por revisar',
}

export function screeningResult(key: string | null): string | null {
  return key === null ? null : (screeningResults[key] ?? key)
}

/** PIP-07. The six seeded reasons; a tenant may add more, and an unknown key shows as itself. */
export const rejectionReasons: { key: string; label: string }[] = [
  { key: 'insufficient_profile', label: 'Perfil insuficiente' },
  { key: 'salary_expectation', label: 'Expectativa salarial' },
  { key: 'no_response', label: 'Sin respuesta' },
  { key: 'no_show', label: 'No se presentó' },
  { key: 'process_closed', label: 'Proceso cerrado' },
  { key: 'other', label: 'Otro' },
]

export function rejectionReasonLabel(key: string): string {
  return rejectionReasons.find((reason) => reason.key === key)?.label ?? key
}

/** PIP-03. The declared moves, mirrored from the server so the board never offers a forbidden one. */
const transitions: Record<string, string[]> = {
  received: ['screening', 'withdrawn'],
  screening: ['interview', 'rejected', 'withdrawn'],
  interview: ['finalist', 'rejected', 'withdrawn'],
  finalist: ['offer', 'rejected', 'withdrawn'],
  offer: ['hired', 'rejected', 'withdrawn'],
  hired: [],
  rejected: [],
  withdrawn: [],
}

export function allowedStagesFrom(key: string): string[] {
  return transitions[key] ?? []
}
/** A weighted score arrives as a decimal string; two decimals is how a panel reads it. */
export function scoreText(value: string | null): string | null {
  if (value === null) {
    return null
  }

  const parsed = Number.parseFloat(value)
  return Number.isFinite(parsed) ? parsed.toFixed(2) : value
}

export function daysSince(value: string): number | null {
  const parsed = new Date(value)

  if (Number.isNaN(parsed.getTime())) {
    return null
  }

  return Math.max(0, Math.floor((Date.now() - parsed.getTime()) / 86_400_000))
}

/** A date from the API (`2027-02-01`), read without the UTC shift a bare `new Date` would add. */
export function dateOnly(value: string): string {
  const [year, month, day] = value.split('-').map(Number)

  if (!year || !month || !day) {
    return value
  }

  return new Intl.DateTimeFormat('es-MX', {
    day: '2-digit',
    month: 'short',
    year: 'numeric',
  }).format(new Date(year, month - 1, day))
}

/** A timestamp from the API, read as a person reads it. */
export function dateTime(value: string): string {
  const parsed = new Date(value)

  return Number.isNaN(parsed.getTime())
    ? value
    : new Intl.DateTimeFormat('es-MX', {
        day: '2-digit',
        month: 'short',
        year: 'numeric',
        hour: '2-digit',
        minute: '2-digit',
      }).format(parsed)
}

/** Bytes as a person compares them: 2.4 MB, not 2,411,724. */
export function fileSize(bytes: number): string {
  if (!Number.isFinite(bytes) || bytes < 0) {
    return '—'
  }

  if (bytes < 1024) {
    return `${bytes} B`
  }

  const kilobytes = bytes / 1024
  if (kilobytes < 1024) {
    return `${kilobytes.toLocaleString('es-MX', { maximumFractionDigits: 0 })} KB`
  }

  const megabytes = kilobytes / 1024
  return `${megabytes.toLocaleString('es-MX', { maximumFractionDigits: 1 })} MB`
}

/**
 * The folio a person reads. Not the first characters of the UUID: they are a timestamp, and two
 * records created in the same minute would share it. The last characters are the random ones.
 */
export function folio(id: string): string {
  return id.replace(/-/g, '').slice(-8).toUpperCase()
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
