import { apiRequest } from './client'

export interface Placement {
  id: string
  applicationId: string
  organizationId: string
  organizationName: string
  candidateName: string
  vacancyTitle: string
  startDate: string
  salaryMonthly: number
  feePercentage: number
  feeAmount: number
  feeStatus: 'pending' | 'paid'
  createdAt: string
}

export interface ClientProfile {
  organizationId: string
  feePercentage: number
  contactName: string | null
  contactEmail: string | null
}

export function listPlacements(
  token: string,
  query: { organizationId?: string; from?: string; to?: string } = {},
): Promise<Placement[]> {
  const params = new URLSearchParams()

  if (query.organizationId) {
    params.set('organizationId', query.organizationId)
  }

  if (query.from) {
    params.set('from', query.from)
  }

  if (query.to) {
    params.set('to', query.to)
  }

  const suffix = params.size > 0 ? `?${params.toString()}` : ''
  return apiRequest<Placement[]>(`/placements${suffix}`, { token })
}

export function setFeeStatus(
  token: string,
  placementId: string,
  status: 'pending' | 'paid',
): Promise<Placement> {
  return apiRequest<Placement>(`/placements/${placementId}/fee`, {
    method: 'PATCH',
    body: { status },
    token,
  })
}

export function getClientProfile(token: string, organizationId: string): Promise<ClientProfile> {
  return apiRequest<ClientProfile>(`/organizations/${organizationId}/client-profile`, { token })
}

export function saveClientProfile(
  token: string,
  organizationId: string,
  body: { feePercentage?: number; contactName?: string | null; contactEmail?: string | null },
): Promise<ClientProfile> {
  return apiRequest<ClientProfile>(`/organizations/${organizationId}/client-profile`, {
    method: 'PUT',
    body,
    token,
  })
}
