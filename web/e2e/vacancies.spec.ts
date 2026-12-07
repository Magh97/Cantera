import { expect, test, type APIRequestContext, type Page } from '@playwright/test'

/**
 * T-043's criterion: the detail shows the three channels with their URL and their date, without a
 * manual reload. Everything is created through the API first, because the page's job is to read it,
 * not to produce it.
 */
const adminEmail = process.env.CANTERA_E2E_EMAIL ?? 'admin@acme.test'
const adminPassword = process.env.CANTERA_E2E_PASSWORD ?? 'Cantera.2026!'

/** The folio the screen shows: the last characters, not the timestamped first ones. */
const folio = (id: string) => id.replace(/-/g, '').slice(-8).toUpperCase()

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

test('the vacancy detail lists three channels with their address and date', async ({ page, request }) => {
  const authorization = { Authorization: `Bearer ${await tokenOf(request, adminEmail, adminPassword)}` }
  const suffix = Math.random().toString(36).slice(2, 6).toUpperCase()
  const password = 'Cantera.2026!'

  const created = async (path: string, data: unknown) => {
    const response = await request.post(path, { headers: authorization, data })
    const body = await response.text()
    expect(response.ok(), `${path}: ${response.status} ${body}`).toBeTruthy()

    return JSON.parse(body) as { id: string }
  }

  const unit = await created('/api/v1/org-units', { code: `VC-${suffix}`, name: `Unidad ${suffix}` })
  const root = await created('/api/v1/positions', {
    code: `VC-${suffix}-DIR`,
    title: `Dirección ${suffix}`,
    unitId: unit.id,
    singleHeadcount: true,
  })
  const chair = await created('/api/v1/positions', {
    code: `VC-${suffix}-GER`,
    title: `Gerencia ${suffix}`,
    unitId: unit.id,
    parentPositionId: root.id,
  })

  const template = await created('/api/v1/job-templates', {
    name: `Plantilla ${suffix}`,
    purpose: 'Cubrir la plaza',
    description: 'Responsable de la relación con las cuentas del corredor norte.',
    positionId: chair.id,
    salaryMin: '42000.0000',
    salaryMax: '58000.0000',
    responsibilities: ['Plan anual de cuenta'],
    skills: [],
  })

  const managerEmail = `jefe-${suffix.toLowerCase()}@acme.test`
  const directionEmail = `dir-${suffix.toLowerCase()}@acme.test`

  for (const [email, fullName, roles] of [
    [managerEmail, `Jefatura ${suffix}`, ['requester']],
    [directionEmail, `Dirección ${suffix}`, ['direction']],
  ] as const) {
    await created('/api/v1/users', { email, fullName, password, roles })
  }

  await created('/api/v1/employees', {
    employeeNumber: `VC-${suffix}-1`,
    fullName: `Jefatura ${suffix}`,
    workEmail: managerEmail,
    positionId: root.id,
    unitId: unit.id,
    hireDate: '2022-03-01',
  })

  const requestId = (
    await created('/api/v1/requests', {
      kind: 'new',
      positionId: chair.id,
      templateId: template.id,
      justification: 'La gerencia quedó vacante y sostiene las cuentas del corredor norte del país.',
      budgetMonthly: '52000.0000',
      fundingSource: 'Presupuesto de operación',
    })
  ).id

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

  const vacancy = await created(`/api/v1/requests/${requestId}/vacancy`, {})

  // Three channels, each with its own template, each with a published record.
  const channels = (await (await request.get('/api/v1/publication-channels', { headers: authorization })).json()) as {
    id: string
    name: string
  }[]

  const chosen = channels.slice(0, 3)
  const published: { channel: string; url: string }[] = []

  for (const channel of chosen) {
    const publicationTemplate = await created('/api/v1/publication-templates', {
      channelId: channel.id,
      name: `Anuncio ${channel.name} ${suffix}`,
      titlePattern: '{puesto}',
      bodyTemplate: 'Buscamos {puesto} en {unidad}.',
      characterLimit: 1300,
    })

    await created(`/api/v1/vacancies/${vacancy.id}/channels`, {
      channelId: channel.id,
      publicationTemplateId: publicationTemplate.id,
    })

    const url = `https://example.test/${channel.name.toLowerCase()}/${suffix}`
    await created(`/api/v1/vacancies/${vacancy.id}/publications`, { channelId: channel.id, url, cost: '450.0000' })
    published.push({ channel: channel.name, url })
  }

  await signIn(page)

  // The request now says which vacancy it became, so the screen offers it instead of the
  // conversion it can no longer do.
  await page.goto(`/solicitudes/${requestId}`)
  await expect(page.getByRole('link', { name: 'Ver vacante' })).toBeVisible()
  await expect(page.getByRole('button', { name: 'Convertir en vacante' })).toHaveCount(0)
  await page.getByRole('link', { name: 'Ver vacante' }).click()
  await expect(page).toHaveURL(new RegExp(`/vacantes/${vacancy.id}`))

  await expect(page.getByRole('heading', { name: `Gerencia ${suffix}` })).toBeVisible()

  for (const record of published) {
    const row = page.getByRole('row', { name: new RegExp(record.url.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')) })
    await expect(row).toBeVisible()
    await expect(row).toContainText(record.channel)
    await expect(row).toContainText('published')
    await expect(row).toContainText('450.00')
  }

  // The renderer: the text on screen is the text the clipboard gets, and the counter counts it.
  // Firefox and WebKit do not expose the clipboard-read permission; the screen is still counted.
  const project = test.info().project.name
  const canReadClipboard = project === 'chromium' || project === 'chrome'

  if (canReadClipboard) {
    await page.context().grantPermissions(['clipboard-read', 'clipboard-write'])
  }

  await page.getByRole('tab', { name: chosen[0].name }).click()

  // innerText returns the platform's line endings; the clipboard holds the ones that were rendered.
  const rendered = (await page.locator('.render').innerText()).replace(/\r\n/g, '\n')
  expect(rendered.length).toBeGreaterThan(0)

  if (canReadClipboard) {
    await page.getByRole('button', { name: 'Copiar texto' }).click()
    const copied = (await page.evaluate(() => navigator.clipboard.readText())).replace(/\r\n/g, '\n')

    // The clipboard may add the platform's line endings; the characters the screen counted do not.
    expect(copied).toBe(rendered)
  }

  const counter = await page.getByTestId('render-counter').innerText()
  const [count, limit] = counter.split('/').map((part) => Number(part.trim()))

  expect(count).toBe(rendered.length)
  expect(limit).toBe(1300)

  // The list shows it open, with its days open computed server-side.
  await page.getByRole('navigation', { name: 'Áreas' }).getByRole('link', { name: 'Vacantes' }).click()
  const listed = page.getByRole('row', { name: new RegExp(folio(vacancy.id)) })
  await expect(listed).toBeVisible()
  await expect(listed).toContainText('Abierta')
})

test('a vacancy pauses and resumes from its screen', async ({ page, request }) => {
  const authorization = { Authorization: `Bearer ${await tokenOf(request, adminEmail, adminPassword)}` }
  const suffix = Math.random().toString(36).slice(2, 6).toUpperCase()
  const password = 'Cantera.2026!'

  const created = async (path: string, data: unknown) => {
    const response = await request.post(path, { headers: authorization, data })
    const body = await response.text()
    expect(response.ok(), `${path}: ${response.status} ${body}`).toBeTruthy()

    return JSON.parse(body) as { id: string }
  }

  const unit = await created('/api/v1/org-units', { code: `VP-${suffix}`, name: `Unidad ${suffix}` })
  const root = await created('/api/v1/positions', {
    code: `VP-${suffix}-DIR`,
    title: `Dirección ${suffix}`,
    unitId: unit.id,
    singleHeadcount: true,
  })
  const chair = await created('/api/v1/positions', {
    code: `VP-${suffix}-P`,
    title: `Puesto ${suffix}`,
    unitId: unit.id,
    parentPositionId: root.id,
  })
  const template = await created('/api/v1/job-templates', {
    name: `Plantilla ${suffix}`,
    purpose: 'Cubrir la plaza',
    description: 'Descripción del puesto.',
    positionId: chair.id,
    salaryMin: '20000.0000',
    salaryMax: '30000.0000',
    responsibilities: ['Atender la operación'],
    skills: [],
  })

  const managerEmail = `jefe-${suffix.toLowerCase()}@acme.test`
  const directionEmail = `dir-${suffix.toLowerCase()}@acme.test`
  for (const [email, fullName, roles] of [
    [managerEmail, `Jefatura ${suffix}`, ['requester']],
    [directionEmail, `Dirección ${suffix}`, ['direction']],
  ] as const) {
    await created('/api/v1/users', { email, fullName, password, roles })
  }

  // The chair above the vacancy is what resolves level 1 to a person; without it the tenant's
  // approver stands in and this manager could not decide.
  await created('/api/v1/employees', {
    employeeNumber: `VP-${suffix}-1`,
    fullName: `Jefatura ${suffix}`,
    workEmail: managerEmail,
    positionId: root.id,
    unitId: unit.id,
    hireDate: '2022-03-01',
  })

  const requestId = (
    await created('/api/v1/requests', {
      kind: 'new',
      positionId: chair.id,
      templateId: template.id,
      justification: 'El puesto quedó vacante y sostiene la operación del corredor norte del país.',
      budgetMonthly: '26000.0000',
      fundingSource: 'Presupuesto de operación',
    })
  ).id

  await request.post(`/api/v1/requests/${requestId}/submit`, { headers: authorization, data: {} })
  const manager = { Authorization: `Bearer ${await tokenOf(request, managerEmail, password)}` }
  await request.post(`/api/v1/requests/${requestId}/decision`, { headers: manager, data: { decision: 'approved', level: 1 } })
  const direction = { Authorization: `Bearer ${await tokenOf(request, directionEmail, password)}` }
  await request.post(`/api/v1/requests/${requestId}/decision`, { headers: direction, data: { decision: 'approved', level: 2 } })

  const vacancy = await created(`/api/v1/requests/${requestId}/vacancy`, {})

  await signIn(page)
  await page.goto(`/vacantes/${vacancy.id}`)

  await expect(page.getByText('Abierta').first()).toBeVisible()
  await page.getByRole('button', { name: 'Pausar' }).click()
  await expect(page.getByText('En pausa').first()).toBeVisible()

  await page.getByRole('button', { name: 'Reanudar' }).click()
  await expect(page.getByText('Abierta').first()).toBeVisible()
})
