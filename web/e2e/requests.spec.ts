import { expect, test, type APIRequestContext, type Page } from '@playwright/test'

/**
 * T-034's criterion: leaving the wizard halfway and coming back restores the draft with the same
 * values. The rest proves the replacement branch reads the chair and the exit date off the person
 * who left instead of asking for them again, which is the difference between a form and a record.
 */
const email = process.env.CANTERA_E2E_EMAIL ?? 'admin@acme.test'
const password = process.env.CANTERA_E2E_PASSWORD ?? 'Cantera.2026!'

const justification =
  'El puesto quedó vacante y sostiene la relación con las cuentas de mayor facturación del corredor norte.'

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

async function unit(request: APIRequestContext, authorization: { Authorization: string }, code: string) {
  const response = await request.post('/api/v1/org-units', {
    headers: authorization,
    data: { code, name: `Unidad ${code}` },
  })
  expect(response.ok()).toBeTruthy()

  return (await response.json()).id as string
}

async function position(
  request: APIRequestContext,
  authorization: { Authorization: string },
  data: { code: string; title: string; unitId: string; singleHeadcount?: boolean },
) {
  const response = await request.post('/api/v1/positions', {
    headers: authorization,
    data: { ...data, singleHeadcount: data.singleHeadcount ?? false },
  })
  expect(response.ok()).toBeTruthy()

  return (await response.json()).id as string
}

async function template(
  request: APIRequestContext,
  authorization: { Authorization: string },
  name: string,
  positionId: string,
) {
  const response = await request.post('/api/v1/job-templates', {
    headers: authorization,
    data: {
      name,
      purpose: 'Cubrir la plaza',
      description: 'Descripción del puesto',
      positionId,
      salaryMin: '20000.0000',
      salaryMax: '30000.0000',
      responsibilities: ['Atender la operación'],
      skills: [],
    },
  })
  expect(response.ok()).toBeTruthy()

  return (await response.json()).id as string
}

/** One unit with a chair, its template, and the person who holds it. */
async function seed(request: APIRequestContext, authorization: { Authorization: string }, suffix: string) {
  const unitId = await unit(request, authorization, `WZ-${suffix}`)
  const positionId = await position(request, authorization, {
    code: `WZ-${suffix}-P`,
    title: `Gerencia ${suffix}`,
    unitId,
  })
  await template(request, authorization, `Plantilla ${suffix}`, positionId)

  const employee = await request.post('/api/v1/employees', {
    headers: authorization,
    data: {
      employeeNumber: `WZ-${suffix}-E`,
      fullName: `Bruno Salas ${suffix}`,
      workEmail: `wz-${suffix.toLowerCase()}@acme.test`,
      positionId,
      unitId,
      hireDate: '2021-08-16',
    },
  })
  expect(employee.ok()).toBeTruthy()
  const employeeId = (await employee.json()).id as string

  return { unitId, positionId, employeeId, suffix }
}

test('the draft survives leaving the wizard and coming back', async ({ page, request }) => {
  const authorization = { Authorization: `Bearer ${await token(request)}` }
  const { suffix } = await seed(request, authorization, Math.random().toString(36).slice(2, 6).toUpperCase())

  await signIn(page)
  await page.getByRole('link', { name: 'Solicitudes' }).click()
  await page.getByRole('link', { name: 'Nueva solicitud' }).click()

  await page.getByLabel('Plaza nueva').check()
  await page.locator('#puesto').selectOption(await optionValue(page, '#puesto', `WZ-${suffix}-P`))
  await page.getByLabel('Plantilla del puesto', { exact: true }).selectOption({ index: 1 })
  await page.getByRole('button', { name: 'Continuar' }).click()

  await page.getByLabel('¿Cuántas personas?').fill('3')
  await page.getByRole('button', { name: 'Continuar' }).click()

  await page.getByLabel('Presupuesto mensual').fill('48000')
  await page.getByLabel('Fuente de fondeo').fill('Presupuesto de operación')
  await page.getByRole('button', { name: 'Continuar' }).click()

  await page.getByLabel('Justificación').fill(justification)

  // Walk away to another area and come back: same component, empty memory, one stored draft.
  await page.getByRole('link', { name: 'Inicio' }).click()
  await expect(page.getByRole('heading', { name: 'Inicio' })).toBeVisible()
  await page.getByRole('link', { name: 'Solicitudes' }).click()
  await page.getByRole('link', { name: 'Nueva solicitud' }).click()

  await expect(page.getByText(/Se restauró el borrador/)).toBeVisible()
  await expect(page.getByLabel('Justificación')).toHaveValue(justification)

  // The earlier steps are intact too, not only the one on screen.
  await page.getByRole('button', { name: 'Atrás' }).click()
  await expect(page.getByLabel('Presupuesto mensual')).toHaveValue('48000')
  await expect(page.getByLabel('Fuente de fondeo')).toHaveValue('Presupuesto de operación')

  await page.getByRole('button', { name: 'Atrás' }).click()
  await expect(page.getByLabel('¿Cuántas personas?')).toHaveValue('3')

  await page.getByRole('button', { name: 'Atrás' }).click()
  await expect(page.locator('#puesto option:checked')).toContainText(`WZ-${suffix}-P`)
})

