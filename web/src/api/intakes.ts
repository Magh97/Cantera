import { apiRequest } from './client'

export type IntakeStatus = 'unrouted' | 'routed' | 'rejected' | 'duplicate'

export interface IntakeQueueItem {
  id: string
  status: IntakeStatus
  fromAddress: string
  subject: string | null
  receivedAt: string
  fileName: string
  sizeBytes: number
  mime: string
  fileId: string
  vacancyId: string | null
  vacancyTitle: string | null
  sourceChannelId: string | null
}

/** CVS-07. The queue the recruiter opens every morning: what arrived and what it became. */
export function listIntakes(token: string): Promise<IntakeQueueItem[]> {
  return apiRequest<IntakeQueueItem[]>('/intakes', { token })
}

/** CVS-02. A CV that arrived somewhere other than the mailbox. */
export function uploadIntake(token: string, file: File): Promise<IntakeQueueItem> {
  const form = new FormData()
  form.append('file', file, file.name)
  return apiRequest<IntakeQueueItem>('/intakes/upload', { method: 'POST', body: form, token })
}

/** CVS-04. Binds the receipt to a vacancy and the channel its application will inherit. */
export function routeIntake(
  token: string,
  id: string,
  body: { vacancyId: string; channelId: string },
): Promise<IntakeQueueItem> {
  return apiRequest<IntakeQueueItem>(`/intakes/${id}/route`, { method: 'POST', body, token })
}

export function rejectIntake(token: string, id: string, reason: string): Promise<IntakeQueueItem> {
  return apiRequest<IntakeQueueItem>(`/intakes/${id}/reject`, { method: 'POST', body: { reason }, token })
}
