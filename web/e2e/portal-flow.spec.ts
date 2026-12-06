import { expect, test, type Page } from '@playwright/test'

/**
 * V2-026. The full portal flow with the real API: RH creates the candidate and issues the link, the
 * first access enrolls the CURP, the candidate completes the personal block, uploads the photo and
 * the required document, and after RH approves it the portal reads the approval.
 */

import {
  adminEmail,
  adminPassword,
  curp,
  preparePortalCandidate,
  sent,
  tokenOf,
} from './support/portalSetup'

const onePixelPng = Buffer.from(
  'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+ip1sAAAAASUVORK5CYII=',
  'base64',
)
async function signInPortal(page: Page, accessId: string) {
  await page.goto(`/portal?acceso=${accessId}`)
  await expect(page.getByRole('heading', { name: 'Acceso al portal' })).toBeVisible()
  await page.getByLabel('CURP').fill(curp)
  await page.getByRole('button', { name: 'Entrar al portal' }).click()
  await expect(page.getByRole('heading', { name: /Hola, Persona Portal/ })).toBeVisible()
}

test('the candidate completes the record and reads the approval after RH reviews it', async ({ page, request }) => {
  const suffix = Math.random().toString(36).slice(2, 6).toUpperCase()
  const setup = await preparePortalCandidate(request, suffix)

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
