import { apiRequest, ApiFailure, type ApiErrorBody } from './client'

/** TEN-02, NOT-01, NOT-03 and PIP-04. The settings the configuration screen reads and writes. */
export interface SettingsView {
  legalName: string
  rfc: string | null
  timezone: string
  currency: string
  offerValidityDays: number
  retentionMonths: number
  slaBusinessDays: number
  approvalLevels: number
  smtpHost: string | null
  smtpPort: number | null
  smtpUser: string | null
  smtpSender: string | null
  smtpReplyTo: string | null
  smtpHasSecret: boolean
  logoKey: string | null
  oidcIssuer: string | null
  oidcClientId: string | null
  oidcHasSecret: boolean
}

export interface SettingsPatch {
  legalName: string
  rfc: string | null
  timezone: string
  currency: string
  offerValidityDays: number
  retentionMonths: number
  slaBusinessDays: number
  approvalLevels: number
  smtpHost: string | null
  smtpPort: number | null
  smtpUser: string | null
  smtpSender: string | null
  smtpReplyTo: string | null
  smtpSecret?: string
  logoKey: string | null
  oidcIssuer: string | null
  oidcClientId: string | null
  oidcSecret?: string
}

export interface SmtpTestResult {
  sent: boolean
  errorCode: string | null
  detail: string | null
}

export interface NotificationTemplate {
  id: string
  key: string
  locale: string
  subject: string
  body: string
  active: boolean
}

export interface PipelineStage {
  id: string
  key: string
  name: string
  kind: 'active' | 'rejected' | 'withdrawn'
  position: number
  slaDays: number
}

export function readSettings(token: string): Promise<SettingsView> {
  return apiRequest<SettingsView>('/settings', { token })
}

export function updateSettings(token: string, patch: SettingsPatch): Promise<SettingsView> {
  return apiRequest<SettingsView>('/settings', { method: 'PATCH', body: patch, token })
}

export function testSmtp(token: string): Promise<SmtpTestResult> {
  return apiRequest<SmtpTestResult>('/settings/smtp/test', { method: 'POST', body: {}, token })
}

export function listTemplates(token: string): Promise<NotificationTemplate[]> {
  return apiRequest<NotificationTemplate[]>('/notification-templates', { token })
}

export function createTemplate(
  token: string,
  body: { key: string; locale: string; subject: string; body: string },
): Promise<NotificationTemplate> {
  return apiRequest<NotificationTemplate>('/notification-templates', {
    method: 'POST',
    body,
    token,
  })
}

export function updateTemplate(
  token: string,
  id: string,
  body: { subject: string; body: string; active: boolean },
): Promise<NotificationTemplate> {
  return apiRequest<NotificationTemplate>(`/notification-templates/${id}`, {
    method: 'PATCH',
    body,
    token,
  })
}

export function listStages(token: string): Promise<PipelineStage[]> {
  return apiRequest<PipelineStage[]>('/pipeline-stages', { token })
}

export function updateStage(
  token: string,
  id: string,
  body: { name: string; slaDays: number },
): Promise<PipelineStage> {
  return apiRequest<PipelineStage>(`/pipeline-stages/${id}`, { method: 'PATCH', body, token })
}

/** SYS-08. The export is a POST that answers a zip; the anchor makes it a download. */
export async function downloadExport(token: string): Promise<void> {
  const response = await fetch('/api/v1/exports', {
    method: 'POST',
    headers: { Authorization: `Bearer ${token}` },
  })

  if (!response.ok) {
    const body = (await response.json().catch(() => null)) as ApiErrorBody | null
    throw new ApiFailure(
      body ?? {
        code: 'UNEXPECTED_RESPONSE',
        message: `La exportación respondió ${response.status}.`,
        correlationId: '',
      },
    )
  }

  const blob = await response.blob()
  const url = URL.createObjectURL(blob)
  const anchor = document.createElement('a')
  anchor.href = url
  anchor.download = 'cantera-export.zip'
  anchor.click()
  URL.revokeObjectURL(url)
}
