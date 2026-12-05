import { apiRequest } from './client'

/** TEN-05. The licence state, its exact dates and the code that blocks sign-in. */
export interface LicenseStatus {
  state: 'unlicensed' | 'valid' | 'invalid' | 'expired' | 'not_yet_valid'
  key: string | null
  blocksSignIn: boolean
  seats: number | null
  issuedOn: string | null
  expiresOn: string | null
  tenant: string | null
  code: string | null
  detail: string | null
}

export function readLicense(token: string): Promise<LicenseStatus> {
  return apiRequest<LicenseStatus>('/license', { token })
}

/** The signed file travels as the document it is; the API verifies before writing. */
export function activateLicense(token: string, document: string): Promise<LicenseStatus> {
  return apiRequest<LicenseStatus>('/license/activate', {
    method: 'POST',
    body: { document },
    token,
  })
}
