import { apiRequest } from './client'
import type { FinalistStatus } from './finalists'

export interface PipelineCard {
  applicationId: string
  candidateId: string
  candidateName: string
  candidateEmail: string
  daysInStage: number
  screeningResult: 'passed' | 'failed' | 'unknown' | null
  needsReview: boolean
  sourceChannelId: string
  sourceChannelName: string
  overdue: boolean
  overdueDays: number
}

export interface PipelineColumn {
  stageId: string
  key: string
  name: string
  kind: 'active' | 'rejected' | 'withdrawn'
  position: number
  cards: PipelineCard[]
}

export interface VacancyPipeline {
  vacancyId: string
  vacancyTitle: string
  activeCount: number
  overdueCount: number
  stages: PipelineColumn[]
}

export interface ApplicationDecision {
  applicationId: string
  stageId: string
  stage: string
  reasonCode: string | null
  occurredAt: string
}

export interface FinalistColumn {
  applicationId: string
  candidateId: string
  candidateName: string
  candidateEmail: string
  screeningResult: 'passed' | 'failed' | 'unknown' | null
  weightedScore: string | null
  daysInStage: number
  sourceChannelId: string
  sourceChannelName: string
  interviewCount: number
  needsReview: boolean
  finalistId: string | null
  finalistStatus: FinalistStatus | null
}

export interface FinalistComparison {
  vacancyId: string
  vacancyTitle: string
  finalistCount: number
  finalists: FinalistColumn[]
}

export interface ScreeningAnswer {
  code: string
  value: unknown
}

export interface ScreeningOutcome {
  code: string
  prompt: string
  kind: string
  visible: boolean
  required: boolean
  knockout: boolean
  redFlag: boolean
  answered: boolean
  knockoutTriggered: boolean
  redFlagTriggered: boolean
}

export interface ScreeningResult {
  decisionId: string
  applicationId: string
  result: 'passed' | 'failed' | 'unknown'
  needsReview: boolean
  questions: ScreeningOutcome[]
}

export interface BulkRejectRow {
  applicationId: string
  rejected: boolean
  stage: string | null
  errorCode: string | null
  errorMessage: string | null
}

export interface BulkRejectResult {
  rejected: number
  failed: number
  rows: BulkRejectRow[]
}

export function getVacancyPipeline(token: string, vacancyId: string): Promise<VacancyPipeline> {
  return apiRequest<VacancyPipeline>(`/vacancies/${vacancyId}/pipeline`, { token })
}

export function getFinalists(token: string, vacancyId: string): Promise<FinalistComparison> {
  return apiRequest<FinalistComparison>(`/vacancies/${vacancyId}/finalists`, { token })
}

export function moveApplication(
  token: string,
  applicationId: string,
  toStageId: string,
  reasonCode?: string,
): Promise<ApplicationDecision> {
  return apiRequest<ApplicationDecision>(`/applications/${applicationId}/move`, {
    method: 'POST',
    body: { toStageId, reasonCode },
    token,
  })
}

export function rejectApplication(
  token: string,
  applicationId: string,
  reasonCode: string,
): Promise<ApplicationDecision> {
  return apiRequest<ApplicationDecision>(`/applications/${applicationId}/reject`, {
    method: 'POST',
    body: { reasonCode },
    token,
  })
}

export function rejectApplications(
  token: string,
  applicationIds: string[],
  reasonCode: string,
): Promise<BulkRejectResult> {
  return apiRequest<BulkRejectResult>('/applications/reject', {
    method: 'POST',
    body: { applicationIds, reasonCode },
    token,
  })
}

export function screenApplication(
  token: string,
  applicationId: string,
  answers: ScreeningAnswer[],
  summary?: string,
  notes?: string[],
): Promise<ScreeningResult> {
  return apiRequest<ScreeningResult>(`/applications/${applicationId}/screen`, {
    method: 'POST',
    body: { answers, summary, notes },
    token,
  })
}
