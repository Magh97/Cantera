import { apiRequest, ApiFailure } from './client'

export interface Profile {
  id: string
  email: string
  fullName: string
  mfaEnabled: boolean
  mustChangePassword: boolean
  roles: string[]
}

interface TokenPair {
  accessToken: string
  expiresIn: number
}

interface LoginResponse {
  accessToken: string | null
  expiresIn: number | null
  mfaRequired: boolean
  mfaEnrollmentRequired: boolean
  mfaChallenge: string | null
  mfaEnrollmentToken: string | null
  mfaExpiresIn: number | null
}

/** IAM-09: the password alone gives one of three answers, and only the first is a session. */
export type SignInResult =
  | { kind: 'session'; profile: Profile }
  | { kind: 'challenge'; challenge: string }
  | { kind: 'enrollment'; ticket: string }

/**
 * The access token lives in memory. The refresh token lives in an HttpOnly, SameSite=Strict
 * cookie scoped to /api/v1/auth, so a script cannot read it and no storage holds it. A reload
 * asks /auth/refresh, which rotates the cookie and answers a new access token.
 */
let accessToken: string | null = null

/**
 * The account signed in, for the few places that need to key something by person — a draft, for
 * instance, so the next user of the same machine does not open somebody else's half-written request.
 */
let signedIn: Profile | null = null

export function signedInProfile(): Profile | null {
  return signedIn
}

function remember(pair: { accessToken: string; expiresIn: number }) {
  accessToken = pair.accessToken
}

export function currentToken(): string {
  if (!accessToken) {
    throw new Error('No session: the screen was rendered without a signed-in account.')
  }

  return accessToken
}

export function forget() {
  accessToken = null
  signedIn = null

  // A browser that signed in before the cookie change may still hold the legacy copy.
  try {
    localStorage.removeItem('cantera.refresh')
    document.cookie = 'cantera_auth=; Max-Age=0; path=/'
  } catch {
    // Storage unavailable: there is nothing to clean.
  }
}

export async function signIn(email: string, password: string, code?: string): Promise<SignInResult> {
  const body = await apiRequest<LoginResponse>('/auth/login', {
    method: 'POST',
    body: { email, password, code },
  })

  if (body.accessToken) {
    remember({ accessToken: body.accessToken, expiresIn: body.expiresIn ?? 0 })

    return { kind: 'session', profile: await loadProfile() }
  }

  if (body.mfaEnrollmentRequired && body.mfaEnrollmentToken) {
    return { kind: 'enrollment', ticket: body.mfaEnrollmentToken }
  }

  if (body.mfaRequired && body.mfaChallenge) {
    return { kind: 'challenge', challenge: body.mfaChallenge }
  }

  throw new ApiFailure({
    code: 'UNEXPECTED_RESPONSE',
    message: 'La respuesta de acceso no trae sesión, reto ni ticket.',
    correlationId: '',
  })
}

/** The second step: the code behind a challenge becomes the session. */
export async function verifyMfa(challenge: string, code: string): Promise<Profile> {
  const pair = await apiRequest<TokenPair>('/auth/mfa/verify', {
    method: 'POST',
    body: { challenge, code },
  })

  remember(pair)
  return loadProfile()
}

/** V2-005. The invitation link is the credential until the password is chosen. */
export async function acceptInvitation(token: string, password: string): Promise<Profile> {
  const pair = await apiRequest<TokenPair>('/auth/invitations/accept', {
    method: 'POST',
    body: { token, password },
  })

  remember(pair)
  return loadProfile()
}

/** IAM-08. The directory leaves a one-time ticket; this is the only place it becomes a session. */
export type OidcExchangeResult =
  | { kind: 'session'; profile: Profile }
  | { kind: 'challenge'; challenge: string }

export async function exchangeOidc(ticket: string): Promise<OidcExchangeResult> {
  const body = await apiRequest<LoginResponse>('/auth/oidc/exchange', {
    method: 'POST',
    body: { ticket },
  })

  if (body.accessToken) {
    remember({ accessToken: body.accessToken, expiresIn: body.expiresIn ?? 0 })

    return { kind: 'session', profile: await loadProfile() }
  }

  if (body.mfaRequired && body.mfaChallenge) {
    return { kind: 'challenge', challenge: body.mfaChallenge }
  }

  throw new ApiFailure({
    code: 'UNEXPECTED_RESPONSE',
    message: 'La respuesta del directorio no trae sesión ni reto.',
    correlationId: '',
  })
}

export function oidcEnabled(): Promise<boolean> {
  return apiRequest<{ enabled: boolean }>('/auth/oidc/status').then((status) => status.enabled)
}

/** Returns the profile when the refresh cookie still rotates, null when it does not. */
export async function resume(): Promise<Profile | null> {
  // The marker is readable; the refresh cookie is HttpOnly. Without it, this is an anonymous visit
  // and asking /auth/refresh would only log a 401 in the console.
  if (!document.cookie.split('; ').some((entry) => entry.startsWith('cantera_auth='))) {
    return null
  }

  try {
    const pair = await apiRequest<TokenPair>('/auth/refresh', { method: 'POST' })
    remember(pair)
    return await loadProfile()
  } catch {
    forget()
    return null
  }
}

/**
 * S-08. Replaces the signed-in account's password. The API revokes every other session family and
 * answers a fresh one, so the caller keeps working without signing in again.
 */
export async function changePassword(currentPassword: string, newPassword: string): Promise<Profile> {
  const pair = await apiRequest<TokenPair>('/auth/change-password', {
    method: 'POST',
    token: accessToken,
    body: { currentPassword, newPassword },
  })

  remember(pair)
  return loadProfile()
}

async function loadProfile(): Promise<Profile> {
  const profile = await apiRequest<Profile>('/auth/me', { token: accessToken })
  signedIn = profile
  return profile
}

export async function signOut(): Promise<void> {
  try {
    await apiRequest<void>('/auth/logout', { method: 'POST', token: accessToken })
  } finally {
    forget()
  }
}

