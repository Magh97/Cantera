import { apiRequest } from './client'

export interface Profile {
  id: string
  email: string
  fullName: string
  roles: string[]
}

interface TokenPair {
  accessToken: string
  refreshToken: string
  expiresIn: number
}

/**
 * The access token lives in memory, so a script that reads storage gets nothing. The
 * refresh token survives a reload because a recruiter refreshing the tab should not sign
 * in again; it is the one value the browser keeps, and it is single-use by design, so a
 * stolen copy is detected the moment both sides try to rotate it.
 */
const REFRESH_KEY = 'cantera.refresh'

let accessToken: string | null = null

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
  storeRefreshToken(null)
}

export async function signIn(email: string, password: string): Promise<Profile> {
  const pair = await apiRequest<TokenPair>('/auth/login', { method: 'POST', body: { email, password } })
  remember(pair)
  return loadProfile()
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
  return apiRequest<Profile>('/auth/me', { token: accessToken })
}

export async function signOut(): Promise<void> {
  try {
    await apiRequest<void>('/auth/logout', { method: 'POST', token: accessToken })
  } finally {
    forget()
  }
}

