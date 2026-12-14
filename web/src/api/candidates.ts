import { apiRequest } from './client'

export type ApplicationStatus = 'active' | 'closed'

export interface CandidateApplication {
  id: string
  vacancyId: string
  vacancy: string
  stageId: string
  stage: string
  status: ApplicationStatus
  currentSince: string
  screeningResult: 'passed' | 'failed' | 'unknown' | null
  sourceChannelId: string
  sourceChannelName: string
  needsReview: boolean
}

export interface CandidateEvent {
  kind: string
  occurredAt: string
  actorId: string | null
  actorName: string | null
  payload: string
}

export interface CandidateSummary {
  id: string
  fullName: string
  email: string
  phone: string | null
  blocked: boolean
  sourceChannelId: string | null
  sourceChannelName: string | null
  applications: CandidateApplication[]
}

export interface CandidateDetail {
  id: string
  fullName: string
  email: string
  phone: string | null
  blocked: boolean
  sourceChannelId: string | null
  sourceChannelName: string | null
  anonymizedAt: string | null
  applications: CandidateApplication[]
  timeline: CandidateEvent[]
}

export interface CandidateFilters {
  name?: string
  email?: string
  stageId?: string
  channelId?: string
}

export interface CandidateCreated {
  id: string
  fullName: string
  email: string
  phone: string | null
  sourceChannelId: string | null
  applicationId: string
  vacancyId: string
  stageId: string
  stageName: string
}

/** CAN-01 and CAN-04. Consent is a field because no candidate exists without it. */
export function createCandidate(
  token: string,
  body: {
    intakeId: string
    fullName: string
    email?: string | null
    phone?: string | null
    noticeVersion: string
    consentAccepted: boolean
  },
): Promise<CandidateCreated> {
  return apiRequest<CandidateCreated>('/candidates', { method: 'POST', body, token })
}

/** CAN-02. What the recruiter typed, sent as the four filters the API declares. */
export function searchCandidates(
  token: string,
  filters: CandidateFilters,
  skip = 0,
  take = 100,
  cursor?: string,
): Promise<CandidateSummary[]> {
  const query = new URLSearchParams()

  for (const [key, value] of Object.entries(filters)) {
    if (value) {
      query.set(key, value)
    }
  }

  query.set('skip', String(skip))
  query.set('take', String(take))

  if (cursor) {
    query.set('cursor', cursor)
  }

  return apiRequest<CandidateSummary[]>(`/candidates?${query.toString()}`, { token })
}

export function getCandidate(token: string, id: string): Promise<CandidateDetail> {
  return apiRequest<CandidateDetail>(`/candidates/${id}`, { token })
}

/** CAN-02. The patch has three states per field, exactly like the API's. */
export function updateCandidate(
  token: string,
  id: string,
  body: { fullName?: string; email?: string | null; phone?: string | null },
): Promise<CandidateDetail> {
  return apiRequest<CandidateDetail>(`/candidates/${id}`, { method: 'PATCH', body, token })
}

/** CAN-03. The absorbed record becomes unreadable; the survivor keeps the history. */
export function mergeCandidate(token: string, survivorId: string, absorbedId: string): Promise<unknown> {
  return apiRequest(`/candidates/${survivorId}/merge`, { method: 'POST', body: { absorbedId }, token })
}
