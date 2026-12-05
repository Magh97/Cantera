import { expect, test, type APIRequestContext } from '@playwright/test'

/**
 * T-138. The directory flow against a real provider, not a stub: Keycloak, started by the
 * `oidc` compose profile, serves discovery, the authorization form, the token endpoint and
 * JWKS. The tenant is configured through the API, the browser signs in on Keycloak's own form
 * and comes back to the shell.
 *
 * The account is its own (`directorio@acme.test`): the stub spec links the administrator, and
 * one directory subject per account keeps the two specs independent. The Keycloak user has a
 * fixed id, so the subject survives a reimport; reset-dev-data.sql clears the link before a run.
 */
const enabled = process.env.CANTERA_E2E_KEYCLOAK === '1'
const issuer = process.env.CANTERA_E2E_KEYCLOAK_ISSUER ?? 'http://localhost:8082/realms/cantera'
const adminEmail = process.env.CANTERA_E2E_EMAIL ?? 'admin@acme.test'
const password = process.env.CANTERA_E2E_PASSWORD ?? 'Cantera.2026!'
const directoryEmail = 'directorio@acme.test'

test.skip(!enabled, 'Start the oidc profile (scripts/e2e.ps1 does) to run the real issuer.')

test('a real issuer signs in through its own form and returns with a session', async ({
  page,
  request,
}) => {
  const authorization = { Authorization: `Bearer ${await adminToken(request)}` }

  // A 409 means a previous run created it; either way the account exists with no subject
  // because reset-dev-data.sql cleared the link.
  const created = await request.post('/api/v1/users', {
    headers: authorization,
    data: {
      email: directoryEmail,
      fullName: 'Cuenta Directorio',
      password,
      roles: ['recruiter'],
    },
  })
  expect([201, 409]).toContain(created.status())

  const configure = await request.patch('/api/v1/settings', {
    headers: authorization,
    data: { oidcIssuer: issuer, oidcClientId: 'cantera-e2e' },
  })
  expect(configure.ok()).toBeTruthy()

  try {
    await page.goto('/')
    await expect(page.getByRole('button', { name: 'Acceso con el directorio' })).toBeVisible()
    await page.getByRole('button', { name: 'Acceso con el directorio' }).click()

    // Keycloak's own form, not ours: the ids are its contract, not a localization guess.
    await page.locator('#username').fill(directoryEmail)
    await page.locator('#password').fill(password)
    await page.locator('#kc-login').click()

    await expect(page.getByRole('navigation', { name: 'Áreas' })).toBeVisible({ timeout: 30_000 })
    await expect(page.getByText(directoryEmail)).toBeVisible()
  } finally {
    // The suite leaves the tenant without a directory: a provider left configured would point the
    // next run at whatever happens to be on 8082.
    const clear = await request.patch('/api/v1/settings', {
      headers: authorization,
      data: { oidcIssuer: null },
    })
    expect(clear.ok()).toBeTruthy()
  }
})

async function adminToken(request: APIRequestContext): Promise<string> {
  const response = await request.post('/api/v1/auth/login', {
    data: { email: adminEmail, password },
  })
  expect(response.ok()).toBeTruthy()

  return (await response.json()).accessToken as string
}
