import { expect, test, type APIRequestContext, type Page } from '@playwright/test'

/**
 * T-120's criteria in the browser: a mail template is edited and saved from the same screen that
 * holds the tenant record, and the test send says what the server answered instead of spinning.
 * The SMTP host is restored through the API so the suite leaves the tenant as it found it.
 */
const email = process.env.CANTERA_E2E_EMAIL ?? 'admin@acme.test'
const password = process.env.CANTERA_E2E_PASSWORD ?? 'Cantera.2026!'

interface SettingsSnapshot {
  smtpHost: string | null
  smtpPort: number | null
  smtpUser: string | null
  smtpSender: string | null
  smtpReplyTo: string | null
}

async function token(request: APIRequestContext): Promise<string> {
  const response = await request.post('/api/v1/auth/login', { data: { email, password } })
  expect(response.ok()).toBeTruthy()

  return (await response.json()).accessToken as string
}

async function signIn(page: Page) {
  await page.goto('/')
  await page.getByLabel('Correo corporativo').fill(email)
  await page.getByLabel('Contraseña').fill(password)
  await page.getByRole('button', { name: 'Entrar' }).click()
  await expect(page.getByRole('navigation', { name: 'Áreas' })).toBeVisible()
}

test('a mail template is edited and saved from the settings screen', async ({ page }) => {
  const key = `e2e_settings_${Math.random().toString(36).slice(2, 8)}`

  await signIn(page)
  await page.getByRole('link', { name: 'Administración' }).click()
  await expect(page.getByRole('heading', { name: 'Configuración' })).toBeVisible()

  await page.getByRole('tab', { name: 'Plantillas' }).click()
  await page.getByLabel('Clave').fill(key)
  await page.getByLabel('Asunto').fill('Asunto original de la prueba')
  await page.getByLabel('Cuerpo').fill('Cuerpo original de la prueba.')
  await page.getByRole('button', { name: 'Crear la plantilla' }).click()

  const row = page.locator('article.panel', { hasText: key })
  await expect(row).toContainText('Asunto original de la prueba')

  await row.getByRole('button', { name: 'Editar' }).click()
  await row.getByLabel('Asunto').fill('Asunto corregido de la prueba')
  await row.getByRole('button', { name: 'Guardar la plantilla' }).click()

  await expect(row).toContainText('Asunto corregido de la prueba')
  await expect(row).not.toContainText('Asunto original de la prueba')
})

test('the test send reports the code the SMTP server answered', async ({ page, request }) => {
  const authorization = { Authorization: `Bearer ${await token(request)}` }
  const before = await request.get('/api/v1/settings', { headers: authorization })
  expect(before.ok()).toBeTruthy()
  const snapshot = (await before.json()) as SettingsSnapshot

  try {
    await signIn(page)
    await page.getByRole('link', { name: 'Administración' }).click()
    await page.getByRole('tab', { name: 'Correo' }).click()

    await page.getByLabel('Servidor').fill('127.0.0.1')
    await page.getByLabel('Puerto').fill('1')
    await page.getByLabel('Remitente').fill(email)
    await page.getByRole('button', { name: 'Guardar y enviar prueba' }).click()

    await expect(page.getByText('El servidor rechazó la prueba:')).toBeVisible()
  } finally {
    const restore = await request.patch('/api/v1/settings', {
      headers: authorization,
      data: snapshot,
    })
    expect(restore.ok()).toBeTruthy()
  }
})
