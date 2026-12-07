import { expect, test, type APIRequestContext, type Page } from '@playwright/test'

/**
 * T-096 and T-097. The two closing screens driven as a person drives them: the offer starts at the
 * band midpoint, extends and records the answer; the contract checklist blocks registration until
 * the required file, then closes the chair. Each test builds its own application through the API,
 * because the screen's job is to decide and record, not to invent the pipeline.
 */
const adminEmail = process.env.CANTERA_E2E_EMAIL ?? 'admin@acme.test'
const adminPassword = process.env.CANTERA_E2E_PASSWORD ?? 'Cantera.2026!'
const password = 'Cantera.2026!'

type Headers = { Authorization: string }

async function signIn(page: Page, email = adminEmail, pass = adminPassword) {
  await page.goto('/')
  await page.getByLabel('Correo corporativo').fill(email)
  await page.getByLabel('Contraseña').fill(pass)
  await page.getByRole('button', { name: 'Entrar' }).click()
  await expect(page.getByRole('navigation', { name: 'Áreas' })).toBeVisible()
}

async function tokenOf(request: APIRequestContext, email: string, pass: string): Promise<string> {
  const response = await request.post('/api/v1/auth/login', { data: { email, password: pass } })
  expect(response.ok()).toBeTruthy()

  return (await response.json()).accessToken as string
}

type Created = { id: string; applicationId?: string }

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

interface ClosingSetup {
  vacancyId: string
  documentTypeName: string
  documentTypeId: string
  candidateId: string
  applicationId: string
  contractTemplateName: string
}

/**
 * One vacancy with two finalists, its template asking for the first seeded document type. Two are
 * needed because the comparison screen is a comparison, and one finalist is a state, not a table.
 */
