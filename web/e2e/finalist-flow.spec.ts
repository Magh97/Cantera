import { expect, test, type Page } from '@playwright/test'
import {
  adminEmail,
  adminPassword,
  created,
  curp,
  preparePortalCandidate,
  sent,
  tokenOf,
} from './support/portalSetup'

/**
 * V2-068. The whole finalist in one flow: the candidate completes the record it needs, the interview
 * is negotiated from the agenda, and RH proposes, confirms and validates the finalist with the nine
 * points ready. The API prepares what the screen is not about; the assertions happen in the browser.
 */
test('the interview is negotiated and the finalist walks proposed, confirmed and validated', async ({
  page,
  request,
}) => {
  const suffix = Math.random().toString(36).slice(2, 6).toUpperCase()
  const setup = await preparePortalCandidate(request, suffix)
  const admin = { Authorization: `Bearer ${await tokenOf(request, adminEmail, adminPassword)}` }

  await publishHealthQuestionnaire(request, admin, suffix)
  await completePortalRecord(page, setup.accessId, setup.documentTypeName)
  await approveDocument(request, admin, setup.candidateId)

  const pipeline = (await (
    await request.get(`/api/v1/vacancies/${setup.vacancyId}/pipeline`, { headers: admin })
  ).json()) as { stages: { cards: { applicationId: string; candidateId: string }[] }[] }
  const application = pipeline.stages
    .flatMap((stage) => stage.cards)
    .find((card) => card.candidateId === setup.candidateId)
  expect(application, 'the application of the candidate').toBeTruthy()

  await sent(request, admin, 'POST', `/api/v1/applications/${application!.applicationId}/screen`, {
    answers: [],
  })

  const me = (await (await request.get('/api/v1/auth/me', { headers: admin })).json()) as { id: string }
  const interviewAt = new Date()
  interviewAt.setDate(interviewAt.getDate() + 9)
  interviewAt.setHours(21, 15, 0, 0)

  const interview = (await (
    await request.post(`/api/v1/applications/${application!.applicationId}/interviews`, {
      headers: admin,
      data: {
        scheduledAt: interviewAt.toISOString(),
        durationMin: 45,
        mode: 'video',
        location: 'https://meet.example.test/finalista',
        panel: [me.id],
      },
    })
  ).json()) as { id: string }

  await negotiate(request, page, admin, interview.id, suffix)
  await sent(request, admin, 'POST', `/api/v1/interviews/${interview.id}/result`, {
    result: 'passed',
    note: 'Cumple el perfil.',
  })

  await page.goto(`/candidatos/${setup.candidateId}`)
  await page.getByRole('button', { name: 'Finalista' }).click()

  const dialog = page.getByRole('dialog', {
    name: new RegExp(`Finalista de Persona Portal ${suffix}`),
  })
  await expect(dialog).toBeVisible()

  await dialog.getByRole('button', { name: 'Proponer finalista' }).click()
  await expect(dialog.getByText('Propuesto', { exact: true })).toBeVisible()

  await dialog.getByRole('button', { name: 'Confirmar finalista' }).click()
  await expect(dialog.getByText('Confirmado', { exact: true })).toBeVisible()

  await expect(dialog.getByRole('heading', { name: 'Lista de validación' })).toBeVisible()
  await expect(dialog.getByRole('button', { name: 'Validar finalista' })).toBeEnabled()
  await dialog.getByRole('button', { name: 'Validar finalista' }).click()
  await expect(dialog.getByText('Validado', { exact: true })).toBeVisible()
})

/** The reset drops the health catalogue, so this spec publishes the questionnaire it answers. */
async function publishHealthQuestionnaire(
  request: import('@playwright/test').APIRequestContext,
  admin: { Authorization: string },
  suffix: string,
) {
  const draft = await created(request, admin, '/api/v1/health/questionnaires', {})
  const key = `finalist_${suffix.toLowerCase()}`

  const withQuestion = (await created(
    request,
    admin,
    `/api/v1/health/questionnaires/${draft.id}/questions`,
    {
      key,
      text: '¿Tienes alguna alergia declarada?',
      kind: 'single_choice',
      position: 1,
      required: true,
    },
  )) as unknown as { questions: { id: string; key: string }[] }

  const question = withQuestion.questions.find((row) => row.key === key)
  expect(question, 'the finalist question').toBeTruthy()

  await created(request, admin, `/api/v1/health/questions/${question!.id}/options`, {
    key: 'yes',
    label: 'Sí',
    position: 1,
  })
  await created(request, admin, `/api/v1/health/questions/${question!.id}/options`, {
    key: 'no',
    label: 'No',
    position: 2,
  })
  await sent(request, admin, 'POST', `/api/v1/health/questionnaires/${draft.id}/publish`, {})
}

