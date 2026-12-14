import { apiRequest } from './client'

export type VacancyStatus = 'open' | 'paused' | 'closed_filled' | 'closed_abandoned'

export interface VacancySkillSummary {
  name: string
  required: boolean
}

export interface VacancySnapshot {
  name: string
  purpose: string
  description: string
  salaryMin: string
  salaryMax: string
  version: number
  responsibilities: string[]
  skills: VacancySkillSummary[]
  documents: string[]
  positionTitle: string
  unitName: string
}

export interface VacancyStageCount {
  key: string
  name: string
  position: number
  count: number
}

export interface VacancyListItem {
  id: string
  folio: string
  requestId: string
  positionId: string
  positionTitle: string
  unitName: string
  status: VacancyStatus
  visibility: 'internal' | 'external'
  openings: number
  filledCount: number
  applicantCount: number
  stageCounts: VacancyStageCount[]
  targetDate: string | null
  createdAt: string
  daysOpen: number | null
}

export interface PublicationSummary {
  id: string
  publishedAt: string
  url: string | null
  status: 'published' | 'paused' | 'closed'
  cost: string
}

export interface VacancyChannelDetail {
  id: string
  channelId: string
  channelKey: string
  channelName: string
  publicationTemplateId: string
  publicationTemplateName: string
  titlePattern: string
  bodyTemplate: string
  characterLimit: number
  render: {
    title: string | null
    body: string | null
    length: number | null
    limit: number
    errorCode: string | null
    errorMessage: string | null
  }
  publications: PublicationSummary[]
}

export interface VacancyDetail {
  vacancy: {
    id: string
    folio: string
    requestId: string
    templateId: string
    templateVersion: number
    unitId: string
    positionId: string
    openings: number
    filledCount: number
    visibility: 'internal' | 'external'
    status: VacancyStatus
    targetDate: string | null
    snapshot: VacancySnapshot
    createdAt: string
  }
  positionTitle: string
  unitName: string
  channels: VacancyChannelDetail[]
}

export function listVacancies(
  token: string,
  status?: VacancyStatus,
  unitId?: string,
  cursor?: string,
  take = 200,
): Promise<VacancyListItem[]> {
  const query = new URLSearchParams()
  if (status) query.set('status', status)
  if (unitId) query.set('unitId', unitId)
  if (cursor) query.set('cursor', cursor)
  query.set('take', String(take))
  const suffix = query.toString()

  return apiRequest<VacancyListItem[]>(`/vacancies${suffix ? `?${suffix}` : ''}`, { token })
}

export function getVacancy(token: string, id: string): Promise<VacancyDetail> {
  return apiRequest<VacancyDetail>(`/vacancies/${id}`, { token })
}

export function createVacancyFromRequest(token: string, requestId: string): Promise<VacancyDetail['vacancy']> {
  return apiRequest<VacancyDetail['vacancy']>(`/requests/${requestId}/vacancy`, { method: 'POST', body: {}, token })
}

export function pauseVacancy(token: string, id: string, action: 'pause' | 'resume'): Promise<VacancyDetail['vacancy']> {
  return apiRequest<VacancyDetail['vacancy']>(`/vacancies/${id}/pause`, { method: 'POST', body: { action }, token })
}

export function closeVacancy(
  token: string,
  id: string,
  body: { outcome: 'filled' | 'abandoned'; reason?: string },
): Promise<VacancyDetail['vacancy']> {
  return apiRequest<VacancyDetail['vacancy']>(`/vacancies/${id}/close`, { method: 'POST', body, token })
}

export function recordPublication(
  token: string,
  vacancyId: string,
  body: { channelId: string; url?: string; cost?: string; status?: string },
): Promise<unknown> {
  return apiRequest(`/vacancies/${vacancyId}/publications`, { method: 'POST', body, token })
}
