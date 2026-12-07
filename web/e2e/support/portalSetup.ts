import { expect, type APIRequestContext } from '@playwright/test'

/**
 * V2-026 and V2-040. The setup both portal specs need: an admin session, a candidate at the end of a
 * real request and vacancy, and the portal access. One copy, so a change in the chain that gives a
 * candidate its portal does not drift between the two flows.
 */
export const adminEmail = process.env.CANTERA_E2E_EMAIL ?? 'admin@acme.test'
export const adminPassword = process.env.CANTERA_E2E_PASSWORD ?? 'Cantera.2026!'
export const password = 'Cantera.2026!'
export const curp = 'GALM900515HDFRZSA1'

export type Headers = { Authorization: string }
export type Created = { id: string }

export async function tokenOf(
  request: APIRequestContext,
  email: string,
  pass: string,
): Promise<string> {
  const response = await request.post('/api/v1/auth/login', { data: { email, password: pass } })
  expect(response.ok()).toBeTruthy()

  return (await response.json()).accessToken as string
}

export async function created(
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

export async function uploadIntake(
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

export interface PortalSetup {
  candidateId: string
  accessId: string
  documentTypeName: string
  vacancyId: string
}

export async function preparePortalCandidate(
  request: APIRequestContext,
  suffix: string,
): Promise<PortalSetup> {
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

  return {
    candidateId: candidate.id,
    accessId: access.accessId,
    documentTypeName: documentType.name,
    vacancyId: vacancy.id,
  }
}
