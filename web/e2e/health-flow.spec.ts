import { expect, test, type APIRequestContext } from '@playwright/test'
import {
  adminEmail,
  adminPassword,
  created,
  curp,
  preparePortalCandidate,
  sent,
  tokenOf,
  type Headers,
} from './support/portalSetup'

/**
 * V2-040. The whole health flow with the real API: RH publishes a questionnaire and a rule, the
 * candidate answers it in the portal, the answer opens the procedure, RH attends it from the record
 * and the dashboard shows the same numbers. The version is created here, so the flow does not depend
 * on whatever the editor spec left published.
 */
interface QuestionnaireBody {
  id: string
  questions: { id: string; key: string; options: { id: string; key: string }[] }[]
}

async function prepareQuestionnaire(
  request: APIRequestContext,
  headers: Headers,
  suffix: string,
): Promise<void> {
  const draft = await created(request, headers, '/api/v1/health/questionnaires', {})
  const key = `flow_allergy_${suffix}`.toLowerCase()

  const withQuestion = (await created(
    request,
    headers,
    `/api/v1/health/questionnaires/${draft.id}/questions`,
    {
      key,
      text: '¿Tienes alguna alergia declarada?',
      kind: 'single_choice',
      position: 1,
      required: true,
    },
  )) as unknown as QuestionnaireBody

  const question = withQuestion.questions.find((row) => row.key === key)
  expect(question, 'the draft question').toBeTruthy()

  const withYes = (await created(request, headers, `/api/v1/health/questions/${question!.id}/options`, {
    key: 'yes',
    label: 'Sí',
    position: 1,
  })) as unknown as QuestionnaireBody

  const yes = withYes.questions
    .find((row) => row.id === question!.id)
    ?.options.find((option) => option.key === 'yes')
  expect(yes, 'the yes option').toBeTruthy()

  await created(request, headers, `/api/v1/health/questions/${question!.id}/options`, {
    key: 'no',
    label: 'No',
    position: 2,
  })

  await created(request, headers, '/api/v1/health/rules', {
    key: `flow-allergy-${suffix.toLowerCase()}`,
    name: 'Alergia declarada',
    questionId: question!.id,
    optionId: yes!.id,
    procedureKey: 'medical_review',
    priority: 'high',
    alertText: 'Revisar la alergia antes de la propuesta.',
  })

  await sent(request, headers, 'POST', `/api/v1/health/questionnaires/${draft.id}/publish`, {})
}

test('the candidate answers, the rule opens a procedure and RH attends it from the record', async ({
  page,
  request,
}) => {
  const suffix = Math.random().toString(36).slice(2, 6).toUpperCase()
  const setup = await preparePortalCandidate(request, suffix)
  const authorization = { Authorization: `Bearer ${await tokenOf(request, adminEmail, adminPassword)}` }

  await prepareQuestionnaire(request, authorization, suffix)

  await page.goto(`/portal?acceso=${setup.accessId}`)
  await page.getByLabel('CURP').fill(curp)
  await page.getByRole('button', { name: 'Entrar al portal' }).click()

  await expect(page.getByRole('heading', { name: /Hola, Persona Portal/ })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Salud' })).toBeVisible()
  await page.getByRole('radio', { name: 'Sí', exact: true }).check()
  await page.getByRole('button', { name: 'Enviar cuestionario' }).click()

  await expect(page.getByText('Cuestionario de salud enviado.')).toBeVisible()
  await expect(
    page.getByText('Tu cuestionario está enviado y completo. Ya no se edita.'),
  ).toBeVisible()

  await page.goto('/')
  await page.getByLabel('Correo corporativo').fill(adminEmail)
  await page.getByLabel('Contraseña').fill(adminPassword)
  await page.getByRole('button', { name: 'Entrar' }).click()
  await expect(page.getByRole('navigation', { name: 'Áreas' })).toBeVisible()

  await page.goto(`/candidatos/${setup.candidateId}`)
  await page.getByRole('tab', { name: 'Salud' }).click()

  await expect(page.getByText('Alergia declarada', { exact: true })).toBeVisible()
  await expect(page.getByText('Pendiente').first()).toBeVisible()

  await page.getByLabel('Nota de atención').fill('Se revisó la alergia.')
  await page.getByRole('button', { name: 'Atender' }).click()

  await expect(page.getByText('Atendido').first()).toBeVisible()
  await expect(page.getByText('Salud en la ficha del candidato').first()).toBeVisible()

  await page.getByRole('link', { name: 'Abrir tablero' }).click()

  await expect(page.getByRole('heading', { name: 'Tablero de salud' })).toBeVisible()
  await expect(
    page.locator('.stat').filter({ hasText: 'Procedimientos atendidos' }),
  ).toContainText('1')

  const row = page.getByRole('row', { name: new RegExp(`Persona Portal ${suffix}`) })
  await expect(row).toContainText('Enviado')
  await expect(row.getByRole('cell').last()).toHaveText('1')
})
