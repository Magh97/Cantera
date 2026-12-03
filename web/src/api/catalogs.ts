import { apiRequest } from './client'

export interface TemplateSkill {
  name: string
  required: boolean
}

export interface JobTemplate {
  id: string
  name: string
  purpose: string
  description: string
  unitId: string
  positionId: string
  positionTitle: string
  salaryMin: string
  salaryMax: string
  version: number
  active: boolean
  responsibilities: string[]
  skills: TemplateSkill[]
  documentCount: number
}

export interface PositionOption {
  id: string
  code: string
  title: string
  unitId: string
  parentPositionId: string | null
  singleHeadcount: boolean
  active: boolean
}

export interface TemplateDraft {
  name: string
  purpose: string
  description: string
  positionId: string
  salaryMin: number
  salaryMax: number
  responsibilities: string[]
  skills: TemplateSkill[]
}

export function listTemplates(token: string): Promise<JobTemplate[]> {
  return apiRequest<JobTemplate[]>('/job-templates', { token })
}

export function getTemplate(token: string, id: string): Promise<JobTemplate> {
  return apiRequest<JobTemplate>(`/job-templates/${id}`, { token })
}

export function listActivePositions(token: string): Promise<PositionOption[]> {
  return apiRequest<PositionOption[]>('/positions?active=true', { token })
}

export function createTemplate(token: string, draft: TemplateDraft): Promise<JobTemplate> {
  return apiRequest<JobTemplate>('/job-templates', { method: 'POST', body: draft, token })
}

/** Editing produces version n+1 and retires version n: the answer is the new row, with a new id. */
export function reviseTemplate(token: string, id: string, draft: TemplateDraft): Promise<JobTemplate> {
  return apiRequest<JobTemplate>(`/job-templates/${id}`, { method: 'PATCH', body: draft, token })
}
