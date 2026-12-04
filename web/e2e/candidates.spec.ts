import { expect, test } from '@playwright/test'
import { pdf, prepareVacancy, signIn } from './support/prepare'

/**
 * T-101. The intake screen's job: take a CV, route it to a vacancy and its channel, and turn it into
 * a candidate only after the notice is accepted. The queue is re-read after every action, so the
 * assertions wait for the row to change rather than trusting a stale table.
 */
test('a CV uploads, routes and becomes a candidate from the queue', async ({ page, request }) => {
  const suffix = Math.random().toString(36).slice(2, 6).toUpperCase()
  const setup = await prepareVacancy(request, { suffix, headcount: 1 })
  const fileName = `cv-${suffix}.pdf`
  const candidateName = `Candidato ${suffix}`

  await signIn(page)
  await page.goto('/candidatos')
  await expect(page.getByRole('heading', { name: 'Cola de recepciones' })).toBeVisible()

  await page.getByLabel('Subir un CV').setInputFiles({
    name: fileName,
    mimeType: 'application/pdf',
    buffer: pdf(suffix),
  })

  const row = page.getByRole('row', { name: new RegExp(fileName.replace('.', '\\.')) })
  await expect(row).toBeVisible()
  await expect(row).toContainText('Sin enrutar')

  await row.getByRole('button', { name: 'Enrutar' }).click()

  const route = page.getByRole('dialog', { name: /Enrutar el CV de/ })
  await expect(route).toBeVisible()
  await route.getByLabel('Vacante').selectOption(setup.vacancyId)
  await expect(route.getByLabel('Canal de origen')).toBeVisible()
  await route.getByRole('button', { name: 'Enrutar' }).click()

  const routed = page.getByRole('row', { name: new RegExp(fileName.replace('.', '\\.')) })
  await expect(routed).toContainText('Enrutada')
  await routed.getByRole('button', { name: 'Crear candidato' }).click()

  const create = page.getByRole('dialog', { name: /Crear el candidato de/ })
  await expect(create).toBeVisible()
  await create.getByLabel('Nombre completo').fill(candidateName)
  await create.getByRole('checkbox').check()
  await create.getByRole('button', { name: 'Crear candidato' }).click()

  await expect(page).toHaveURL(new RegExp('/candidatos/.+'))
  await expect(page.getByRole('heading', { name: candidateName })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Postulaciones' })).toBeVisible()
  await expect(page.getByText(setup.vacancyTitle)).toBeVisible()
  await expect(page.getByText('Recepción')).toBeVisible()

  await page.goto('/candidatos')
  await expect(page.getByRole('row', { name: new RegExp(fileName.replace('.', '\\.')) })).toHaveCount(0)
})
