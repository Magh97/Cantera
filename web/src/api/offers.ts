import { apiRequest } from './client'

/**
 * OFF-01 to OFF-04. The offer as the API writes it. Money arrives as a string because the
 * database keeps `numeric(19,4)`; the screen formats it and never rounds it into a float.
 */
export interface OfferView {
  id: string
  applicationId: string
  salaryMonthly: string
  startDate: string
  contractType: 'permanent' | 'temporary' | 'internship' | 'other'
  benefits: string | null
  bandOverrideReason: string | null
  status: 'draft' | 'extended' | 'accepted' | 'declined' | 'expired'
  expiresOn: string | null
  respondedAt: string | null
  responseEvidence: string | null
  bandMin: string
  bandMax: string
  candidateName: string | null
}

export interface CreateOfferBody {
  salaryMonthly?: string
  startDate: string
  contractType?: string
  benefits?: string | null
  overrideReason?: string | null
}

/** OFF-01. The offer already belongs to the application; a 404 here means "not created yet". */
export function readOffer(token: string, applicationId: string): Promise<OfferView> {
  return apiRequest<OfferView>(`/applications/${applicationId}/offer`, { token })
}

/** OFF-01 and OFF-02. Without a salary the API starts from the midpoint of the frozen band. */
export function createOffer(
  token: string,
  applicationId: string,
  body: CreateOfferBody,
): Promise<OfferView> {
  return apiRequest<OfferView>(`/applications/${applicationId}/offer`, {
    method: 'POST',
    body,
    token,
  })
}

/** OFF-03. An empty expiry lets the API apply the tenant's configured business days. */
export function extendOffer(
  token: string,
  offerId: string,
  expiresOn: string | null,
): Promise<OfferView> {
  return apiRequest<OfferView>(`/offers/${offerId}/extend`, {
    method: 'POST',
    body: { expiresOn },
    token,
  })
}

/** OFF-04. A response is accepted or declined, and it carries its evidence. */
export function respondOffer(
  token: string,
  offerId: string,
  response: 'accepted' | 'declined',
  evidence: string,
): Promise<OfferView> {
  return apiRequest<OfferView>(`/offers/${offerId}/response`, {
    method: 'POST',
    body: { response, evidence },
    token,
  })
}

/** OFF-05. The letter needs the bearer to fetch it, but the file itself carries none. */
export async function downloadOfferLetter(token: string, offerId: string): Promise<void> {
  const response = await fetch(`/api/v1/offers/${offerId}/letter`, {
    headers: { Authorization: `Bearer ${token}` },
  })

  if (!response.ok) {
    throw new Error(`LETTER ${response.status}`)
  }

  const blob = await response.blob()
  const url = URL.createObjectURL(blob)
  const anchor = document.createElement('a')
  anchor.href = url
  anchor.download = `carta-oferta-${offerId.slice(-8)}.pdf`
  anchor.click()
  URL.revokeObjectURL(url)
}
