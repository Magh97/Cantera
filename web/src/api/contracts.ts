import { apiRequest } from './client'

/** CTR-01. One type of the vacancy template's checklist, with its latest file when there is one. */
export interface DocumentChecklistItem {
  documentTypeId: string
  key: string
  name: string
  required: boolean
  present: boolean
  fileId: string | null
  fileName: string | null
  version: number | null
}

export interface DocumentChecklist {
  applicationId: string
  complete: boolean
  items: DocumentChecklistItem[]
  missingRequired: string[]
  contractId: string | null
}

/** CTR-02. The upload answers the version it just wrote. */
export interface HiringDocument {
  id: string
  documentTypeId: string
  documentTypeName: string
  version: number
  fileId: string
  fileName: string
  sizeBytes: number
  uploadedAt: string
}

/** CTR-04. Registration answers the contract and what it closed. */
export interface ContractView {
  id: string
  applicationId: string
  fileId: string
  contentHash: string
  signatureDate: string
  signerName: string
  contractType: string
  startDate: string
  templateId: string | null
  endDate: string | null
  registeredAt: string
  vacancyStatus: string
  openings: number
  filledCount: number
  requestFilled: boolean
  candidateName: string | null
}

/** CTR-05. The hash recomputed from the stored file, compared with the registered one. */
export interface ContractVerification {
  contractId: string
  matches: boolean
  registeredHash: string
  computedHash: string
}

/** V2-071. One signing appointment; a reschedule supersedes the previous one. */
export interface SigningAppointment {
  id: string
  applicationId: string
  scheduledAt: string
  durationMin: number
  mode: 'in_person' | 'phone' | 'video'
  place: string | null
  status: 'scheduled' | 'completed' | 'cancelled' | 'superseded'
  reason: string | null
  createdAt: string
}

export function listSigningAppointments(
  token: string,
  applicationId: string,
): Promise<SigningAppointment[]> {
  return apiRequest<SigningAppointment[]>(`/applications/${applicationId}/signing-appointments`, {
    token,
  })
}

export function scheduleSigning(
  token: string,
  applicationId: string,
  body: { scheduledAt: string; durationMin: number; mode: string; place?: string | null },
): Promise<SigningAppointment> {
  return apiRequest<SigningAppointment>(`/applications/${applicationId}/signing-appointments`, {
    method: 'POST',
    body,
    token,
  })
}

export function rescheduleSigning(
  token: string,
  appointmentId: string,
  body: {
    scheduledAt: string
    durationMin: number
    mode: string
    place?: string | null
    reason: string
  },
): Promise<SigningAppointment> {
  return apiRequest<SigningAppointment>(`/signing-appointments/${appointmentId}/reschedule`, {
    method: 'POST',
    body,
    token,
  })
}

export function cancelSigning(
  token: string,
  appointmentId: string,
  reason: string,
): Promise<SigningAppointment> {
  return apiRequest<SigningAppointment>(`/signing-appointments/${appointmentId}/cancel`, {
    method: 'POST',
    body: { reason },
    token,
  })
}

export function getChecklist(token: string, applicationId: string): Promise<DocumentChecklist> {
  return apiRequest<DocumentChecklist>(`/applications/${applicationId}/documents`, { token })
}

/** T-098. The contract the checklist names, read back so a reload reopens the record. */
export function readContract(token: string, contractId: string): Promise<ContractView> {
  return apiRequest<ContractView>(`/contracts/${contractId}`, { token })
}

/**
 * CTR-02. The file is the body and the type names which checklist row it answers. The type travels
 * in the form and in the query, so the binding finds it whichever way the endpoint reads it.
 */
export function uploadDocument(
  token: string,
  applicationId: string,
  documentTypeId: string,
  file: File,
): Promise<HiringDocument> {
  const form = new FormData()
  form.append('file', file)
  form.append('documentTypeId', documentTypeId)

  const query = new URLSearchParams({ documentTypeId })

  return apiRequest<HiringDocument>(
    `/applications/${applicationId}/documents?${query.toString()}`,
    { method: 'POST', body: form, token },
  )
}

/** CTR-03, CTR-04, CTR-06 and CTR-07. The signed contract closes the chair and the vacancy. */
export function registerContract(
  token: string,
  applicationId: string,
  body: {
    file: File
    signatureDate: string
    signerName: string
    contractType: string
    startDate: string
    templateId?: string | null
    endDate?: string | null
  },
): Promise<ContractView> {
  const form = new FormData()
  form.append('file', body.file)

  const query = new URLSearchParams({
    signatureDate: body.signatureDate,
    signerName: body.signerName.trim(),
    contractType: body.contractType,
    startDate: body.startDate,
  })

  if (body.templateId) {
    query.set('templateId', body.templateId)
  }

  if (body.endDate) {
    query.set('endDate', body.endDate)
  }

  return apiRequest<ContractView>(`/applications/${applicationId}/contract?${query.toString()}`, {
    method: 'POST',
    body: form,
    token,
  })
}

/** CTR-05. A mismatch comes back as `CONTRACT_TAMPERED`, with both hashes in the message. */
export function verifyContract(token: string, contractId: string): Promise<ContractVerification> {
  return apiRequest<ContractVerification>(`/contracts/${contractId}/verify`, { token })
}
