import { apiRequest } from './client'

export interface PanelMember {
  userId: string
  fullName: string
}

export interface InterviewFeedback {
  id: string
  interviewerId: string
  interviewerName: string
  version: number
  scores: string
  weightedScore: string | null
  recommendation: 'hire' | 'no_hire' | 'undecided'
  comment: string | null
  submittedAt: string
}

export interface InterviewView {
  id: string
  applicationId: string
  stageName: string | null
  scheduledAt: string
  durationMin: number
  mode: 'in_person' | 'phone' | 'video'
  location: string | null
  status: 'scheduled' | 'completed' | 'cancelled' | 'no_show'
  result: 'passed' | 'failed' | null
  createdBy: string
  weightedScore: string | null
  panel: PanelMember[]
  feedback: InterviewFeedback[]
}

export interface Interviewer {
  userId: string
  fullName: string
  email: string
}

export interface Competency {
  key: string
  name: string
  weight: string
  position: number
}

export interface InterviewProposal {
  id: string
  interviewId: string
  scheduledAt: string
  status: 'pending' | 'accepted' | 'rejected' | 'superseded'
  reason: string | null
  proposedBy: string
  proposedByName: string | null
  createdAt: string
  respondedAt: string | null
}

export interface AgendaEntry {
  id: string
  applicationId: string
  candidateId: string
  vacancyId: string
  candidateName: string
  vacancyTitle: string
  scheduledAt: string
  durationMin: number
  mode: 'in_person' | 'phone' | 'video'
  location: string | null
  status: 'scheduled' | 'completed' | 'cancelled' | 'no_show'
  panelCount: number
  stage: string | null
  result: 'passed' | 'failed' | null
  panel: string[]
}

export interface ScheduleInterview {
  scheduledAt: string
  durationMin: number
  mode: 'in_person' | 'phone' | 'video'
  location?: string | null
  panel: string[]
}

export function listInterviews(token: string, applicationId: string): Promise<InterviewView[]> {
  return apiRequest<InterviewView[]>(`/applications/${applicationId}/interviews`, { token })
}

export function scheduleInterview(
  token: string,
  applicationId: string,
  body: ScheduleInterview,
): Promise<InterviewView> {
  return apiRequest<InterviewView>(`/applications/${applicationId}/interviews`, {
    method: 'POST',
    body,
    token,
  })
}

export function changeInterview(
  token: string,
  interviewId: string,
  body: {
    scheduledAt?: string
    durationMin?: number
    mode?: 'in_person' | 'phone' | 'video'
    location?: string | null
    status?: 'cancelled'
    reason?: string
  },
): Promise<InterviewView> {
  return apiRequest<InterviewView>(`/interviews/${interviewId}`, { method: 'PATCH', body, token })
}

export function listInterviewers(token: string): Promise<Interviewer[]> {
  return apiRequest<Interviewer[]>('/interviewers', { token })
}

export function listCompetencies(token: string): Promise<Competency[]> {
  return apiRequest<Competency[]>('/competencies', { token })
}

export function submitFeedback(
  token: string,
  interviewId: string,
  scores: Record<string, number>,
  recommendation: 'hire' | 'no_hire' | 'undecided',
  comment?: string,
): Promise<InterviewFeedback> {
  return apiRequest<InterviewFeedback>(`/interviews/${interviewId}/feedback`, {
    method: 'POST',
    body: { scores, recommendation, comment },
    token,
  })
}

export function interviewProposals(
  token: string,
  interviewId: string,
): Promise<InterviewProposal[]> {
  return apiRequest<InterviewProposal[]>(`/interviews/${interviewId}/proposals`, { token })
}

export function proposeInterviewDate(
  token: string,
  interviewId: string,
  scheduledAt: string,
  note?: string,
): Promise<InterviewProposal> {
  return apiRequest<InterviewProposal>(`/interviews/${interviewId}/proposals`, {
    method: 'POST',
    body: { scheduledAt, note },
    token,
  })
}

export function respondInterviewProposal(
  token: string,
  proposalId: string,
  decision: 'accepted' | 'rejected',
  reason?: string,
): Promise<InterviewProposal> {
  return apiRequest<InterviewProposal>(`/interview-proposals/${proposalId}/response`, {
    method: 'POST',
    body: { decision, reason },
    token,
  })
}

export function recordInterviewResult(
  token: string,
  interviewId: string,
  result: 'passed' | 'failed',
  note?: string,
): Promise<InterviewView> {
  return apiRequest<InterviewView>(`/interviews/${interviewId}/result`, {
    method: 'POST',
    body: { result, note },
    token,
  })
}

export function interviewAgenda(
  token: string,
  from?: string,
  to?: string,
  interviewerId?: string,
  pendingOnly?: boolean,
): Promise<AgendaEntry[]> {
  const query = new URLSearchParams()
  if (from) {
    query.set('from', from)
  }
  if (to) {
    query.set('to', to)
  }
  if (interviewerId) {
    query.set('interviewerId', interviewerId)
  }
  if (pendingOnly) {
    query.set('pendingOnly', 'true')
  }
  const suffix = query.size > 0 ? `?${query.toString()}` : ''
  return apiRequest<AgendaEntry[]>(`/interviews${suffix}`, { token })
}

/** The calendar file needs the bearer to be fetched, but the file itself carries none. */
export async function downloadIcs(token: string, interviewId: string): Promise<void> {
  const response = await fetch(`/api/v1/interviews/${interviewId}/ics`, {
    headers: { Authorization: `Bearer ${token}` },
  })

  if (!response.ok) {
    throw new Error(`ICS ${response.status}`)
  }

  const blob = await response.blob()
  const url = URL.createObjectURL(blob)
  const anchor = document.createElement('a')
  anchor.href = url
  anchor.download = `entrevista-${interviewId.slice(-8)}.ics`
  anchor.click()
  URL.revokeObjectURL(url)
}
