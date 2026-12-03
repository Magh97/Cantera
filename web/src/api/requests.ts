import { apiRequest } from './client'

export type RequestKind = 'new' | 'replacement'

export interface RequestView {
  id: string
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
  actorId: string
  actorName: string
  roleAtDecision: string
  decidedAt: string
}

export interface ExpectedApprover {
  level: number
  basis: 'manager' | 'approver' | 'direction'
  employeeId: string | null
  email: string | null
  name: string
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

export interface Decision {
  decision: 'approved' | 'rejected'
  level: number
  reason?: string
}

export function listRequests(token: string, awaitingMe: boolean): Promise<RequestListItem[]> {
  return apiRequest<RequestListItem[]>(`/requests${awaitingMe ? '?awaitingMe=true' : ''}`, { token })
}

export function decideRequest(token: string, id: string, body: Decision): Promise<RequestDetail> {
  return apiRequest<RequestDetail>(`/requests/${id}/decision`, { method: 'POST', body, token })
}

export function createRequest(token: string, body: CreateRequest): Promise<RequestView> {
  return apiRequest<RequestView>('/requests', { method: 'POST', body, token })
}

export function submitRequest(token: string, id: string): Promise<RequestView> {
  return apiRequest<RequestView>(`/requests/${id}/submit`, { method: 'POST', body: {}, token })
}

export function getRequest(token: string, id: string): Promise<RequestDetail> {
  return apiRequest<RequestDetail>(`/requests/${id}`, { token })
}
