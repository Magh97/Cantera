import { apiRequest } from './client'

export interface HealthOption {
  id: string
  key: string
  label: string
  position: number
  active: boolean
}

export interface HealthQuestion {
  id: string
  key: string
  text: string
  helpText: string | null
  kind: string
  position: number
  required: boolean
  active: boolean
  options: HealthOption[]
}

export interface HealthQuestionnaire {
  id: string
  version: number
  status: string
  publishedAt: string | null
  questions: HealthQuestion[]
}

export interface HealthQuestionInput {
  key?: string
  text?: string
  helpText?: string
  kind?: string
  position?: number
  required?: boolean
  active?: boolean
}

export interface HealthOptionInput {
  key?: string
  label?: string
  position?: number
  active?: boolean
}

export function listHealthQuestionnaires(token: string): Promise<HealthQuestionnaire[]> {
  return apiRequest<HealthQuestionnaire[]>('/health/questionnaires', { token })
}

export function getHealthQuestionnaire(token: string, id: string): Promise<HealthQuestionnaire> {
  return apiRequest<HealthQuestionnaire>(`/health/questionnaires/${id}`, { token })
}

export function createHealthDraft(token: string): Promise<HealthQuestionnaire> {
  return apiRequest<HealthQuestionnaire>('/health/questionnaires', { method: 'POST', token })
}

export function publishHealthQuestionnaire(token: string, id: string): Promise<HealthQuestionnaire> {
  return apiRequest<HealthQuestionnaire>(`/health/questionnaires/${id}/publish`, { method: 'POST', token })
}

export function retireHealthQuestionnaire(token: string, id: string): Promise<HealthQuestionnaire> {
  return apiRequest<HealthQuestionnaire>(`/health/questionnaires/${id}/retire`, { method: 'POST', token })
}

export function addHealthQuestion(
  token: string,
  questionnaireId: string,
  input: HealthQuestionInput,
): Promise<HealthQuestionnaire> {
  return apiRequest<HealthQuestionnaire>(`/health/questionnaires/${questionnaireId}/questions`, {
    method: 'POST',
    body: input,
    token,
  })
}

export function updateHealthQuestion(
  token: string,
  questionId: string,
  input: HealthQuestionInput,
): Promise<HealthQuestionnaire> {
  return apiRequest<HealthQuestionnaire>(`/health/questions/${questionId}`, {
    method: 'PATCH',
    body: input,
    token,
  })
}

export function addHealthOption(
  token: string,
  questionId: string,
  input: HealthOptionInput,
): Promise<HealthQuestionnaire> {
  return apiRequest<HealthQuestionnaire>(`/health/questions/${questionId}/options`, {
    method: 'POST',
    body: input,
    token,
  })
}

export function updateHealthOption(
  token: string,
  optionId: string,
  input: HealthOptionInput,
): Promise<HealthQuestionnaire> {
  return apiRequest<HealthQuestionnaire>(`/health/options/${optionId}`, {
    method: 'PATCH',
    body: input,
    token,
  })
}
