import { apiRequest } from './client'

export type RequestKind = 'new' | 'replacement' | 'temporary' | 'extension' | 'termination'

export interface RequestView {
  id: string
  folio: string
  kind: RequestKind
  status: string
  unitId: string
  templateId: string
  positionId: string
  headcount: number
  targetStartDate: string | null
  justification: string
  budgetMonthly: string
  fundingSource: string
  replacesEmployeeId: string | null
  onBehalfOfEmployeeId: string | null
  temporaryEndDate: string | null
  extendsRequestId: string | null
  terminatesEmployeeId: string | null
  terminationDate: string | null
  terminationKind: string | null
  scheduledAt: string | null
  sentAt: string | null
  approvalRound: number
  requesterId: string
  createdAt: string
}

export interface CreateRequest {
  kind: RequestKind
  positionId?: string
  templateId: string
  headcount: number
  targetStartDate?: string
  temporaryEndDate?: string
  extendsRequestId?: string
  terminatesEmployeeId?: string
  terminationDate?: string
  terminationKind?: 'voluntary' | 'involuntary'
  justification: string
  budgetMonthly: string
  fundingSource: string
  replacesEmployeeId?: string
  onBehalfOfEmployeeId?: string
}

export interface ApprovalView {
  round: number
  level: number
  decision: 'approved' | 'rejected'
  reason: string | null
  actorId: string | null
  actorName: string | null
  roleAtDecision: string
  decidedAt: string
}

export interface ExpectedApprover {
  level: number
  basis: 'manager' | 'approver' | 'direction' | 'fixed' | 'automatic'
  employeeId: string | null
  email: string | null
  name: string
  userId: string | null
}

export interface OnBehalfOfView {
  employeeId: string
  name: string
  managerName: string | null
}

export interface RequestDetail {
  request: RequestView
  approvals: ApprovalView[]
  chain: ExpectedApprover[]
  onBehalfOf: OnBehalfOfView | null
  requesterName: string | null
  vacancyId: string | null
}

export interface RequestListItem {
  request: RequestView
  level: number | null
  waitingFor: ExpectedApprover | null
  canDecide: boolean
}

export interface RequestSummary {
  all: number
  awaitingMe: number
}

export interface Decision {
  decision: 'approved' | 'rejected'
  level: number
  reason?: string
}

export function listRequests(
  token: string,
  awaitingMe: boolean,
  skip = 0,
  take = 200,
  cursor?: string,
): Promise<RequestListItem[]> {
  const query = new URLSearchParams()

  if (awaitingMe) query.set('awaitingMe', 'true')
  if (cursor) query.set('cursor', cursor)
  else if (skip > 0) query.set('skip', String(skip))
  if (take !== 200) query.set('take', String(take))

  const suffix = query.size > 0 ? `?${query.toString()}` : ''
  return apiRequest<RequestListItem[]>(`/requests${suffix}`, { token })
}

/** The two counts the inbox tabs print, without loading both pages. */
export function requestSummary(token: string): Promise<RequestSummary> {
  return apiRequest<RequestSummary>('/requests/summary', { token })
}

export function decideRequest(token: string, id: string, body: Decision): Promise<RequestDetail> {
  return apiRequest<RequestDetail>(`/requests/${id}/decision`, { method: 'POST', body, token })
}

export function createRequest(token: string, body: CreateRequest): Promise<RequestView> {
  return apiRequest<RequestView>('/requests', { method: 'POST', body, token })
}

export function submitRequest(token: string, id: string, sendAt?: string): Promise<RequestView> {
  return apiRequest<RequestView>(`/requests/${id}/submit`, {
    method: 'POST',
    body: sendAt ? { sendAt } : {},
    token,
  })
}

export function cancelRequestSchedule(token: string, id: string): Promise<RequestView> {
  return apiRequest<RequestView>(`/requests/${id}/schedule`, { method: 'DELETE', token })
}

/** V2-078. Withdraw an approved departure still ahead. */
export function cancelTermination(
  token: string,
  id: string,
  reason: string,
): Promise<{ requestStatus: string }> {
  return apiRequest(`/requests/${id}/termination/cancel`, {
    method: 'POST',
    body: { reason },
    token,
  })
}

/** V2-079. Move an approved departure to another day. */
export function rescheduleTermination(
  token: string,
  id: string,
  date: string,
  reason: string,
): Promise<{ requestStatus: string }> {
  return apiRequest(`/requests/${id}/termination/reschedule`, {
    method: 'POST',
    body: { date, reason },
    token,
  })
}

export function getRequest(token: string, id: string): Promise<RequestDetail> {
  return apiRequest<RequestDetail>(`/requests/${id}`, { token })
}
