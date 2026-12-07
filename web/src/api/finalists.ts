import { apiRequest } from './client'

export type FinalistStatus = 'proposed' | 'confirmed' | 'validated' | 'rejected' | 'contracted'

export interface Finalist {
  id: string
  applicationId: string
  status: FinalistStatus
  proposedBy: string
  proposedAt: string
  confirmedBy: string | null
  confirmedAt: string | null
  validatedBy: string | null
  validatedAt: string | null
  rejectedBy: string | null
  rejectedAt: string | null
  rejectionReason: string | null
}

export interface FinalistCheckItem {
  key: string
  name: string
  ready: boolean
  detail: string | null
}

export interface FinalistChecklist {
  applicationId: string
  ready: boolean
  items: FinalistCheckItem[]
}

export function getFinalist(token: string, applicationId: string): Promise<Finalist | null> {
  return apiRequest<Finalist | null>(`/applications/${applicationId}/finalist`, { token })
}

export function proposeFinalist(token: string, applicationId: string): Promise<Finalist> {
  return apiRequest<Finalist>(`/applications/${applicationId}/finalist`, {
    method: 'POST',
    body: {},
    token,
  })
}

export function confirmFinalist(token: string, finalistId: string): Promise<Finalist> {
  return apiRequest<Finalist>(`/finalists/${finalistId}/confirm`, {
    method: 'POST',
    body: {},
    token,
  })
}

export function validateFinalist(token: string, finalistId: string): Promise<Finalist> {
  return apiRequest<Finalist>(`/finalists/${finalistId}/validate`, {
    method: 'POST',
    body: {},
    token,
  })
}

export function rejectFinalist(
  token: string,
  finalistId: string,
  reason: string,
): Promise<Finalist> {
  return apiRequest<Finalist>(`/finalists/${finalistId}/reject`, {
    method: 'POST',
    body: { reason },
    token,
  })
}

export function getFinalistChecklist(
  token: string,
  applicationId: string,
): Promise<FinalistChecklist> {
  return apiRequest<FinalistChecklist>(`/applications/${applicationId}/finalist/checklist`, { token })
}
