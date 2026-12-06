import { apiRequest, ApiFailure } from './client'
import type { PortalHealth } from './portal'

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

/** V2-035 and V2-039. The log a read leaves and the dashboard reads back. */
export type CandidateHealth = PortalHealth

export interface HealthProcedureView {
  id: string
  candidateId: string
  candidateName: string
  ruleId: string
  ruleName: string
  procedureKey: string
  alertText: string | null
  status: string
  priority: string
  notes: string | null
  assignedTo: string | null
  assignedToName: string | null
  openedAt: string
  attendedAt: string | null
  attendedBy: string | null
  attendedByName: string | null
}

export interface HealthProcedureLog {
  id: string
  action: string
  note: string | null
  actorId: string | null
  actorName: string | null
  occurredAt: string
}

export interface HealthProcedureDetail {
  procedure: HealthProcedureView
  log: HealthProcedureLog[]
}

export interface HealthAccessEntry {
  id: string
  candidateId: string
  candidateName: string
  actorId: string | null
  actorName: string | null
  purpose: string
  occurredAt: string
}

export interface HealthDashboardTotals {
  candidates: number
  submitted: number
  drafts: number
  complete: number
  incomplete: number
  openProcedures: number
  attendedProcedures: number
}

export interface HealthDashboardCandidate {
  candidateId: string
  candidateName: string
  status: string
  answered: number
  required: number
  missing: number
  complete: boolean
  openProcedures: number
  attendedProcedures: number
}

export interface HealthDashboardQuestion {
  questionId: string
  key: string
  text: string
  answered: number
  distribution: { optionId: string; key: string; label: string; count: number }[]
}

export interface HealthDashboardRule {
  ruleId: string
  key: string
  name: string
  procedureKey: string
  priority: string
  open: number
  attended: number
}

export interface HealthDashboard {
  questionnaireId: string | null
  version: number | null
  totals: HealthDashboardTotals
  candidates: HealthDashboardCandidate[]
  questions: HealthDashboardQuestion[]
  rules: HealthDashboardRule[]
}

export interface HealthDashboardFilters {
  status?: string
  ruleId?: string
}

export function candidateHealth(
  token: string,
  candidateId: string,
  purpose?: string,
): Promise<CandidateHealth> {
  const query = purpose ? `?purpose=${encodeURIComponent(purpose)}` : ''
  return apiRequest<CandidateHealth>(`/candidates/${candidateId}/health${query}`, { token })
}

export function listHealthProcedures(
  token: string,
  filters: { status?: string; priority?: string; candidateId?: string } = {},
): Promise<HealthProcedureView[]> {
  const params = new URLSearchParams()

  if (filters.status) params.set('status', filters.status)
  if (filters.priority) params.set('priority', filters.priority)
  if (filters.candidateId) params.set('candidateId', filters.candidateId)

  const query = params.toString()
  return apiRequest<HealthProcedureView[]>(`/health/procedures${query ? `?${query}` : ''}`, { token })
}

export function readHealthProcedure(token: string, id: string): Promise<HealthProcedureDetail> {
  return apiRequest<HealthProcedureDetail>(`/health/procedures/${id}`, { token })
}

export function updateHealthProcedure(
  token: string,
  id: string,
  input: { priority?: string; notes?: string; assignedTo?: string },
): Promise<HealthProcedureDetail> {
  return apiRequest<HealthProcedureDetail>(`/health/procedures/${id}`, {
    method: 'PATCH',
    body: input,
    token,
  })
}

export function attendHealthProcedure(
  token: string,
  id: string,
  note: string,
): Promise<HealthProcedureDetail> {
  return apiRequest<HealthProcedureDetail>(`/health/procedures/${id}/attend`, {
    method: 'POST',
    body: { note },
    token,
  })
}

export function healthAccessLog(token: string, candidateId?: string): Promise<HealthAccessEntry[]> {
  const query = candidateId ? `?candidateId=${candidateId}` : ''
  return apiRequest<HealthAccessEntry[]>(`/health/access-log${query}`, { token })
}

export function healthDashboard(
  token: string,
  filters: HealthDashboardFilters = {},
): Promise<HealthDashboard> {
  const params = new URLSearchParams()

  if (filters.status) params.set('status', filters.status)
  if (filters.ruleId) params.set('ruleId', filters.ruleId)

  const query = params.toString()
  return apiRequest<HealthDashboard>(`/health/dashboard${query ? `?${query}` : ''}`, { token })
}

/** The workbook needs the bearer, so it is fetched as a blob and handed to a download. */
export async function downloadHealthExport(
  token: string,
  filters: HealthDashboardFilters = {},
): Promise<void> {
  const params = new URLSearchParams()

  if (filters.status) params.set('status', filters.status)
  if (filters.ruleId) params.set('ruleId', filters.ruleId)

  const query = params.toString()
  const response = await fetch(`/api/v1/health/export${query ? `?${query}` : ''}`, {
    headers: { Authorization: `Bearer ${token}` },
  })

  if (!response.ok) {
    const body = (await response.json().catch(() => null)) as {
      code?: string
      message?: string
      correlationId?: string
    } | null

    throw new ApiFailure({
      code: body?.code ?? 'UNEXPECTED_RESPONSE',
      message: body?.message ?? 'No se pudo exportar la salud.',
      correlationId: body?.correlationId ?? '',
    })
  }

  const disposition = response.headers.get('Content-Disposition') ?? ''
  const match = /filename="?([^";]+)"?/.exec(disposition)
  const url = URL.createObjectURL(await response.blob())
  const anchor = document.createElement('a')
  anchor.href = url
  anchor.download = match?.[1] ?? 'salud.xlsx'
  anchor.click()
  URL.revokeObjectURL(url)
}
