import { apiRequest } from './client'

/** AUD-02. The list carries no snapshots: they only travel with the entry that was opened. */
export interface AuditEntry {
  id: string
  actorId: string | null
  actorRole: string | null
  entity: string
  entityId: string | null
  action: string
  reason: string | null
  correlationId: string
  occurredAt: string
}

/** AUD-04. The before and after snapshots arrive as JSON text, one column each. */
export interface AuditDetail extends AuditEntry {
  before: string | null
  after: string | null
  ipAddress: string | null
}

export interface AuditFilter {
  actorId?: string
  entity?: string
  entityId?: string
  from?: string
  to?: string
  take?: number
  skip?: number
  /** The id of the last entry of the previous page; the API seeks after its (occurredAt, id). */
  cursor?: string
}

export interface AccountOption {
  id: string
  email: string
  fullName: string
}

interface PagedAccounts {
  items: AccountOption[]
  total: number
}

export function queryAudit(token: string, filter: AuditFilter): Promise<AuditEntry[]> {
  const query = new URLSearchParams()

  if (filter.actorId) query.set('actorId', filter.actorId)
  if (filter.entity) query.set('entity', filter.entity)
  if (filter.entityId) query.set('entityId', filter.entityId)
  if (filter.from) query.set('from', filter.from)
  if (filter.to) query.set('to', filter.to)
  if (filter.take) query.set('take', String(filter.take))
  if (filter.skip) query.set('skip', String(filter.skip))
  if (filter.cursor) query.set('cursor', filter.cursor)

  const suffix = query.size > 0 ? `?${query.toString()}` : ''
  return apiRequest<AuditEntry[]>(`/audit${suffix}`, { token })
}

export function readAudit(token: string, id: string): Promise<AuditDetail> {
  return apiRequest<AuditDetail>(`/audit/${id}`, { token })
}

/** The actor filter needs a person, not a GUID; the account list supplies the labels. */
export async function listAccounts(token: string): Promise<AccountOption[]> {
  const page = await apiRequest<PagedAccounts>('/users?page=1&size=200', { token })
  return page.items
}

/** A day input is a calendar day; the API filters by instant, so each end becomes one. */
export function startOfDay(date: string): string {
  return new Date(`${date}T00:00:00`).toISOString()
}

export function endOfDay(date: string): string {
  return new Date(`${date}T23:59:59.999`).toISOString()
}
