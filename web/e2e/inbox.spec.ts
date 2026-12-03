import { expect, test, type APIRequestContext, type Page } from '@playwright/test'

/**
 * T-035's criterion: approving from the tray moves the request and the message goes to the next
 * approver. The dialog has to say which level it is deciding and who it was waiting for, because
 * "aprobar" without those two facts is a signature on a page nobody can identify.
 */
const adminEmail = process.env.CANTERA_E2E_EMAIL ?? 'admin@acme.test'
const adminPassword = process.env.CANTERA_E2E_PASSWORD ?? 'Cantera.2026!'

/** The folio the screen shows: the last characters, not the timestamped first ones. */
const folio = (id: string) => id.replace(/-/g, '').slice(-8).toUpperCase()

async function signIn(page: Page, email: string, password: string) {
  await page.goto('/')
  await page.getByLabel('Correo corporativo').fill(email)
  await page.getByLabel('Contraseña').fill(password)
  await page.getByRole('button', { name: 'Entrar' }).click()
  await expect(page.getByRole('navigation', { name: 'Áreas' })).toBeVisible()
}

async function token(request: APIRequestContext): Promise<string> {
  const response = await request.post('/api/v1/auth/login', {
    data: { email: adminEmail, password: adminPassword },
  })
  expect(response.ok()).toBeTruthy()

  return (await response.json()).accessToken as string
}

async function id(response: Awaited<ReturnType<APIRequestContext['post']>>): Promise<string> {
  expect(response.ok()).toBeTruthy()
  return (await response.json()).id as string
}

test('the approver decides from the tray and the request moves to the next level', async ({ page, request }) => {
  const authorization = { Authorization: `Bearer ${await token(request)}` }
  const suffix = Math.random().toString(36).slice(2, 6).toUpperCase()

  const unitId = await id(
    await request.post('/api/v1/org-units', {
      headers: authorization,
      data: { code: `IB-${suffix}`, name: `Unidad ${suffix}` },
    }),
  )

  const rootId = await id(
    await request.post('/api/v1/positions', {
      headers: authorization,
      data: { code: `IB-${suffix}-DIR`, title: `Dirección ${suffix}`, unitId, singleHeadcount: true },
    }),
  )

  const childId = await id(
    await request.post('/api/v1/positions', {
      headers: authorization,
      data: { code: `IB-${suffix}-GER`, title: `Gerencia ${suffix}`, unitId, parentPositionId: rootId },
    }),
  )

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

  const managerEmail = `jefe-${suffix.toLowerCase()}@acme.test`
  const managerPassword = 'Cantera.2026!'

  await request.post('/api/v1/users', {
    headers: authorization,
    data: {
      email: managerEmail,
      fullName: `Jefatura ${suffix}`,
      password: managerPassword,
      roles: ['requester'],
    },
  })

  await request.post('/api/v1/employees', {
    headers: authorization,
    data: {
      employeeNumber: `IB-${suffix}-1`,
      fullName: `Jefatura ${suffix}`,
      workEmail: managerEmail,
      positionId: rootId,
      unitId,
      hireDate: '2022-03-01',
    },
  })

  const requestId = await id(
    await request.post('/api/v1/requests', {
      headers: authorization,
      data: {
        kind: 'new',
        positionId: childId,
        templateId: (
          await (
            await request.get('/api/v1/job-templates', { headers: authorization })
          ).json()
        ).find((template: { positionId: string }) => template.positionId === childId).id,
        justification: 'La gerencia quedó vacante y sostiene las cuentas del corredor norte del país.',
        budgetMonthly: '38000.0000',
        fundingSource: 'Presupuesto de operación',
      },
    }),
  )

  await request.post(`/api/v1/requests/${requestId}/submit`, { headers: authorization, data: {} })

  await signIn(page, managerEmail, managerPassword)
  await page.getByRole('link', { name: 'Solicitudes' }).click()

  const row = page.getByRole('row', { name: new RegExp(folio(requestId)) })
  await expect(row).toBeVisible()
  await expect(row).toContainText('nivel 1')

  await row.getByRole('button', { name: 'Decidir' }).click()

  const dialog = page.getByRole('dialog')
  await expect(dialog).toContainText('Decisión de nivel 1')
  await expect(dialog).toContainText(`Jefatura ${suffix}`)

  await dialog.getByRole('button', { name: 'Registrar decisión' }).click()

  // The tray is re-read: nothing waits for this manager any more.
  await expect(page.getByText(/No hay solicitudes esperando tu decisión/)).toBeVisible()

  const detail = await (
    await request.get(`/api/v1/requests/${requestId}`, { headers: authorization })
  ).json()

  expect(detail.request.status).toBe('pending_approval')
  expect(detail.approvals).toHaveLength(1)
  expect(detail.approvals[0].level).toBe(1)
  expect(detail.chain.find((approver: { level: number }) => approver.level === 2).basis).toBe('direction')
})