/** The option whose text carries a code: the list is long and the value is a uuid. */
async function optionValue(page: Page, selector: string, contains: string): Promise<string> {
  return page.evaluate(
    ({ selector: query, needle }) => {
      const select = document.querySelector(query) as HTMLSelectElement | null
      return [...(select?.options ?? [])].find((option) => option.textContent?.includes(needle))?.value ?? ''
    },
    { selector, needle: contains },
  )
}

test('a replacement reads the chair and the exit date from the person who left', async ({ page, request }) => {
  const authorization = { Authorization: `Bearer ${await token(request)}` }
  const { suffix, employeeId } = await seed(request, authorization, Math.random().toString(36).slice(2, 6).toUpperCase())

  const terminated = await request.post(`/api/v1/employees/${employeeId}/terminate`, {
    headers: authorization,
    data: { kind: 'voluntary', date: '2026-11-14', reason: 'Renuncia voluntaria; se va a otra empresa del sector' },
  })
  expect(terminated.ok()).toBeTruthy()

  await signIn(page)
  await page.getByRole('link', { name: 'Solicitudes' }).click()
  await page.getByRole('link', { name: 'Nueva solicitud' }).click()

  await page.getByLabel('Reemplazo').check()
  await page.getByLabel('Persona que salió').selectOption(employeeId)

  // The chair and the date are read off the record, in a sheet, not in fields that could disagree.
  await expect(page.getByText(`WZ-${suffix}-P`).first()).toBeVisible()
  await expect(page.getByText('14 nov 2026')).toBeVisible()
  await expect(page.getByLabel('Puesto', { exact: true })).toHaveCount(0)

  await page.getByLabel('Plantilla del puesto', { exact: true }).selectOption({ index: 1 })
  await page.getByRole('button', { name: 'Continuar' }).click()
  await page.getByRole('button', { name: 'Continuar' }).click()

  // Step 3 explains that the date is inherited and offers no field to type another one.
  await expect(page.getByText(/La fecha de inicio de un reemplazo es la fecha de salida/)).toBeVisible()
  await expect(page.getByLabel('Fecha objetivo de inicio (opcional)')).toHaveCount(0)

  await page.getByLabel('Presupuesto mensual').fill('52000')
  await page.getByLabel('Fuente de fondeo').fill('Presupuesto de operación')
  await page.getByRole('button', { name: 'Continuar' }).click()
  await page.getByLabel('Justificación').fill(justification)

  await page.getByRole('button', { name: 'Crear solicitud' }).click()

  await expect(page.getByRole('heading', { name: 'Solicitud creada' })).toBeVisible()
  await expect(page.getByText('Reemplazo')).toBeVisible()

  await page.getByRole('button', { name: 'Enviar a aprobación' }).click()

  await expect(page.getByRole('heading', { name: 'Solicitud enviada' })).toBeVisible()
  await expect(page.getByText(/Quedó pendiente de aprobación/)).toBeVisible()
})
