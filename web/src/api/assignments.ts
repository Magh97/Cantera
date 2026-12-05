import { apiRequest } from './client'

export interface UnassignedRequest {
  requestId: string
  unitId: string
  organizationId: string | null
  unitName: string
  positionTitle: string
  targetStartDate: string | null
  createdAt: string
  overdue: boolean
}

export interface RecruiterLoad {
  userId: string
  email: string
  fullName: string
  assigned: number
  overdue: number
  averageDays: number
}

export interface RecruiterOption {
  id: string
  email: string
  fullName: string
}

export interface AssignmentView {
  id: string
  requestId: string
  recruiterUserId: string
  recruiterEmail: string
  recruiterName: string
  assignedAt: string
  reason: string | null
}

export function assignmentQueue(token: string, organizationId?: string): Promise<UnassignedRequest[]> {
  const query = organizationId ? `?organizationId=${organizationId}` : ''
  return apiRequest<UnassignedRequest[]>(`/assignments/queue${query}`, { token })
}

export function assignmentLoad(token: string, organizationId?: string): Promise<RecruiterLoad[]> {
  const query = organizationId ? `?organizationId=${organizationId}` : ''
  return apiRequest<RecruiterLoad[]>(`/assignments/load${query}`, { token })
}

export function recruiterOptions(token: string): Promise<RecruiterOption[]> {
  return apiRequest<RecruiterOption[]>('/assignments/recruiters', { token })
}

export function assignRequest(
  token: string,
  requestId: string,
  recruiterUserId: string,
  reason?: string,
): Promise<AssignmentView> {
  return apiRequest<AssignmentView>(`/requests/${requestId}/assignment`, {
    method: 'POST',
    body: { recruiterUserId, reason },
    token,
  })
}
