import { apiRequest } from './client'

export interface ClientSubmission {
  id: string
  applicationId: string
  candidateId: string
  candidateName: string
  vacancyTitle: string
  organizationId: string
  organizationName: string
  status: 'sent' | 'accepted' | 'rejected' | 'withdrawn'
  reason: string | null
  sentAt: string
  respondedAt: string | null
}

export function listClientSubmissions(
  token: string,
  applicationId: string,
): Promise<ClientSubmission[]> {
  return apiRequest<ClientSubmission[]>(`/applications/${applicationId}/client-submissions`, {
    token,
  })
}

export function sendToClient(
  token: string,
  applicationId: string,
  organizationId: string,
): Promise<ClientSubmission> {
  return apiRequest<ClientSubmission>(`/applications/${applicationId}/client-submissions`, {
    method: 'POST',
    body: { organizationId },
    token,
  })
}

export function listClientInbox(
  token: string,
  organizationId: string,
): Promise<ClientSubmission[]> {
  return apiRequest<ClientSubmission[]>(`/client-submissions?organizationId=${organizationId}`, {
    token,
  })
}

export function acceptSubmission(
  token: string,
  submissionId: string,
): Promise<ClientSubmission> {
  return apiRequest<ClientSubmission>(`/client-submissions/${submissionId}/accept`, {
    method: 'POST',
    body: {},
    token,
  })
}

export function rejectSubmission(
  token: string,
  submissionId: string,
  reason: string,
): Promise<ClientSubmission> {
  return apiRequest<ClientSubmission>(`/client-submissions/${submissionId}/reject`, {
    method: 'POST',
    body: { reason },
    token,
  })
}

export function withdrawSubmission(
  token: string,
  submissionId: string,
  reason?: string,
): Promise<ClientSubmission> {
  return apiRequest<ClientSubmission>(`/client-submissions/${submissionId}/withdraw`, {
    method: 'POST',
    body: { reason: reason ?? null },
    token,
  })
}