/** The record half the checklist asks for: profile, document and health. */
async function completePortalRecord(page: Page, accessId: string, documentTypeName: string) {
  await page.goto(`/portal?acceso=${accessId}`)
  await page.getByLabel('CURP').fill(curp)
  await page.getByRole('button', { name: 'Entrar al portal' }).click()
  await expect(page.getByRole('heading', { name: /Hola, Persona Portal/ })).toBeVisible()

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

  // The save reloads the record and the questionnaire in the background; reloading first keeps
  // that refresh from clearing the answers the next step is about to give.
  await page.reload()
  await expect(page.getByRole('heading', { name: 'Salud' })).toBeVisible()

  const no = page.getByRole('radio', { name: 'No', exact: true })
  await expect(no.first()).toBeVisible()
  const questions = await no.count()
  expect(questions, 'the published health questionnaire').toBeGreaterThan(0)

  for (let index = 0; index < questions; index++) {
    await no.nth(index).check()
  }

  await page.getByRole('button', { name: 'Enviar cuestionario' }).click()
  await expect(page.getByText('Cuestionario de salud enviado.')).toBeVisible()

  await page.getByLabel(`Subir ${documentTypeName}`).setInputFiles({
    name: 'identificacion.pdf',
    mimeType: 'application/pdf',
    buffer: Buffer.from('%PDF-1.7 identificacion del finalista'),
  })
  await expect(page.getByText('Documento enviado; queda en revisión de Recursos Humanos.')).toBeVisible()
}

async function approveDocument(
  request: import('@playwright/test').APIRequestContext,
  admin: { Authorization: string },
  candidateId: string,
) {
  const checklist = (await (
    await request.get(`/api/v1/candidates/${candidateId}/documents`, { headers: admin })
  ).json()) as { items: { documentId: string | null }[] }
  const documentId = checklist.items.find((item) => item.documentId)?.documentId
  expect(documentId, 'the uploaded document').toBeTruthy()

  await sent(
    request,
    admin,
    'POST',
    `/api/v1/candidates/${candidateId}/documents/${documentId}/review`,
    { decision: 'approve' },
  )
}

/** Admin offers a date from the agenda; the requester accepts it through the API. */
async function negotiate(
  request: import('@playwright/test').APIRequestContext,
  page: Page,
  admin: { Authorization: string },
  interviewId: string,
  suffix: string,
) {
  await page.goto('/')
  await page.getByLabel('Correo corporativo').fill(adminEmail)
  await page.getByLabel('Contraseña').fill(adminPassword)
  await page.getByRole('button', { name: 'Entrar' }).click()
  await expect(page.getByRole('navigation', { name: 'Áreas' })).toBeVisible()

  await page.goto('/entrevistas')
  const item = page.locator('.agenda__item').filter({ hasText: `Persona Portal ${suffix}` })
  await expect(item).toBeVisible()

  const proposalDate = new Date()
  proposalDate.setDate(proposalDate.getDate() + 10)
  const date = proposalDate.toISOString().slice(0, 10)

  await item.getByRole('button', { name: 'Proponer o responder fecha' }).click()
  await item.getByLabel('Fecha propuesta').fill(date)
  await item.getByLabel('Hora propuesta').fill('18:30')
  await item.getByLabel('Nota (opcional)').fill('Cambio de agenda del panel.')
  await item.getByRole('button', { name: 'Proponer fecha' }).click()
  await expect(item.getByText('Propuesta vigente:')).toBeVisible()

  const proposals = (await (
    await request.get(`/api/v1/interviews/${interviewId}/proposals`, { headers: admin })
  ).json()) as { id: string; status: string }[]
  const pending = proposals.find((proposal) => proposal.status === 'pending')
  expect(pending, 'the pending proposal').toBeTruthy()

  const requester = {
    Authorization: `Bearer ${await tokenOf(request, `pf-jefe-${suffix.toLowerCase()}@acme.test`, adminPassword)}`,
  }
  await sent(request, requester, 'POST', `/api/v1/interview-proposals/${pending!.id}/response`, {
    decision: 'accepted',
  })

  await page.reload()
  await item.getByRole('button', { name: 'Proponer o responder fecha' }).click()
  await expect(item.getByText('No hay una propuesta vigente para esta entrevista.')).toBeVisible()
}
