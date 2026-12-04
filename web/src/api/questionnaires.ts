import { apiRequest } from './client'

export type QuestionnaireScope = 'general' | 'job'

export type QuestionKind = 'yes_no' | 'single_choice' | 'multi_choice' | 'number' | 'date' | 'text'

export type ConditionOperator =
  | 'equals'
  | 'not_equals'
  | 'in'
  | 'is_true'
  | 'is_false'
  | 'greater_than'
  | 'less_than'

export interface QuestionnaireConditionView {
  dependsOnQuestionId: string
  dependsOnCode: string
  operator: ConditionOperator
  value: string | null
}

export interface QuestionnaireQuestionView {
  id: string
  code: string
  orderNo: number
  kind: QuestionKind
  prompt: string
  help: string | null
  required: boolean
  knockout: boolean
  redFlag: boolean
  options: string
  expectedValue: string | null
  condition: QuestionnaireConditionView | null
}

export interface QuestionnaireView {
  id: string
  scope: QuestionnaireScope
  jobTemplateId: string | null
  name: string
  version: number
  active: boolean
  createdAt: string
  questions: QuestionnaireQuestionView[]
}

export interface QuestionnaireListItem {
  id: string
  scope: QuestionnaireScope
  jobTemplateId: string | null
  name: string
  version: number
  active: boolean
  questionCount: number
  conditionCount: number
  inUse: boolean
}

export interface QuestionDraft {
  code: string
  orderNo: number
  kind: QuestionKind
  prompt: string
  help?: string | null
  required: boolean
  knockout: boolean
  redFlag: boolean
  options?: string[]
  expectedValue?: unknown
  condition?: { dependsOnCode: string; operator: ConditionOperator; value?: unknown } | null
}

export interface QuestionnaireDraft {
  name: string
  scope: QuestionnaireScope
  jobTemplateId?: string | null
  questions: QuestionDraft[]
}

/** SCR-05. The effective questionnaires of a vacancy and the merged, condition-resolved list. */
export interface ResolvedQuestion {
  id: string
  code: string
  scope: QuestionnaireScope
  questionnaireId: string
  questionnaireVersion: number
  orderNo: number
  kind: QuestionKind
  prompt: string
  help: string | null
  required: boolean
  knockout: boolean
  redFlag: boolean
  options: string
  expectedValue: string | null
  visible: boolean
  condition: QuestionnaireConditionView | null
}

export interface VacancyQuestionnaires {
  vacancyId: string
  general: { questionnaireId: string; version: number; name: string; inherited: boolean } | null
  job: { questionnaireId: string; version: number; name: string; inherited: boolean } | null
  questions: ResolvedQuestion[]
}

export function listQuestionnaires(
  token: string,
  filters: { scope?: QuestionnaireScope; templateId?: string } = {},
): Promise<QuestionnaireListItem[]> {
  const query = new URLSearchParams()
  if (filters.scope) {
    query.set('scope', filters.scope)
  }
  if (filters.templateId) {
    query.set('templateId', filters.templateId)
  }
  const suffix = query.size > 0 ? `?${query.toString()}` : ''
  return apiRequest<QuestionnaireListItem[]>(`/questionnaires${suffix}`, { token })
}

export function getQuestionnaire(token: string, id: string): Promise<QuestionnaireView> {
  return apiRequest<QuestionnaireView>(`/questionnaires/${id}`, { token })
}

export function createQuestionnaire(token: string, draft: QuestionnaireDraft): Promise<QuestionnaireView> {
  return apiRequest<QuestionnaireView>('/questionnaires', { method: 'POST', body: draft, token })
}

export function updateQuestionnaire(
  token: string,
  id: string,
  draft: QuestionnaireDraft,
): Promise<QuestionnaireView> {
  return apiRequest<QuestionnaireView>(`/questionnaires/${id}`, { method: 'PATCH', body: draft, token })
}

export function getVacancyQuestionnaires(token: string, vacancyId: string): Promise<VacancyQuestionnaires> {
  return apiRequest<VacancyQuestionnaires>(`/vacancies/${vacancyId}/questionnaires`, { token })
}