async function prepare(
  request: APIRequestContext,
  options: { suffix: string; headcount: number },
): Promise<ClosingSetup> {
  const authorization = { Authorization: `Bearer ${await tokenOf(request, adminEmail, adminPassword)}` }
  const suffix = options.suffix

  const unit = await created(request, authorization, '/api/v1/org-units', {
    code: `CL-${suffix}`,
    name: `Unidad ${suffix}`,
  })
  const root = await created(request, authorization, '/api/v1/positions', {
    code: `CL-${suffix}-DIR`,
    title: `Dirección ${suffix}`,
    unitId: unit.id,
    singleHeadcount: true,
  })
  const chair = await created(request, authorization, '/api/v1/positions', {
    code: `CL-${suffix}-P`,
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

  const contractTemplate = await created(request, authorization, '/api/v1/contract-templates', {
    name: `Contrato ${suffix}`,
    contractType: 'permanent',
    body: 'Contrato individual de trabajo por tiempo indeterminado.',
  })

  const types = (await (
    await request.get('/api/v1/document-types', { headers: authorization })
  ).json()) as { id: string; name: string }[]
  const documentType = types[0]

  await sent(request, authorization, 'PUT', `/api/v1/job-templates/${template.id}/documents`, {
    documents: [{ documentTypeId: documentType.id, required: true }],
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
    employeeNumber: `CL-${suffix}-1`,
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

  const manager = { Authorization: `Bearer ${await tokenOf(request, managerEmail, password)}` }
  await sent(request, manager, 'POST', `/api/v1/requests/${requestId}/decision`, { decision: 'approved', level: 1 })

  const direction = { Authorization: `Bearer ${await tokenOf(request, directionEmail, password)}` }
  await sent(request, direction, 'POST', `/api/v1/requests/${requestId}/decision`, { decision: 'approved', level: 2 })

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
  const stageId = (key: string) => pipeline.stages.find((stage) => stage.key === key)!.stageId

  let firstApplication = ''
  let firstCandidate = ''

  for (const [index, name] of ['Lucía Mena', 'María Núñez'].entries()) {
    const intake = await uploadIntake(request, authorization, `cv-${suffix}-${index}.pdf`, `${suffix}-${index}`)
    await sent(request, authorization, 'POST', `/api/v1/intakes/${intake.id}/route`, {
      vacancyId: vacancy.id,
      channelId: channel.id,
    })

    const candidate = await created(request, authorization, '/api/v1/candidates', {
      intakeId: intake.id,
      fullName: name,
      email: `cand-${suffix.toLowerCase()}-${index}@example.test`,
      noticeVersion: '2026-01',
      consentAccepted: true,
    })

    for (const key of ['screening', 'interview', 'finalist']) {
      await sent(request, authorization, 'POST', `/api/v1/applications/${candidate.applicationId}/move`, {
        toStageId: stageId(key),
      })
    }

    if (index === 0) {
      firstApplication = candidate.applicationId!
      firstCandidate = candidate.id
    }
  }

  return {
    vacancyId: vacancy.id,
    documentTypeName: documentType.name,
    documentTypeId: documentType.id,
    candidateId: firstCandidate,
    applicationId: firstApplication,
    contractTemplateName: `Contrato ${suffix}`,
  }
}

function pdf(marker: string): Buffer {
  return Buffer.from(`%PDF-1.7 documento ${marker}\n%%EOF\n`)
}

async function openFinalists(page: Page, vacancyId: string) {
  await page.goto(`/vacantes/${vacancyId}/finalistas`)
  await expect(page.getByRole('heading', { name: /Finalistas/ })).toBeVisible()
}

test('the offer starts at the band midpoint, extends and records the answer', async ({ page, request }) => {
  const suffix = Math.random().toString(36).slice(2, 6).toUpperCase()
  const setup = await prepare(request, { suffix, headcount: 2 })

  await signIn(page)
  await openFinalists(page, setup.vacancyId)

  await page
    .getByRole('row', { name: /Oferta/ })
    .getByRole('link', { name: 'Gestionar oferta' })
    .first()
    .click()

  await expect(page).toHaveURL(new RegExp(`/vacantes/${setup.vacancyId}/postulaciones/.+/oferta`))

  const salary = page.getByLabel('Salario mensual bruto')
  await expect(salary).toHaveValue(/35000/)

  await page.getByLabel('Fecha de inicio').fill('2027-02-01')

  // The administrator holds no approver role: an out-of-band salary is refused with its code.
  await salary.fill('50000')
  await page.getByRole('button', { name: 'Crear la oferta' }).click()
  await expect(page.getByText('OFFER_OUT_OF_BAND')).toBeVisible()

  await salary.fill('35000')
  await page.getByRole('button', { name: 'Crear la oferta' }).click()
  await expect(page.getByRole('heading', { name: 'Oferta registrada' })).toBeVisible()
  await expect(page.getByText('Borrador')).toBeVisible()

  await page.getByRole('button', { name: 'Extender', exact: true }).click()
  await page.getByRole('button', { name: 'Extender la oferta' }).click()
  await expect(page.getByText('Extendida')).toBeVisible()
  await expect(page.getByText('Sin extender')).toHaveCount(0)

  await page.getByRole('button', { name: 'Aceptar', exact: true }).click()
  await page.getByLabel('Evidencia').fill('Correo del candidato del 4 de diciembre.')
  await page.getByRole('button', { name: 'Registrar la aceptación' }).click()

  await expect(page.getByText('Aceptada')).toBeVisible()
  await expect(page.getByText('Respondida')).toBeVisible()
  await expect(page.getByText('Correo del candidato del 4 de diciembre.')).toBeVisible()

  // T-103: the letter exists once the offer was extended, and the download names itself.
  const downloadPromise = page.waitForEvent('download')
  await page.getByRole('button', { name: 'Carta PDF' }).click()
  const download = await downloadPromise
  expect(download.suggestedFilename()).toMatch(/^carta-oferta-.+\.pdf$/)
})

test('an approver overrides an out-of-band salary with a written reason', async ({ page, request }) => {
  const suffix = Math.random().toString(36).slice(2, 6).toUpperCase()
  const setup = await prepare(request, { suffix, headcount: 2 })

  const approverEmail = `aprobador-${suffix.toLowerCase()}@acme.test`
  const admin = { Authorization: `Bearer ${await tokenOf(request, adminEmail, adminPassword)}` }

  await created(request, admin, '/api/v1/users', {
    email: approverEmail,
    fullName: `Aprobador ${suffix}`,
    password,
    roles: ['recruiter', 'approver'],
  })

  await signIn(page, approverEmail, password)
  await openFinalists(page, setup.vacancyId)

  await page
    .getByRole('row', { name: /Oferta/ })
    .getByRole('link', { name: 'Gestionar oferta' })
    .first()
    .click()

  await page.getByLabel('Fecha de inicio').fill('2027-02-01')
  await page.getByLabel('Salario mensual bruto').fill('50000')
  await page.getByLabel('Motivo del override').fill('La banda no alcanza para el perfil; dirección lo autorizó.')
  await page.getByRole('button', { name: 'Crear la oferta' }).click()

  await expect(page.getByRole('heading', { name: 'Oferta registrada' })).toBeVisible()
  await expect(page.getByText('La banda no alcanza para el perfil; dirección lo autorizó.')).toBeVisible()
})

test('the contract blocks registration until the document, then closes the chair', async ({ page, request }) => {
  const suffix = Math.random().toString(36).slice(2, 6).toUpperCase()
  const setup = await prepare(request, { suffix, headcount: 1 })

  // V2-020: the candidate record needs its required document approved before the contract.
  const admin = { Authorization: `Bearer ${await tokenOf(request, adminEmail, adminPassword)}` }
  const uploaded = await request.post(`/api/v1/candidates/${setup.candidateId}/documents`, {
    headers: admin,
    multipart: {
      documentTypeId: setup.documentTypeId,
      file: {
        name: 'identificacion.pdf',
        mimeType: 'application/pdf',
        buffer: pdf(`record-${suffix}`),
      },
    },
  })
  const uploadedBody = await uploaded.text()
  expect(uploaded.ok(), `record document: ${uploaded.status} ${uploadedBody}`).toBeTruthy()
  const recordDocument = JSON.parse(uploadedBody) as { id: string }

  await sent(
    request,
    admin,
    'POST',
    `/api/v1/candidates/${setup.candidateId}/documents/${recordDocument.id}/review`,
    { decision: 'approve' },
  )

  await signIn(page)
  await openFinalists(page, setup.vacancyId)

  await page
    .getByRole('row', { name: /Contrato/ })
    .getByRole('link', { name: 'Gestionar contrato' })
    .first()
    .click()

  await expect(page).toHaveURL(new RegExp(`/vacantes/${setup.vacancyId}/postulaciones/.+/contrato`))
  await expect(page.getByText(/Faltan obligatorios/)).toBeVisible()

  // V2-072: the appointment is scheduled from the contract screen, before the documents.
  await page.getByLabel('Lugar o enlace').fill('Oficinas centrales')
  await page.getByRole('button', { name: 'Agendar cita' }).click()
  await expect(page.getByText('Agendada')).toBeVisible()

  const register = page.getByRole('button', { name: 'Registrar el contrato' })
  await expect(register).toBeDisabled()

  await page
    .getByLabel(`Subir ${setup.documentTypeName}`)
    .setInputFiles({ name: 'identificacion.pdf', mimeType: 'application/pdf', buffer: pdf('identificacion') })

  await expect(page.getByText('Los documentos obligatorios están completos.')).toBeVisible()
  await expect(page.getByText('identificacion.pdf')).toBeVisible()

  await page.getByLabel('Archivo del contrato').setInputFiles({
    name: 'contrato.pdf',
    mimeType: 'application/pdf',
    buffer: pdf('contrato'),
  })
  await page.getByLabel('Fecha de firma').fill('2026-12-20')
  await page.getByLabel('Fecha de inicio').fill('2027-01-05')
  await page.getByLabel('Firmante').fill('Ana Firmante')
  await page.getByLabel('Plantilla de contrato').selectOption({ label: setup.contractTemplateName })

  await expect(register).toBeEnabled()
  await register.click()

  await expect(page.getByRole('heading', { name: 'Contrato registrado' })).toBeVisible()
  await expect(page.getByText('1 de 1 plazas')).toBeVisible()

  const appointments = (await (
    await request.get(`/api/v1/applications/${setup.applicationId}/signing-appointments`, {
      headers: admin,
    })
  ).json()) as { status: string }[]
  expect(appointments.some((appointment) => appointment.status === 'completed')).toBeTruthy()

  await page.getByRole('button', { name: 'Verificar el hash' }).click()
  await expect(page.getByText('El archivo coincide con el hash registrado.')).toBeVisible()

  // T-098: the checklist names the contract, so a reload reopens the record instead of the form.
  await page.reload()
  await expect(page.getByRole('heading', { name: 'Contrato registrado' })).toBeVisible()
  await expect(page.getByText('1 de 1 plazas')).toBeVisible()
})
