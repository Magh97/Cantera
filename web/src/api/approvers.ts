import { apiRequest } from './client'

/** V2-045 and V2-046. The fixed approver catalogue the RH manager and the administrator edit. */
export interface RequestApprover {
  id: string
  organizationId: string | null
  organizationName: string | null
  unitId: string | null
  unitName: string | null
  level: number
  userId: string
  userEmail: string
  userFullName: string
  active: boolean
  createdAt: string
}

export interface ApproverAccount {
  id: string
  email: string
  fullName: string
}

export interface RequestApproverInput {
  unitId?: string
  organizationId?: string
  level: number
  userId: string
  active?: boolean
}

export function listRequestApprovers(
  token: string,
  filters: { unitId?: string; organizationId?: string } = {},
): Promise<RequestApprover[]> {
  const params = new URLSearchParams()

  if (filters.unitId) params.set('unitId', filters.unitId)
  if (filters.organizationId) params.set('organizationId', filters.organizationId)

  const query = params.toString()
  return apiRequest<RequestApprover[]>(`/request-approvers${query ? `?${query}` : ''}`, { token })
}

export function listApproverAccounts(token: string): Promise<ApproverAccount[]> {
  return apiRequest<ApproverAccount[]>('/request-approvers/accounts', { token })
}

export function createRequestApprover(
  token: string,
  input: RequestApproverInput,
): Promise<RequestApprover> {
  return apiRequest<RequestApprover>('/request-approvers', { method: 'POST', body: input, token })
}

export function updateRequestApprover(
  token: string,
  id: string,
  input: { level?: number; userId?: string; active?: boolean },
): Promise<RequestApprover> {
  return apiRequest<RequestApprover>(`/request-approvers/${id}`, {
    method: 'PATCH',
    body: input,
    token,
  })
}

export function deactivateRequestApprover(token: string, id: string): Promise<RequestApprover> {
  return apiRequest<RequestApprover>(`/request-approvers/${id}`, { method: 'DELETE', token })
}
