import { apiRequest } from './client'

/**
 * V2-022. The portal has its own bearer and its own storage. It lives in sessionStorage: the tab
 * keeps it across a reload for its twelve hours, and closing the tab does not leave a candidate
 * signed in on a shared machine.
 */
const TOKEN_KEY = 'cantera.portal'

interface StoredPortalSession {
  token: string
  expiresAt: number
}

interface PortalAuthResponse {
  accessToken: string
  expiresIn: number
}

export interface PortalRecord {
  candidateId: string
  fullName: string
  email: string
  personal: {
    hasCurp: boolean
    curpMasked: string | null
    hasNss: boolean
    nssMasked: string | null
    birthDate: string | null
    street: string | null
    exteriorNumber: string | null
    interiorNumber: string | null
    neighborhood: string | null
    city: string | null
    state: string | null
    postalCode: string | null
    emergencyName: string | null
    emergencyRelationship: string | null
    emergencyPhone: string | null
  }
  progress: {
    percent: number
    completed: number
    total: number
    sections: { key: string; name: string; status: string; available: boolean; detail: string | null }[]
  }
  nextStep: string
  photo: { fileId: string; mime: string; updatedAt: string } | null
  documents: { id: string; typeKey: string; typeName: string; status: string; reason: string | null }[]
  finalist: { status: string; vacancy: string; updatedAt: string } | null
}

export interface PortalChecklistItem {
  documentTypeId: string
  key: string
  name: string
  required: boolean
  documentId: string | null
  status: string | null
  reason: string | null
  fileId: string | null
  fileName: string | null
  version: number | null
}

export interface PortalChecklist {
  candidateId: string
  complete: boolean
  required: number
  approved: number
  rejected: number
  pending: number
  items: PortalChecklistItem[]
}

export interface PortalRecordInput {
  curp?: string
  nss?: string
  birthDate: string
  street: string
  exteriorNumber: string
  interiorNumber?: string
  neighborhood: string
  city: string
  state: string
  postalCode: string
  emergencyName: string
  emergencyRelationship: string
  emergencyPhone: string
}

export function portalToken(): string | null {
  const raw = sessionStorage.getItem(TOKEN_KEY)

  if (!raw) {
    return null
  }

  try {
    const stored = JSON.parse(raw) as StoredPortalSession

    if (!stored.token || stored.expiresAt <= Date.now()) {
      clearPortalSession()
      return null
    }

    return stored.token
  } catch {
    clearPortalSession()
    return null
  }
}

export function clearPortalSession() {
  sessionStorage.removeItem(TOKEN_KEY)
}

export async function portalSignIn(accessId: string, curp: string): Promise<void> {
  const body = await apiRequest<PortalAuthResponse>('/portal/auth', {
    method: 'POST',
    body: { accessId, curp },
  })

  sessionStorage.setItem(
    TOKEN_KEY,
    JSON.stringify({ token: body.accessToken, expiresAt: Date.now() + body.expiresIn * 1000 }),
  )
}

export function portalRecord(): Promise<PortalRecord> {
  return apiRequest<PortalRecord>('/portal/record', { token: requireToken() })
}

export function updatePortalRecord(input: PortalRecordInput): Promise<PortalRecord> {
  return apiRequest<PortalRecord>('/portal/record', {
    method: 'PUT',
    body: input,
    token: requireToken(),
  })
}

export interface PortalContract {
  applicationId: string | null
  appointment: {
    scheduledAt: string
    mode: string
    place: string | null
    status: string
  } | null
  contract: {
    contractType: string
    signatureDate: string
    startDate: string
    endDate: string | null
  } | null
}

export function portalContract(): Promise<PortalContract> {
  return apiRequest<PortalContract>('/portal/contract', { token: requireToken() })
}

export function portalDocuments(): Promise<PortalChecklist> {
  return apiRequest<PortalChecklist>('/portal/documents', { token: requireToken() })
}

/** V2-038. One question of the published questionnaire with the candidate's saved answer. */
export interface PortalHealthQuestionInfo {
  id: string
  key: string
  text: string
  helpText: string | null
  kind: string
  position: number
  required: boolean
  active: boolean
  options: { id: string; key: string; label: string; position: number; active: boolean }[]
}

export interface PortalHealthAnswer {
  questionId: string
  optionId: string | null
  textValue: string | null
  numberValue: number | null
  booleanValue: boolean | null
}

export interface PortalHealthQuestion {
  question: PortalHealthQuestionInfo
  answer: PortalHealthAnswer | null
  visible: boolean
  required: boolean
}

export interface PortalHealth {
  questionnaireId: string | null
  version: number | null
  status: string
  submitted: boolean
  submittedAt: string | null
  complete: boolean
  answered: number
  required: number
  missingRequired: string[]
  conditions: {
    id: string
    questionId: string
    parentQuestionId: string
    parentOptionId: string
    effect: string
  }[]
  questions: PortalHealthQuestion[]
}

export interface PortalHealthAnswerInput {
  questionId: string
  optionId?: string | null
  textValue?: string | null
  numberValue?: number | null
  booleanValue?: boolean | null
}

export function portalHealth(): Promise<PortalHealth> {
  return apiRequest<PortalHealth>('/portal/health', { token: requireToken() })
}

export function savePortalHealth(
  answers: PortalHealthAnswerInput[],
  submit: boolean,
): Promise<PortalHealth> {
  return apiRequest<PortalHealth>('/portal/health', {
    method: 'PUT',
    body: { answers, submit },
    token: requireToken(),
  })
}

export function uploadPortalPhoto(file: File): Promise<void> {
  const form = new FormData()
  form.append('file', file)

  return apiRequest<void>('/portal/photo', {
    method: 'PUT',
    body: form,
    token: requireToken(),
  })
}

export function uploadPortalDocument(documentTypeId: string, file: File): Promise<void> {
  const form = new FormData()
  form.append('documentTypeId', documentTypeId)
  form.append('file', file)

  return apiRequest<void>('/portal/documents', {
    method: 'POST',
    body: form,
    token: requireToken(),
  })
}

/** The image needs the bearer, so it is fetched as a blob and handed to an object URL. */
export async function portalPhotoUrl(): Promise<string | null> {
  const token = requireToken()
  const response = await fetch('/api/v1/portal/photo', {
    headers: { Authorization: `Bearer ${token}` },
  })

  if (!response.ok) {
    return null
  }

  return URL.createObjectURL(await response.blob())
}

export function portalSession(): Promise<{ candidateId: string }> {
  return apiRequest<{ candidateId: string }>('/portal/session', { token: requireToken() })
}

function requireToken(): string {
  const token = portalToken()

  if (!token) {
    throw new Error('No portal session: the screen was rendered without an access.')
  }

  return token
}
