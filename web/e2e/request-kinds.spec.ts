import { expect, test, type APIRequestContext, type Page } from '@playwright/test'
import { adminEmail, adminPassword, created, tokenOf, type Headers } from './support/portalSetup'

/**
 * V2-054. The request kinds in the browser: a temporary request is scheduled and its schedule is
 * cancelled, and a termination is raised from the wizard, approved by direction and leaves the
 * employee terminated without a vacancy.
 */
const password = 'Cantera.2026!'
const justification =
  'La plaza sostiene una parte concreta del servicio y no puede quedar vacía.'

test('a temporary is scheduled and cancelled and a termination ends the employee', async ({
  page,
  request,
}) => {
  const suffix = Math.random().toString(36).slice(2, 6).toUpperCase()
  const headers = { Authorization: `Bearer ${await tokenOf(request, adminEmail, adminPassword)}` }
  const setup = await prepare(request, headers, suffix)

  await signIn(page, adminEmail, adminPassword)

  await page.getByRole('link', { name: 'Solicitudes' }).click()
  await page.getByRole('link', { name: 'Nueva solicitud' }).click()

  // Temporary with its window.
  await page.getByRole('radio', { name: /^Temporal\b/ }).check()
  await page.getByLabel('Puesto', { exact: true }).selectOption(setup.positionId)
  await page.getByLabel('Plantilla del puesto').selectOption(setup.templateId)
  await page.getByLabel('Primer día').fill(dateIn(1))
  await page.getByLabel('Último día').fill(dateIn(31))
  await page.getByRole('button', { name: 'Continuar' }).click()
  await page.getByRole('button', { name: 'Continuar' }).click()
  await page.getByLabel('Presupuesto mensual').fill('36000')
  await page.getByLabel('Fuente de fondeo').fill('Presupuesto de operación')
  await page.getByRole('button', { name: 'Continuar' }).click()
  await page.getByLabel('Justificación').fill(justification)
  await page.getByRole('button', { name: 'Crear solicitud' }).click()

  await expect(page.getByRole('heading', { name: 'Solicitud creada' })).toBeVisible()
  await page.getByRole('radio', { name: /^Elegir fecha y hora/ }).check()
  await page.getByLabel('Fecha de envío').fill(dateIn(2))
  await page.getByLabel('Hora de envío').fill('09:00')
  await page.getByRole('button', { name: 'Programar envío' }).click()

  await expect(page.getByRole('heading', { name: 'Solicitud programada' })).toBeVisible()
  await expect(page.getByText(/Se enviará el/)).toBeVisible()

  await page.getByRole('button', { name: 'Cancelar programación' }).click()
  await expect(page.getByRole('heading', { name: 'Solicitud creada' })).toBeVisible()

  // Termination.
  await page.getByRole('button', { name: 'Empezar otra' }).click()
  await page.getByRole('radio', { name: /^Baja\b/ }).check()
  await page.getByLabel('Persona que sale').selectOption(setup.employeeId)
  await page.getByLabel('Fecha efectiva de la baja').fill(dateIn(0))
  await page.getByLabel('Tipo de baja').selectOption('voluntary')
  await page.getByRole('button', { name: 'Continuar' }).click()
  await page.getByRole('button', { name: 'Continuar' }).click()
  await page.getByLabel('Presupuesto mensual').fill('36000')
  await page.getByLabel('Fuente de fondeo').fill('Presupuesto de operación')
  await page.getByRole('button', { name: 'Continuar' }).click()
  await page.getByLabel('Justificación').fill(justification)
  await page.getByRole('button', { name: 'Crear solicitud' }).click()
  await page.getByRole('button', { name: 'Enviar a aprobación' }).click()
  await expect(page.getByRole('heading', { name: 'Solicitud enviada' })).toBeVisible()

  const termination = await latestTermination(request, headers)
  expect(termination).not.toBeNull()

  // Direction approves the pending level from the inbox.
  await page.getByRole('button', { name: 'Salir' }).click()
  await expect(page.getByRole('heading', { name: 'Acceso al sistema' })).toBeVisible()
  await signIn(page, setup.directionEmail, password)
  await page.getByRole('link', { name: 'Solicitudes' }).click()

  const row = page.getByRole('row', { name: new RegExp(folio(termination!)) })
  await row.getByRole('button', { name: 'Decidir' }).click()
  await page.getByRole('radio', { name: 'Aprobar' }).check()
  await page.getByRole('button', { name: 'Registrar decisión' }).click()
  await expect(page.getByRole('row', { name: new RegExp(folio(termination!)) })).toHaveCount(0)

  const employeeResponse = await request.get(`/api/v1/employees/${setup.employeeId}`, { headers })
  const employee = (await employeeResponse.json()) as { status: string }
  expect(employee.status).toBe('terminated')

  const vacancy = await request.post(`/api/v1/requests/${termination}/vacancy`, { headers, data: {} })
  expect(vacancy.status()).toBe(409)
})

