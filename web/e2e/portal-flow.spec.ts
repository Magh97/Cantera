import { expect, test, type APIRequestContext, type Page } from '@playwright/test'

/**
 * V2-026. The full portal flow with the real API: RH creates the candidate and issues the link, the
 * first access enrolls the CURP, the candidate completes the personal block, uploads the photo and
 * the required document, and after RH approves it the portal reads the approval.
 */
const adminEmail = process.env.CANTERA_E2E_EMAIL ?? 'admin@acme.test'
const adminPassword = process.env.CANTERA_E2E_PASSWORD ?? 'Cantera.2026!'
const password = 'Cantera.2026!'
const curp = 'GALM900515HDFRZSA1'

const onePixelPng = Buffer.from(
  'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+ip1sAAAAASUVORK5CYII=',
  'base64',
)

type Headers = { Authorization: string }
type Created = { id: string }

async function tokenOf(request: APIRequestContext, email: string, pass: string): Promise<string> {
  const response = await request.post('/api/v1/auth/login', { data: { email, password: pass } })
  expect(response.ok()).toBeTruthy()

  return (await response.json()).accessToken as string
}

async function created(
  request: APIRequestContext,
  headers: Headers,
  path: string,
  data: unknown,
): Promise<Created> {
  const response = await request.post(path, { headers, data })
  const body = await response.text()
  expect(response.ok(), `${path}: ${response.status} ${body}`).toBeTruthy()

  return JSON.parse(body) as Created
}

