import { expect, test, type APIRequestContext, type Page } from '@playwright/test'

/**
 * T-023's criterion in the browser: the editor saves, and the list shows the version and the band
 * with its figures aligned. The setup goes through the proxy the app already uses, so the test
 * needs no TLS exception of its own.
 */
const email = process.env.CANTERA_E2E_EMAIL ?? 'admin@acme.test'
const password = process.env.CANTERA_E2E_PASSWORD ?? 'Cantera.2026!'

async function token(request: APIRequestContext): Promise<string> {
  const response = await request.post('/api/v1/auth/login', { data: { email, password } })
  expect(response.ok()).toBeTruthy()

  return (await response.json()).accessToken as string
}

async function seedPosition(request: APIRequestContext, authorization: { Authorization: string }): Promise<string> {
  const suffix = Math.random().toString(36).slice(2, 8).toUpperCase()

  const unit = await request.post('/api/v1/org-units', {
    headers: authorization,
    data: { code: `UI-${suffix}`, name: `Unidad ${suffix}` },
  })
  expect(unit.ok()).toBeTruthy()
  const unitId = (await unit.json()).id as string

  const position = await request.post('/api/v1/positions', {
    headers: authorization,
    data: { code: `UI-P-${suffix}`, title: `Puesto ${suffix}`, unitId, singleHeadcount: false },
  })
  expect(position.ok()).toBeTruthy()

  return (await position.json()).id as string
}

async function signIn(page: Page) {
  await page.goto('/')
  await page.getByLabel('Correo corporativo').fill(email)
  await page.getByLabel('Contraseña').fill(password)
  await page.getByRole('button', { name: 'Entrar' }).click()
  await expect(page.getByRole('navigation', { name: 'Áreas' })).toBeVisible()
}

test('the editor saves and the list shows the version and the aligned band', async ({ page, request }) => {
  const authorization = { Authorization: `Bearer ${await token(request)}` }
  const positionId = await seedPosition(request, authorization)
  const name = `Analista UI ${Math.random().toString(36).slice(2, 7)}`

  await signIn(page)
  await page.getByRole('link', { name: 'Catálogos' }).click()
  await page.getByRole('button', { name: 'Nueva plantilla' }).click()

  await page.getByLabel('Nombre de la plantilla').fill(name)
  await page.getByLabel('Propósito').fill('Mantener el inventario al día')
  await page.getByLabel('Descripción').fill('Recibe, registra y despacha mercancía.')
  await page.getByLabel('Puesto').selectOption(positionId)
  await page.getByLabel('Sueldo mínimo mensual').fill('18000')
  await page.getByLabel('Sueldo máximo mensual').fill('24500')
  await page.getByLabel('Responsabilidad 1', { exact: true }).fill('Verificar existencias')
  await page.getByRole('button', { name: 'Agregar responsabilidad' }).click()
  await page.getByLabel('Responsabilidad 2', { exact: true }).fill('Registrar entradas')

  // The responsibilities reorder with the keyboard, and the order is what gets stored.
  await page.getByRole('button', { name: 'Subir responsabilidad 2' }).press('Enter')
  await expect(page.getByLabel('Responsabilidad 1', { exact: true })).toHaveValue('Registrar entradas')

  await page.getByRole('button', { name: 'Agregar competencia' }).click()
  await page.getByLabel('Competencia 1', { exact: true }).fill('Excel')
  await page.getByRole('button', { name: 'Guardar plantilla' }).click()

  // Back in the catalogue, the row carries version 1 and the band with two decimals.
  const row = page.getByRole('row', { name: new RegExp(name) })
  await expect(row).toBeVisible()
  await expect(row.getByText('$18,000.00 – $24,500.00')).toBeVisible()
  await expect(row.locator('td').nth(3)).toHaveText('1')

  // Editing produces version 2 and the list follows without a reload of the whole app.
  await row.getByRole('link', { name }).click()
  await page.getByLabel('Sueldo máximo mensual').fill('26000')
  await page.getByRole('button', { name: 'Guardar como nueva versión' }).click()

  const version2 = page.getByRole('row', { name: new RegExp(name) })
  await expect(version2.locator('td').nth(3)).toHaveText('2')
  await expect(version2.getByText('$18,000.00 – $26,000.00')).toBeVisible()
})

test('an inverted band is refused on the field, not in a generic banner', async ({ page, request }) => {
  const authorization = { Authorization: `Bearer ${await token(request)}` }
  const positionId = await seedPosition(request, authorization)

  await signIn(page)
  await page.goto('/catalogos/plantillas/nueva')

  await page.getByLabel('Nombre de la plantilla').fill(`Banda rota ${Math.random().toString(36).slice(2, 6)}`)
  await page.getByLabel('Propósito').fill('Propósito')
  await page.getByLabel('Descripción').fill('Descripción de la plantilla.')
  await page.getByLabel('Puesto').selectOption(positionId)
  await page.getByLabel('Sueldo mínimo mensual').fill('30000')
  await page.getByLabel('Sueldo máximo mensual').fill('20000')
  await page.getByLabel('Responsabilidad 1', { exact: true }).fill('Una responsabilidad')
  await page.getByRole('button', { name: 'Guardar plantilla' }).click()

  await expect(page.getByRole('alert')).toContainText('SALARY_BAND_INVALID')
  await expect(page.getByLabel('Sueldo máximo mensual')).toHaveAttribute('aria-invalid', 'true')
})


