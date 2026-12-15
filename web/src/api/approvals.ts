import { apiRequest } from './client'

export interface AdminApproval {
  id: string
  action: 'user.deactivate' | 'candidate.erase'
  targetId: string
  targetLabel: string
  reason: string | null
  requestedBy: string
  requestedByEmail: string | null
  requestedAt: string
  status: 'pending' | 'approved' | 'rejected'
  decidedBy: string | null
  decidedByEmail: string | null
  decidedAt: string | null
  decisionReason: string | null
}

/** G3. The second administrator's queue; pending is the screen's default. */
export function listAdminApprovals(token: string, status = 'pending'): Promise<AdminApproval[]> {
  return apiRequest<AdminApproval[]>(`/admin-approvals?status=${encodeURIComponent(status)}`, { token })
}

export function approveAdminApproval(token: string, id: string): Promise<AdminApproval> {
  return apiRequest<AdminApproval>(`/admin-approvals/${id}/approve`, { method: 'POST', token })
}

export function rejectAdminApproval(token: string, id: string, reason: string): Promise<AdminApproval> {
  return apiRequest<AdminApproval>(`/admin-approvals/${id}/reject`, {
    method: 'POST',
    body: { reason },
    token,
  })
}