async function prepare(
  request: APIRequestContext,
  headers: Headers,
  suffix: string,
): Promise<{
  positionId: string
  templateId: string
  employeeId: string
  directionEmail: string
}> {
  const unit = await created(request, headers, '/api/v1/org-units', {
    code: `RK-${suffix}`,
    name: `Unidad tipos ${suffix}`,
  })
  const position = await created(request, headers, '/api/v1/positions', {
    code: `RK-${suffix}-P`,
    title: `Puesto tipos ${suffix}`,
    unitId: unit.id,
    singleHeadcount: false,
  })
  const template = await created(request, headers, '/api/v1/job-templates', {
    name: `Plantilla tipos ${suffix}`,
    purpose: 'Sostener el servicio',
    description: 'Responsable de una parte concreta del servicio.',
    positionId: position.id,
    salaryMin: '30000.0000',
    salaryMax: '40000.0000',
    responsibilities: ['Sostener el servicio'],
    skills: [],
  })
  const employee = await created(request, headers, '/api/v1/employees', {
    employeeNumber: `RK-${suffix}`,
    fullName: `Empleado tipos ${suffix}`,
    workEmail: `rk-${suffix.toLowerCase()}@acme.test`,
    positionId: position.id,
    unitId: unit.id,
    hireDate: '2024-01-15',
  })
  const directionEmail = `rk-dir-${suffix.toLowerCase()}@acme.test`

  await created(request, headers, '/api/v1/users', {
    email: directionEmail,
    fullName: `Dirección ${suffix}`,
    password,
    roles: ['direction'],
  })

  return { positionId: position.id, templateId: template.id, employeeId: employee.id, directionEmail }
}

async function latestTermination(
  request: APIRequestContext,
  headers: Headers,
): Promise<string | null> {
  const rows = (await (
    await request.get('/api/v1/requests', { headers })
  ).json()) as { request: { id: string; kind: string; status: string; createdAt: string } }[]

  const terminations = rows
    .filter((row) => row.request.kind === 'termination' && row.request.status === 'pending_approval')
    .sort((left, right) => right.request.createdAt.localeCompare(left.request.createdAt))

  return terminations[0]?.request.id ?? null
}

function folio(id: string): string {
  return id.replace(/-/g, '').slice(-8).toUpperCase()
}

function dateIn(days: number): string {
  const date = new Date()
  date.setDate(date.getDate() + days)

  return date.toISOString().slice(0, 10)
}

async function signIn(page: Page, email: string, pass: string) {
  await page.goto('/')
  await page.getByLabel('Correo corporativo').fill(email)
  await page.getByLabel('Contraseña').fill(pass)
  await page.getByRole('button', { name: 'Entrar' }).click()
  await expect(page.getByRole('navigation', { name: 'Áreas' })).toBeVisible()
}
