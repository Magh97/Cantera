import { expect, test, type APIRequestContext, type Page } from '@playwright/test'
import { totp } from './support/totp'

/**
 * T-125 and IAM-09 in the browser. The suite runs with enforcement off so the other specs keep
 * signing in with a password; this spec proves the flows that do not depend on the policy: an
 * administrator enrolls a factor from the security screen, the secret is shown once, and after that
 * the password alone earns a challenge, never a session.
 */
const adminEmail = process.env.CANTERA_E2E_EMAIL ?? 'admin@acme.test'
const password = 'Cantera.2026!'

async function adminToken(request: APIRequestContext): Promise<string> {
  const response = await request.post('/api/v1/auth/login', {
    data: { email: adminEmail, password },
  })
  expect(response.ok()).toBeTruthy()

  return (await response.json()).accessToken as string
}

async function signInWithPassword(page: Page, email: string, secret?: string) {
  await page.goto('/')
  await page.getByLabel('Correo corporativo').fill(email)
  await page.getByLabel('Contraseña').fill(password)
  await page.getByRole('button', { name: 'Entrar' }).click()

  if (secret) {
    await page.getByLabel('Código de verificación').fill(totp(secret))
    await page.getByRole('button', { name: 'Verificar el código' }).click()
  }

  await expect(page.getByRole('navigation', { name: 'Áreas' })).toBeVisible()
}

test('an administrator enrolls a factor and then needs the code to sign in', async ({ page, request }) => {
  const token = await adminToken(request)
  const email = `mfa-ui-${Date.now()}@acme.test`

  const created = await request.post('/api/v1/users', {
    headers: { Authorization: `Bearer ${token}` },
    data: { email, fullName: `Cuenta MFA ${email}`, password, roles: ['administrator'] },
  })
  expect(created.ok()).toBeTruthy()

  await signInWithPassword(page, email)

  await page.getByRole('link', { name: 'Seguridad' }).click()
  await page.getByRole('button', { name: 'Inscribir el segundo factor' }).click()

  const secret = ((await page.locator('.login__secret').first().textContent()) ?? '').trim()
  expect(secret).toMatch(/^[A-Z2-7]{32}$/)

  await page.getByLabel('Código de verificación').fill(totp(secret, Date.now() - 30_000))
  await page.getByRole('button', { name: 'Confirmar el segundo factor' }).click()
  await expect(page.getByText('Segundo factor activo')).toBeVisible()
  await expect(page.locator('.login__secret')).toHaveCount(0)

  await page.getByRole('button', { name: 'Salir' }).click()

  // The password alone no longer opens the session: the code step appears.
  await page.getByLabel('Correo corporativo').fill(email)
  await page.getByLabel('Contraseña').fill(password)
  await page.getByRole('button', { name: 'Entrar' }).click()
  await expect(page.getByLabel('Código de verificación')).toBeVisible()

  await page.getByLabel('Código de verificación').fill('000000')
  await page.getByRole('button', { name: 'Verificar el código' }).click()
  await expect(page.getByRole('alert')).toContainText('MFA_CODE_INVALID')

  await page.getByLabel('Código de verificación').fill(totp(secret))
  await page.getByRole('button', { name: 'Verificar el código' }).click()
  await expect(page.getByRole('navigation', { name: 'Áreas' })).toBeVisible()

  // The profile carries the flag, so the security screen knows the factor is already on.
  await page.getByRole('link', { name: 'Seguridad' }).click()
  await expect(page.getByText('Segundo factor activo')).toBeVisible()
})
