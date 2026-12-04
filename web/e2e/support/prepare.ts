import { expect, type APIRequestContext, type Page } from '@playwright/test'

/**
 * The scaffolding the intake and pipeline tests share: an administrator, one open vacancy with a
 * channel, and the option to turn a CV into an application. Each test builds its own suffix so the
 * fixtures never collide, because the suite runs files in parallel.
 */
export const adminEmail = process.env.CANTERA_E2E_EMAIL ?? 'admin@acme.test'
export const adminPassword = process.env.CANTERA_E2E_PASSWORD ?? 'Cantera.2026!'
export const password = 'Cantera.2026!'

export type Headers = { Authorization: string }

export interface VacancySetup {
  authorization: Headers
  vacancyId: string
  vacancyTitle: string
  channelId: string
  stageId: (key: string) => string
}

export interface CandidateSeed {
  candidateId: string
  applicationId: string
}

export async function signIn(page: Page, email = adminEmail, pass = adminPassword) {
  await page.goto('/')
  await page.getByLabel('Correo corporativo').fill(email)
  await page.getByLabel('Contraseña').fill(pass)
  await page.getByRole('button', { name: 'Entrar' }).click()
  await expect(page.getByRole('navigation', { name: 'Áreas' })).toBeVisible()
}

export async function tokenOf(request: APIRequestContext, email: string, pass: string): Promise<string> {
  const response = await request.post('/api/v1/auth/login', { data: { email, password: pass } })
  expect(response.ok()).toBeTruthy()

  return (await response.json()).accessToken as string
}

export async function created(
  request: APIRequestContext,
  headers: Headers,
  path: string,
  data: unknown,
): Promise<{ id: string; applicationId?: string }> {
  const response = await request.post(path, { headers, data })
  const body = await response.text()
  expect(response.ok(), `${path}: ${response.status} ${body}`).toBeTruthy()

  return JSON.parse(body) as { id: string; applicationId?: string }
}

export async function sent(
  request: APIRequestContext,
  headers: Headers,
  method: 'POST' | 'PUT',
  path: string,
  data: unknown,
): Promise<void> {
  const response =
    method === 'PUT'
      ? await request.put(path, { headers, data })
      : await request.post(path, { headers, data })
  const body = await response.text()
  expect(response.ok(), `${path}: ${response.status} ${body}`).toBeTruthy()
}

export function pdf(marker: string): Buffer {
  return Buffer.from(`%PDF-1.4\n% ${marker}\n1 0 obj << /Type /Catalog >> endobj\n%%EOF\n`)
}

export async function uploadIntake(
  request: APIRequestContext,
  headers: Headers,
  name: string,
  marker: string,
): Promise<{ id: string }> {
  const response = await request.post('/api/v1/intakes/upload', {
    headers,
    multipart: {
      file: { name, mimeType: 'application/pdf', buffer: pdf(marker) },
    },
  })
  const body = await response.text()
  expect(response.ok(), `intake: ${response.status} ${body}`).toBeTruthy()

  return JSON.parse(body) as { id: string }
}