async function sent(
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

async function uploadIntake(
  request: APIRequestContext,
  headers: Headers,
  name: string,
  marker: string,
): Promise<{ id: string }> {
  const response = await request.post('/api/v1/intakes/upload', {
    headers,
    multipart: {
      file: {
        name,
        mimeType: 'application/pdf',
        buffer: Buffer.from(`%PDF-1.4\n% ${marker}\n1 0 obj << /Type /Catalog >> endobj\n%%EOF\n`),
      },
    },
  })
  const body = await response.text()
  expect(response.ok(), `intake: ${response.status} ${body}`).toBeTruthy()

  return JSON.parse(body) as { id: string }
}

interface PortalSetup {
  candidateId: string
  accessId: string
  documentTypeName: string
}

async function prepare(request: APIRequestContext, suffix: string): Promise<PortalSetup> {
  const authorization = { Authorization: `Bearer ${await tokenOf(request, adminEmail, adminPassword)}` }

  const unit = await created(request, authorization, '/api/v1/org-units', {
    code: `PF-${suffix}`,
    name: `Unidad ${suffix}`,
  })
  const root = await created(request, authorization, '/api/v1/positions', {
    code: `PF-${suffix}-DIR`,
    title: `Dirección ${suffix}`,
    unitId: unit.id,
    singleHeadcount: true,
  })
  const chair = await created(request, authorization, '/api/v1/positions', {
    code: `PF-${suffix}-P`,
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

  const types = (await (
    await request.get('/api/v1/document-types', { headers: authorization })
  ).json()) as { id: string; name: string }[]
  const documentType = types[0]

  await sent(request, authorization, 'PUT', `/api/v1/job-templates/${template.id}/documents`, {
    documents: [{ documentTypeId: documentType.id, required: true }],
  })

  const managerEmail = `pf-jefe-${suffix.toLowerCase()}@acme.test`
  const directionEmail = `pf-dir-${suffix.toLowerCase()}@acme.test`

  for (const [email, fullName, roles] of [
    [managerEmail, `Jefatura ${suffix}`, ['requester']],
    [directionEmail, `Dirección ${suffix}`, ['direction']],
  ] as const) {
    await created(request, authorization, '/api/v1/users', { email, fullName, password, roles })
  }

  await created(request, authorization, '/api/v1/employees', {
    employeeNumber: `PF-${suffix}-1`,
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
      headcount: 1,
      targetStartDate: '2027-01-15',
      justification: 'La plaza quedó vacante y sostiene una parte concreta del servicio.',
      budgetMonthly: '36000.0000',
      fundingSource: 'Presupuesto de operación',
    })
  ).id

  await sent(request, authorization, 'POST', `/api/v1/requests/${requestId}/submit`, {})

  const manager = { Authorization: `Bearer ${await tokenOf(request, managerEmail, password)}` }
  await sent(request, manager, 'POST', `/api/v1/requests/${requestId}/decision`, {
    decision: 'approved',
    level: 1,
  })

  const direction = { Authorization: `Bearer ${await tokenOf(request, directionEmail, password)}` }
  await sent(request, direction, 'POST', `/api/v1/requests/${requestId}/decision`, {
    decision: 'approved',
    level: 2,
  })

  const vacancy = await created(request, authorization, `/api/v1/requests/${requestId}/vacancy`, {})
  const channels = (await (
    await request.get('/api/v1/publication-channels', { headers: authorization })
  ).json()) as { id: string; name: string; active: boolean }[]
  const channel = channels.find((item) => item.active) ?? channels[0]

  const publicationTemplate = await created(request, authorization, '/api/v1/publication-templates', {
    channelId: channel.id,
    name: `Anuncio ${suffix}`,
    titlePattern: '{puesto}',
    bodyTemplate: 'Buscamos {puesto} en {unidad}.',
    characterLimit: 1300,
  })

  await created(request, authorization, `/api/v1/vacancies/${vacancy.id}/channels`, {
    channelId: channel.id,
    publicationTemplateId: publicationTemplate.id,
  })

  const intake = await uploadIntake(request, authorization, `cv-${suffix}.pdf`, suffix)
  await sent(request, authorization, 'POST', `/api/v1/intakes/${intake.id}/route`, {
    vacancyId: vacancy.id,
    channelId: channel.id,
  })

  const candidate = await created(request, authorization, '/api/v1/candidates', {
    intakeId: intake.id,
    fullName: `Persona Portal ${suffix}`,
    email: `portal-${suffix.toLowerCase()}@example.test`,
    noticeVersion: '2026-01',
    consentAccepted: true,
  })

  const access = (await (
    await request.post(`/api/v1/candidates/${candidate.id}/portal-access`, {
      headers: authorization,
      data: { reissue: false },
    })
  ).json()) as { accessId: string }

  return { candidateId: candidate.id, accessId: access.accessId, documentTypeName: documentType.name }
}

async function signInPortal(page: Page, accessId: string) {
  await page.goto(`/portal?acceso=${accessId}`)
  await expect(page.getByRole('heading', { name: 'Acceso al portal' })).toBeVisible()
  await page.getByLabel('CURP').fill(curp)
  await page.getByRole('button', { name: 'Entrar al portal' }).click()
  await expect(page.getByRole('heading', { name: /Hola, Persona Portal/ })).toBeVisible()
}

test('the candidate completes the record and reads the approval after RH reviews it', async ({ page, request }) => {
  const suffix = Math.random().toString(36).slice(2, 6).toUpperCase()
  const setup = await prepare(request, suffix)

  await signInPortal(page, setup.accessId)

  await page.getByLabel('CURP').fill(curp)
  await page.getByLabel('NSS').fill('12345678901')
  await page.getByLabel('Fecha de nacimiento').fill('1990-05-15')
  await page.getByLabel('Calle').fill('Avenida Reforma')
  await page.getByLabel('Número exterior').fill('123')
  await page.getByLabel('Colonia').fill('Centro')
  await page.getByLabel('Ciudad').fill('Ciudad de México')
  await page.getByLabel('Estado').fill('Ciudad de México')
  await page.getByLabel('Código postal').fill('06000')
  await page.getByLabel('Contacto de emergencia').fill('María López')
  await page.getByLabel('Parentesco').fill('Madre')
  await page.getByLabel('Teléfono de emergencia').fill('5555555555')
  await page.getByRole('button', { name: 'Guardar datos' }).click()
  await expect(page.getByText('Datos guardados.')).toBeVisible()

  await page.getByLabel('Subir una foto').setInputFiles({
    name: 'foto.png',
    mimeType: 'image/png',
    buffer: onePixelPng,
  })
  await expect(page.getByRole('img', { name: 'Tu foto' })).toBeVisible()

  await page.getByLabel(`Subir ${setup.documentTypeName}`).setInputFiles({
    name: 'identificacion.pdf',
    mimeType: 'application/pdf',
    buffer: Buffer.from('%PDF-1.7 identificacion del portal'),
  })
  await expect(page.getByText('Documento enviado; queda en revisión de Recursos Humanos.')).toBeVisible()

  const admin = { Authorization: `Bearer ${await tokenOf(request, adminEmail, adminPassword)}` }
  const checklist = (await (
    await request.get(`/api/v1/candidates/${setup.candidateId}/documents`, { headers: admin })
  ).json()) as { items: { documentId: string | null }[] }
  const documentId = checklist.items.find((item) => item.documentId)?.documentId
  expect(documentId).toBeTruthy()

  await sent(
    request,
    admin,
    'POST',
    `/api/v1/candidates/${setup.candidateId}/documents/${documentId}/review`,
    { decision: 'approve' },
  )

  await page.reload()
  await expect(page.getByText('Aprobado', { exact: true })).toBeVisible()
  await expect(page.getByText('Todos los documentos obligatorios están aprobados.')).toBeVisible()
})
