import { apiRequest } from './client'

export interface HealthOption {
  id: string
  key: string
  label: string
  position: number
  active: boolean
}

export interface HealthCondition {
  id: string
  questionId: string
  parentQuestionId: string
  parentOptionId: string
  effect: string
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
  conditions: HealthCondition[]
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

export interface HealthRule {
  id: string
  key: string
  name: string
  questionId: string
  questionText: string
  optionId: string
  optionLabel: string
  procedureKey: string
  priority: string
  alertText: string | null
  active: boolean
}

export interface HealthRuleInput {
  key?: string
  name?: string
  questionId?: string
  optionId?: string
  procedureKey?: string
  priority?: string
  alertText?: string
  active?: boolean
}

export interface HealthRulePreview {
  ruleId: string
  key: string
  procedureKey: string
  priority: string
  alertText: string | null
}

export function listHealthRules(token: string): Promise<HealthRule[]> {
  return apiRequest<HealthRule[]>('/health/rules', { token })
}

export function createHealthRule(token: string, input: HealthRuleInput): Promise<HealthRule> {
  return apiRequest<HealthRule>('/health/rules', { method: 'POST', body: input, token })
}

export function updateHealthRule(
  token: string,
  id: string,
  input: HealthRuleInput,
): Promise<HealthRule> {
  return apiRequest<HealthRule>(`/health/rules/${id}`, { method: 'PATCH', body: input, token })
}

export function previewHealthRules(
  token: string,
  questionId: string,
  optionId: string,
): Promise<HealthRulePreview[]> {
  return apiRequest<HealthRulePreview[]>(
    `/health/rules/preview?questionId=${questionId}&optionId=${optionId}`,
    { token },
  )
}

export function addHealthCondition(
  token: string,
  questionId: string,
  input: { parentQuestionId: string; parentOptionId: string; effect: string },
): Promise<HealthQuestionnaire> {
  return apiRequest<HealthQuestionnaire>(`/health/questions/${questionId}/conditions`, {
    method: 'POST',
    body: input,
    token,
  })
}

export function removeHealthCondition(token: string, conditionId: string): Promise<HealthQuestionnaire> {
  return apiRequest<HealthQuestionnaire>(`/health/conditions/${conditionId}`, {
    method: 'DELETE',
    token,
  })
}