/** One open vacancy with a published channel, approved through the real two-level chain. */
export async function prepareVacancy(
  request: APIRequestContext,
  options: { suffix: string; headcount: number },
): Promise<VacancySetup> {
  const authorization = { Authorization: `Bearer ${await tokenOf(request, adminEmail, adminPassword)}` }
  const suffix = options.suffix

  const unit = await created(request, authorization, '/api/v1/org-units', {
    code: `FL-${suffix}`,
    name: `Unidad ${suffix}`,
  })
  const root = await created(request, authorization, '/api/v1/positions', {
    code: `FL-${suffix}-DIR`,
    title: `Dirección ${suffix}`,
    unitId: unit.id,
    singleHeadcount: true,
  })
  const chair = await created(request, authorization, '/api/v1/positions', {
    code: `FL-${suffix}-P`,
    title: `Puesto ${suffix}`,
    unitId: unit.id,
    parentPositionId: root.id,
  })
  const template = await created(request, authorization, '/api/v1/job-templates', {
    name: `Plantilla ${suffix}`,
    purpose: 'Cubrir la plaza',
    description: 'Responsable de una parte concreta del servicio.',
    positionId: chair.id,
    salaryMin: '30000.0000',
    salaryMax: '40000.0000',
    responsibilities: ['Atender la operación'],
    skills: [],
  })

  const managerEmail = `jefe-${suffix.toLowerCase()}@acme.test`
  const directionEmail = `dir-${suffix.toLowerCase()}@acme.test`

  for (const [email, fullName, roles] of [
    [managerEmail, `Jefatura ${suffix}`, ['requester']],
    [directionEmail, `Dirección ${suffix}`, ['direction']],
  ] as const) {
    await created(request, authorization, '/api/v1/users', { email, fullName, password, roles })
  }

  await created(request, authorization, '/api/v1/employees', {
    employeeNumber: `FL-${suffix}-1`,
    fullName: `Jefatura ${suffix}`,
    workEmail: managerEmail,
    positionId: root.id,
    unitId: unit.id,
    hireDate: '2022-03-01',
  })

  const requestId = (
    await created(request, authorization, '/api/v1/requests', {
      kind: 'new',
      positionId: chair.id,
      templateId: template.id,
      headcount: options.headcount,
      targetStartDate: '2027-01-15',
      justification: 'La plaza quedó vacante y sostiene una parte concreta del servicio.',
      budgetMonthly: '36000.0000',
      fundingSource: 'Presupuesto de operación',
    })
  ).id

  await sent(request, authorization, 'POST', `/api/v1/requests/${requestId}/submit`, {})
  await sent(
    request,
    { Authorization: `Bearer ${await tokenOf(request, managerEmail, password)}` },
    'POST',
    `/api/v1/requests/${requestId}/decision`,
    { decision: 'approved', level: 1 },
  )
  await sent(
    request,
    { Authorization: `Bearer ${await tokenOf(request, directionEmail, password)}` },
    'POST',
    `/api/v1/requests/${requestId}/decision`,
    { decision: 'approved', level: 2 },
  )

  const vacancy = await created(request, authorization, `/api/v1/requests/${requestId}/vacancy`, {})

  const channels = (await (
    await request.get('/api/v1/publication-channels', { headers: authorization })
  ).json()) as { id: string; name: string; active: boolean }[]
  const channel = channels.find((candidate) => candidate.active) ?? channels[0]

  const publicationTemplate = await created(request, authorization, '/api/v1/publication-templates', {
    channelId: channel.id,
    name: `Anuncio ${channel.name} ${suffix}`,
    titlePattern: '{puesto}',
    bodyTemplate: 'Buscamos {puesto} en {unidad}.',
    characterLimit: 1300,
  })

  await created(request, authorization, `/api/v1/vacancies/${vacancy.id}/channels`, {
    channelId: channel.id,
    publicationTemplateId: publicationTemplate.id,
  })

  const pipeline = (await (
    await request.get(`/api/v1/vacancies/${vacancy.id}/pipeline`, { headers: authorization })
  ).json()) as { stages: { stageId: string; key: string }[] }

  return {
    authorization,
    vacancyId: vacancy.id,
    vacancyTitle: `Plantilla ${suffix}`,
    channelId: channel.id,
    stageId: (key) => pipeline.stages.find((stage) => stage.key === key)!.stageId,
  }
}

/** A CV from the API straight to an application in Recepción, for tests that start after intake. */
export async function addCandidate(
  request: APIRequestContext,
  setup: VacancySetup,
  name: string,
  marker: string,
): Promise<CandidateSeed> {
  const intake = await uploadIntake(request, setup.authorization, `cv-${marker}.pdf`, marker)

  await sent(request, setup.authorization, 'POST', `/api/v1/intakes/${intake.id}/route`, {
    vacancyId: setup.vacancyId,
    channelId: setup.channelId,
  })

  const candidate = await created(request, setup.authorization, '/api/v1/candidates', {
    intakeId: intake.id,
    fullName: name,
    email: `cand-${marker.toLowerCase()}@example.test`,
    noticeVersion: '2026-01',
    consentAccepted: true,
  })

  return { candidateId: candidate.id, applicationId: candidate.applicationId! }
}
