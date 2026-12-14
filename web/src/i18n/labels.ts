import { language, pick } from './language'

/** The locale the formatters read: es-MX while the interface speaks Spanish, en-US in English. */
const locale = language === 'en' ? 'en-US' : 'es-MX'

const roles: Record<string, string> = {
  requester: pick('Solicitante', 'Requester'),
  recruiter: pick('Reclutador', 'Recruiter'),
  approver: pick('Aprobador', 'Approver'),
  direction: pick('Dirección', 'Management'),
  administrator: pick('Administrador', 'Administrator'),
  rh_manager: pick('Gerente de RH', 'HR Manager'),
  manager: pick('Jefatura directa', 'Direct manager'),
  fixed: pick('Aprobador fijo', 'Fixed approver'),
  client: pick('Cliente', 'Client'),
  automatic: pick('Automático', 'Automatic'),
}

/** The API stores keys in English; the interface speaks Spanish. One map, one place. */
export function roleLabel(key: string): string {
  return roles[key] ?? key
}

/** 14:35, es-MX, because the lockout message states the exact unlock minute. */
export function clock(instant: Date): string {
  return new Intl.DateTimeFormat(locale, { hour: '2-digit', minute: '2-digit' }).format(instant)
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
  draft: pick('Borrador', 'Draft'),
  pending_approval: pick('Pendiente', 'Pending'),
  approved: pick('Aprobada', 'Approved'),
  rejected: pick('Rechazada', 'Rejected'),
  cancelled: pick('Cancelada', 'Cancelled'),
  filled: pick('Cubierta', 'Filled'),
}

export function requestState(key: string): string {
  return requestStates[key] ?? key
}

/** V2-050. The five request kinds in the screen's words. */
const requestKinds: Record<string, string> = {
  new: pick('Plaza nueva', 'New position'),
  replacement: pick('Reemplazo', 'Replacement'),
  temporary: pick('Temporal', 'Temporary'),
  extension: pick('Extensión', 'Extension'),
  termination: pick('Baja', 'Termination'),
}

export function requestKind(key: string): string {
  return requestKinds[key] ?? key
}

/** The vacancy states, in the screen's words. "closed_filled" is two words for a reason. */
const vacancyStates: Record<string, string> = {
  open: pick('Abierta', 'Open'),
  paused: pick('En pausa', 'Paused'),
  closed_filled: pick('Cubierta', 'Filled'),
  closed_abandoned: pick('Cerrada sin cubrir', 'Closed unfilled'),
}

export function vacancyState(key: string): string {
  return vacancyStates[key] ?? key
}

/** OFF-04. An offer is a draft until it is extended, and then it ends one way or the other. */
const offerStates: Record<string, string> = {
  draft: pick('Borrador', 'Draft'),
  extended: pick('Extendida', 'Extended'),
  accepted: pick('Aceptada', 'Accepted'),
  declined: pick('Rechazada', 'Declined'),
  expired: pick('Vencida', 'Expired'),
}

export function offerState(key: string): string {
  return offerStates[key] ?? key
}

/** V2-063. The finalist states, shared by the comparison, the ficha and the portal. */
const finalistStates: Record<string, string> = {
  proposed: pick('Propuesto', 'Proposed'),
  confirmed: pick('Confirmado', 'Confirmed'),
  validated: pick('Validado', 'Validated'),
  rejected: pick('Rechazado', 'Rejected'),
  contracted: pick('Contratado', 'Contracted'),
}

export function finalistState(key: string): string {
  return finalistStates[key] ?? key
}

/** The four contract types the API accepts, in the screen's words. */
const contractTypes: Record<string, string> = {
  permanent: pick('Permanente', 'Permanent'),
  temporary: pick('Temporal', 'Temporary'),
  internship: pick('Prácticas', 'Internship'),
  other: pick('Otro', 'Other'),
}

export function contractTypeLabel(key: string): string {
  return contractTypes[key] ?? key
}

/** CVS-07. What happened to a receipt, in the queue's words. */
const intakeStates: Record<string, string> = {
  unrouted: pick('Sin enrutar', 'Unrouted'),
  routed: pick('Enrutada', 'Routed'),
  rejected: pick('Rechazada', 'Rejected'),
  duplicate: pick('Duplicada', 'Duplicate'),
}

export function intakeState(key: string): string {
  return intakeStates[key] ?? key
}

/** CAN-08. What happened, in the timeline's words. An unknown kind is shown as it came. */
const candidateEvents: Record<string, string> = {
  created: pick('Alta del candidato', 'Candidate created'),
  merged: pick('Fusión de dos registros', 'Two records merged'),
  contact_updated: pick('Datos de contacto actualizados', 'Contact details updated'),
  screened: pick('Filtro registrado', 'Screening recorded'),
  note: pick('Nota', 'Note'),
  rejected: pick('Postulación rechazada', 'Application rejected'),
  reopened: pick('Postulación reabierta', 'Application reopened'),
  stage_moved: pick('Cambio de etapa', 'Stage changed'),
  finalist_rejected: pick('Finalista rechazado', 'Finalist rejected'),
}

export function candidateEventLabel(key: string): string {
  return candidateEvents[key] ?? key
}

const applicationStates: Record<string, string> = {
  active: pick('Activa', 'Active'),
  closed: pick('Cerrada', 'Closed'),
}

export function applicationState(key: string): string {
  return applicationStates[key] ?? key
}

/** The eight pipeline stages, with the database name as the fallback for a custom key. */
const stageNames: Record<string, string> = {
  received: pick('Recepción', 'Received'),
  screening: pick('Filtro', 'Screening'),
  interview: pick('Entrevista', 'Interview'),
  finalist: pick('Finalista', 'Finalist'),
  offer: pick('Oferta', 'Offer'),
  hired: pick('Contratado', 'Hired'),
  rejected: pick('Rechazado', 'Rejected'),
  withdrawn: pick('Retirado', 'Withdrawn'),
}

export function stageLabel(key: string, fallback: string): string {
  return stageNames[key] ?? fallback
}

const screeningResults: Record<string, string> = {
  passed: pick('Aprobado', 'Passed'),
  failed: pick('Rechazado', 'Failed'),
  unknown: pick('Por revisar', 'To review'),
}

export function screeningResult(key: string | null): string | null {
  return key === null ? null : (screeningResults[key] ?? key)
}

/** PIP-07. The six seeded reasons; a tenant may add more, and an unknown key shows as itself. */
export const rejectionReasons: { key: string; label: string }[] = [
  { key: 'insufficient_profile', label: pick('Perfil insuficiente', 'Insufficient profile') },
  { key: 'salary_expectation', label: pick('Expectativa salarial', 'Salary expectation') },
  { key: 'no_response', label: pick('Sin respuesta', 'No response') },
  { key: 'no_show', label: pick('No se presentó', 'Did not show') },
  { key: 'process_closed', label: pick('Proceso cerrado', 'Process closed') },
  { key: 'other', label: pick('Otro', 'Other') },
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

  return new Intl.DateTimeFormat(locale, {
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
    : new Intl.DateTimeFormat(locale, {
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
    return `${kilobytes.toLocaleString(locale, { maximumFractionDigits: 0 })} KB`
  }

  const megabytes = kilobytes / 1024
  return `${megabytes.toLocaleString(locale, { maximumFractionDigits: 1 })} MB`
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

  return `${symbol}${amount.toLocaleString(locale, {
    minimumFractionDigits: 2,
    maximumFractionDigits: 2,
  })}`
}
