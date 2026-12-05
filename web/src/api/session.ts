import { apiRequest, ApiFailure } from './client'

export interface Profile {
  id: string
  email: string
  fullName: string
  mfaEnabled: boolean
  roles: string[]
}

interface TokenPair {
  accessToken: string
  refreshToken: string
  expiresIn: number
}

interface LoginResponse {
  accessToken: string | null
  refreshToken: string | null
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
 * The access token lives in memory, so a script that reads storage gets nothing. The
 * refresh token survives a reload because a recruiter refreshing the tab should not sign
 * in again; it is the one value the browser keeps, and it is single-use by design, so a
 * stolen copy is detected the moment both sides try to rotate it.
 */
const REFRESH_KEY = 'cantera.refresh'

let accessToken: string | null = null

/**
 * The account signed in, for the few places that need to key something by person — a draft, for
 * instance, so the next user of the same machine does not open somebody else's half-written request.
 */
let signedIn: Profile | null = null

export function signedInProfile(): Profile | null {
  return signedIn
}

function storeRefreshToken(token: string | null) {
  if (token === null) {
    localStorage.removeItem(REFRESH_KEY)
    return
  }
  localStorage.setItem(REFRESH_KEY, token)
}

function remember(pair: TokenPair) {
  accessToken = pair.accessToken
  storeRefreshToken(pair.refreshToken)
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
  storeRefreshToken(null)
}

export async function signIn(email: string, password: string, code?: string): Promise<SignInResult> {
  const body = await apiRequest<LoginResponse>('/auth/login', {
    method: 'POST',
    body: { email, password, code },
  })

  if (body.accessToken && body.refreshToken) {
    remember({
      accessToken: body.accessToken,
      refreshToken: body.refreshToken,
      expiresIn: body.expiresIn ?? 0,
    })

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

  if (body.accessToken && body.refreshToken) {
    remember({
      accessToken: body.accessToken,
      refreshToken: body.refreshToken,
      expiresIn: body.expiresIn ?? 0,
    })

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

/** Returns the profile when a stored refresh token still rotates, null when it does not. */
export async function resume(): Promise<Profile | null> {
  const stored = localStorage.getItem(REFRESH_KEY)
  if (!stored) {
    return null
  }

  try {
    const pair = await apiRequest<TokenPair>('/auth/refresh', { method: 'POST', body: { refreshToken: stored } })
    remember(pair)
    return await loadProfile()
  } catch {
    forget()
    return null
  }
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

