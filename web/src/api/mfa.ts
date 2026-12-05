import { apiRequest } from './client'

/** IAM-09. What enrollment shows once; the server never returns the secret again. */
export interface MfaEnrollment {
  secret: string
  otpauthUri: string
}

export function enrollMfa(token: string): Promise<MfaEnrollment> {
  return apiRequest<MfaEnrollment>('/auth/mfa/enroll', { method: 'POST', token })
}

export function confirmMfa(token: string, secret: string, code: string): Promise<{ enabled: boolean }> {
  return apiRequest<{ enabled: boolean }>('/auth/mfa/confirm', {
    method: 'POST',
    body: { secret, code },
    token,
  })
}
