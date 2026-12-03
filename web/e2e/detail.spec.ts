import { expect, test, type APIRequestContext, type Page } from '@playwright/test'

/**
 * T-036's criterion: the trail shows both levels in order and the screen offers no edition. The
 * two facts are one: a request that has been decided is evidence, and evidence with an edit button
 * is a draft wearing a signature.
 */
const adminEmail = process.env.CANTERA_E2E_EMAIL ?? 'admin@acme.test'
const adminPassword = process.env.CANTERA_E2E_PASSWORD ?? 'Cantera.2026!'

async function signIn(page: Page) {
  await page.goto('/')
  await page.getByLabel('Correo corporativo').fill(adminEmail)
  await page.getByLabel('Contraseña').fill(adminPassword)
  await page.getByRole('button', { name: 'Entrar' }).click()
  await expect(page.getByRole('navigation', { name: 'Áreas' })).toBeVisible()
}

async function tokenOf(request: APIRequestContext, email: string, password: string): Promise<string> {
  const response = await request.post('/api/v1/auth/login', { data: { email, password } })
  expect(response.ok()).toBeTruthy()

  return (await response.json()).accessToken as string
}

test('the trail shows both levels in order and there is nothing to edit', async ({ page, request }) => {
  const authorization = { Authorization: `Bearer ${await tokenOf(request, adminEmail, adminPassword)}` }
  const suffix = Math.random().toString(36).slice(2, 6).toUpperCase()
  const password = 'Cantera.2026!'

  const unitId = (
    await (
      await request.post('/api/v1/org-units', {
        headers: authorization,
        data: { code: `DT-${suffix}`, name: `Unidad ${suffix}` },
      })
    ).json()
  ).id as string

  const rootId = (
    await (
      await request.post('/api/v1/positions', {
        headers: authorization,
        data: { code: `DT-${suffix}-DIR`, title: `Dirección ${suffix}`, unitId, singleHeadcount: true },
      })
    ).json()
  ).id as string

  const childId = (
    await (
      await request.post('/api/v1/positions', {
        headers: authorization,
        data: { code: `DT-${suffix}-GER`, title: `Gerencia ${suffix}`, unitId, parentPositionId: rootId },
      })
    ).json()
  ).id as string

  const templateId = (
    await (
      await request.post('/api/v1/job-templates', {
        headers: authorization,
        data: {
          name: `Plantilla ${suffix}`,
          purpose: 'Cubrir la plaza',
          description: 'Descripción del puesto',
          positionId: childId,
          salaryMin: '30000.0000',
          salaryMax: '40000.0000',
          responsibilities: ['Atender la operación'],
          skills: [],
        },
      })
    ).json()
  ).id as string

  const managerEmail = `jefe-${suffix.toLowerCase()}@acme.test`
  const directionEmail = `dir-${suffix.toLowerCase()}@acme.test`

  for (const [email, fullName, roles] of [
    [managerEmail, `Jefatura ${suffix}`, ['requester']],
    [directionEmail, `Dirección ${suffix}`, ['direction']],
  ] as const) {
    const created = await request.post('/api/v1/users', {
      headers: authorization,
      data: { email, fullName, password, roles },
    })
    expect(created.ok()).toBeTruthy()
  }

  await request.post('/api/v1/employees', {
    headers: authorization,
    data: {
      employeeNumber: `DT-${suffix}-1`,
      fullName: `Jefatura ${suffix}`,
      workEmail: managerEmail,
      positionId: rootId,
      unitId,
      hireDate: '2022-03-01',
    },
  })

  const requestId = (
    await (
      await request.post('/api/v1/requests', {
        headers: authorization,
        data: {
          kind: 'new',
          positionId: childId,
          templateId,
          justification: 'La gerencia quedó vacante y sostiene las cuentas del corredor norte del país.',
          budgetMonthly: '38000.0000',
          fundingSource: 'Presupuesto de operación',
        },
      })
    ).json()
  ).id as string

  await request.post(`/api/v1/requests/${requestId}/submit`, { headers: authorization, data: {} })

  const manager = { Authorization: `Bearer ${await tokenOf(request, managerEmail, password)}` }
  await request.post(`/api/v1/requests/${requestId}/decision`, {
    headers: manager,
    data: { decision: 'approved', level: 1 },
  })

  const direction = { Authorization: `Bearer ${await tokenOf(request, directionEmail, password)}` }
  await request.post(`/api/v1/requests/${requestId}/decision`, {
    headers: direction,
    data: { decision: 'approved', level: 2 },
  })

  await signIn(page)
  await page.goto(`/solicitudes/${requestId}`)

  const trail = page.locator('.trail__item')
  await expect(trail).toHaveCount(2)
  await expect(trail.nth(0)).toContainText('Ronda 1 · nivel 1')
  await expect(trail.nth(0)).toContainText(`Jefatura ${suffix}`)
  await expect(trail.nth(0)).toContainText('Aprobó')
  await expect(trail.nth(1)).toContainText('Ronda 1 · nivel 2')
  await expect(trail.nth(1)).toContainText(`Dirección ${suffix}`)

  await expect(page.getByText('Aprobada').first()).toBeVisible()
  await expect(page.getByRole('button', { name: /editar|guardar/i })).toHaveCount(0)
  await expect(page.locator('form')).toHaveCount(0)
})
