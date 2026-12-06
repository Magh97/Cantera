import { apiRequest } from './client'
import type { PortalChecklist, PortalRecord } from './portal'

/**
 * V2-024. The same record the portal reads, with the token of the signed-in recruiter or RH manager.
 * The masked identifiers are what the screen shows; the review and the access link are actions.
 */
export function candidateRecord(token: string, id: string): Promise<PortalRecord> {
  return apiRequest<PortalRecord>(`/candidates/${id}/record`, { token })
}

export function candidateDocuments(token: string, id: string): Promise<PortalChecklist> {
  return apiRequest<PortalChecklist>(`/candidates/${id}/documents`, { token })
}

export function reviewCandidateDocument(
  token: string,
  candidateId: string,
  documentId: string,
  decision: 'approve' | 'reject',
  reason?: string,
): Promise<unknown> {
  return apiRequest(`/candidates/${candidateId}/documents/${documentId}/review`, {
    method: 'POST',
    body: { decision, reason },
    token,
  })
}

export function uploadCandidateDocument(
  token: string,
  candidateId: string,
  documentTypeId: string,
  file: File,
): Promise<unknown> {
  const form = new FormData()
  form.append('documentTypeId', documentTypeId)
  form.append('file', file)

  return apiRequest(`/candidates/${candidateId}/documents`, { method: 'POST', body: form, token })
}

export function uploadCandidatePhoto(token: string, candidateId: string, file: File): Promise<unknown> {
  const form = new FormData()
  form.append('file', file)

  return apiRequest(`/candidates/${candidateId}/photo`, { method: 'PUT', body: form, token })
}

export interface PortalAccessLink {
  candidateId: string
  accessId: string
  link: string
  expiresAt: string
  emailSent: boolean
  recipient: string
}

export function sendPortalAccess(
  token: string,
  candidateId: string,
  reissue = false,
): Promise<PortalAccessLink> {
  return apiRequest<PortalAccessLink>(`/candidates/${candidateId}/portal-access`, {
    method: 'POST',
    body: { reissue },
    token,
  })
}

/** The photo carries the bearer, so it is fetched as a blob and handed to an object URL. */
export async function candidatePhotoUrl(token: string, candidateId: string): Promise<string | null> {
  const response = await fetch(`/api/v1/candidates/${candidateId}/photo`, {
    headers: { Authorization: `Bearer ${token}` },
  })

  if (!response.ok) {
    return null
  }

  return URL.createObjectURL(await response.blob())
}
