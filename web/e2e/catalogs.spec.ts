import { expect, test, type APIRequestContext, type Page } from '@playwright/test'

/**
 * T-024's criterion: the counter blocks the save when the text passes the channel's limit, and the
 * message names that limit. The three catalogue screens are reached from the strip they share.
 */
const email = process.env.CANTERA_E2E_EMAIL ?? 'admin@acme.test'
const password = process.env.CANTERA_E2E_PASSWORD ?? 'Cantera.2026!'

async function signIn(page: Page) {
  await page.goto('/')
  await page.getByLabel('Correo corporativo').fill(email)
  await page.getByLabel('Contraseña').fill(password)
  await page.getByRole('button', { name: 'Entrar' }).click()
  await expect(page.getByRole('navigation', { name: 'Áreas' })).toBeVisible()
}

async function token(request: APIRequestContext): Promise<string> {
  const response = await request.post('/api/v1/auth/login', { data: { email, password } })
  expect(response.ok()).toBeTruthy()

  return (await response.json()).accessToken as string
}

test('the counter blocks the save and names the limit of the channel', async ({ page }) => {
  await signIn(page)
  await page.getByRole('link', { name: 'Catálogos' }).click()
  await page.getByRole('link', { name: 'Publicación' }).click()

  await page.getByLabel('Nombre').fill(`Prueba límite ${Math.random().toString(36).slice(2, 6)}`)
  await page.getByLabel('Título').fill('{title} en {unit}')
  await page.getByLabel('Límite del canal').fill('60')
  await page.getByLabel('Cuerpo').fill('{body}')

  // Inside the limit: the counter is quiet and the save is available.
  await expect(page.getByText(/^\d+ \/ 60 caracteres$/)).toBeVisible()
  await expect(page.getByRole('button', { name: 'Guardar plantilla' })).toBeEnabled()

  // Over the limit: the counter turns, the message names the limit, and the button is disabled.
  await page.getByLabel('Cuerpo').fill(`${'x'.repeat(80)} {body}`)
  await expect(page.getByText(/El texto pasa el límite de/)).toBeVisible()
  await expect(page.getByText(/de 60 caracteres/)).toBeVisible()
  await expect(page.getByRole('button', { name: 'Guardar plantilla' })).toBeDisabled()
})

test('the three catalogues are reachable from the strip they share', async ({ page, request }) => {
  const authorization = { Authorization: `Bearer ${await token(request)}` }

  // A template that asks for one document type, so the "en uso" mark has something to show.
  const types = await (await request.get('/api/v1/document-types', { headers: authorization })).json()
  const identification = types.find((type: { key: string }) => type.key === 'identification')

  await signIn(page)
  await page.goto('/catalogos')
  await expect(page.getByRole('heading', { name: 'Plantillas de puesto' })).toBeVisible()

  await page.getByRole('link', { name: 'Canales' }).click()
  await expect(page.getByRole('heading', { name: 'Canales' })).toBeVisible()
  await expect(page.getByRole('cell', { name: 'linkedin', exact: true }).first()).toBeVisible()

  await page.getByRole('link', { name: 'Tipos de documento' }).click()
  await expect(page.getByRole('heading', { name: 'Tipos de documento' })).toBeVisible()
  await expect(page.getByRole('row', { name: new RegExp(identification.key) })).toBeVisible()

  await page.getByRole('link', { name: 'Publicación' }).click()
  await expect(page.getByRole('heading', { name: 'Plantillas de publicación' })).toBeVisible()
})
