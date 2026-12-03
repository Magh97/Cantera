import { expect, test, type APIRequestContext, type Page } from '@playwright/test'

/**
 * T-025's criterion: the preview shows the per-row result before confirming, and confirming
 * imports exactly what the preview announced.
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

async function seedPosition(request: APIRequestContext, authorization: { Authorization: string }): Promise<string> {
  const suffix = Math.random().toString(36).slice(2, 8).toUpperCase()

  const unit = await request.post('/api/v1/org-units', {
    headers: authorization,
    data: { code: `RH-${suffix}`, name: `Unidad ${suffix}` },
  })
  expect(unit.ok()).toBeTruthy()
  const unitId = (await unit.json()).id as string

  const position = await request.post('/api/v1/positions', {
    headers: authorization,
    data: { code: `RH-P-${suffix}`, title: `Puesto ${suffix}`, unitId, singleHeadcount: false },
  })
  expect(position.ok()).toBeTruthy()

  return `RH-P-${suffix}`
}

test('the preview shows every row and confirming imports what it announced', async ({ page, request }) => {
  const authorization = { Authorization: `Bearer ${await token(request)}` }
  const positionCode = await seedPosition(request, authorization)
  const suffix = Math.random().toString(36).slice(2, 6).toUpperCase()
  const good = `CSV-${suffix}-1`
  const bad = `CSV-${suffix}-2`

  await signIn(page)
  await page.getByRole('link', { name: 'Catálogos' }).click()
  await page.getByRole('link', { name: 'Personal' }).click()
  await page.getByRole('link', { name: 'Importar desde CSV' }).click()

  const csv = [
    'numero_empleado;nombre_completo;puesto;fecha_ingreso',
    `${good};Persona Importada;${positionCode};2024-03-01`,
    `${bad};Puesto inexistente;NO-EXISTE;2024-03-01`,
  ].join('\n')

  await page.getByLabel('Archivo CSV').setInputFiles({
    name: 'personal.csv',
    mimeType: 'text/csv',
    buffer: Buffer.from(csv, 'utf8'),
  })

  await page.getByRole('button', { name: 'Ver la vista previa' }).click()

  // The preview names the outcome per row and says nothing was stored yet.
  await expect(page.getByText(/Se crearían 1, se actualizarían 0 y se rechazarían 1/)).toBeVisible()
  await expect(page.getByText(/Nada se ha guardado todavía/)).toBeVisible()
  await expect(page.getByRole('cell', { name: good })).toBeVisible()
  await expect(page.getByRole('cell', { name: bad })).toBeVisible()
  await expect(page.getByText('NOT_FOUND', { exact: false })).toBeVisible()

  // Nothing was written: the roster does not have the person yet.
  const before = await (await request.get('/api/v1/employees', { headers: authorization })).json()
  expect(before.some((employee: { employeeNumber: string }) => employee.employeeNumber === good)).toBe(false)

  await page.getByRole('button', { name: /Confirmar e importar 1/ }).click()
  await expect(page.getByRole('heading', { name: 'Importado' })).toBeVisible()
  await expect(page.getByText(/1 creadas, 0 actualizadas y 1 rechazadas/)).toBeVisible()

  const after = await (await request.get('/api/v1/employees', { headers: authorization })).json()
  expect(after.some((employee: { employeeNumber: string }) => employee.employeeNumber === good)).toBe(true)
})

test('a file with an incomplete header is refused whole and says why', async ({ page }) => {
  await signIn(page)
  await page.goto('/catalogos/personal/importar')

  const csv = ['numero_empleado;nombre_completo;puesto', 'X-1;Sin fecha;NO-EXISTE'].join('\n')

  await page.getByLabel('Archivo CSV').setInputFiles({
    name: 'roto.csv',
    mimeType: 'text/csv',
    buffer: Buffer.from(csv, 'utf8'),
  })

  await page.getByRole('button', { name: 'Ver la vista previa' }).click()

  await expect(page.getByRole('alert')).toContainText('CSV_HEADER_INVALID')
  await expect(page.getByRole('alert')).toContainText('no se importó ninguna fila')
  await expect(page.getByRole('heading', { name: 'Vista previa' })).toHaveCount(0)
})
