import { expect, test, type Route } from '@playwright/test'

/**
 * V2-023. The record surface: personal data prefilled from the masked read, progress and next step,
 * a photo slot and the document checklist with status and reason. The API is answered at the edge
 * so the case exercises the screen, not a seeded candidate.
 */
const record = {
  candidateId: '11111111-1111-1111-1111-111111111111',
  fullName: 'Lucía Mena',
  email: 'lucia@example.test',
  personal: {
    hasCurp: true,
    curpMasked: 'GALM****A1',
    hasNss: true,
    nssMasked: '1234****01',
    birthDate: '1990-05-15',
    street: 'Avenida Reforma',
    exteriorNumber: '123',
    interiorNumber: null,
    neighborhood: 'Centro',
    city: 'Ciudad de México',
    state: 'Ciudad de México',
    postalCode: '06000',
    emergencyName: 'María López',
    emergencyRelationship: 'Madre',
    emergencyPhone: '5555555555',
  },
  progress: {
    percent: 20,
    completed: 1,
    total: 5,
    sections: [
      { key: 'personal', name: 'Datos personales', status: 'complete', available: true, detail: null },
      { key: 'photo', name: 'Foto del candidato', status: 'pending', available: false, detail: 'Disponible en 2.0.2' },
      { key: 'documents', name: 'Documentos', status: 'pending', available: false, detail: 'Disponible en 2.0.2' },
      { key: 'health', name: 'Cuestionario de salud', status: 'pending', available: false, detail: 'Disponible en 2.0.3' },
      { key: 'appointment', name: 'Cita y contrato', status: 'pending', available: false, detail: 'Disponible en 2.0.6' },
    ],
  },
  nextStep: 'Foto del candidato',
  photo: null,
  documents: [],
}

const checklist = {
  candidateId: record.candidateId,
  complete: false,
  required: 1,
  approved: 0,
  rejected: 0,
  pending: 0,
  items: [
    {
      documentTypeId: '22222222-2222-2222-2222-222222222222',
      key: 'identification',
      name: 'Identificación oficial',
      required: true,
      documentId: null,
      status: null,
      reason: null,
      fileId: null,
      fileName: null,
      version: null,
    },
    {
      documentTypeId: '33333333-3333-3333-3333-333333333333',
      key: 'other',
      name: 'Otro',
      required: false,
      documentId: null,
      status: null,
      reason: null,
      fileId: null,
      fileName: null,
      version: null,
    },
  ],
}

test('the record shows the data, the progress and the document checklist', async ({ page }) => {
  let saved: Record<string, unknown> | null = null
  let uploadedDocument = false
  let uploadedPhoto = false

  await page.addInitScript(() => {
    sessionStorage.setItem(
      'cantera.portal',
      JSON.stringify({ token: 'test-portal-token', expiresAt: Date.now() + 60_000 }),
    )
  })

  await page.route('**/api/v1/portal/record', async (route: Route) => {
    if (route.request().method() === 'PUT') {
      saved = route.request().postDataJSON() as Record<string, unknown>
      await route.fulfill({ json: { ...record, personal: { ...record.personal, street: 'Calle Nueva' } } })
      return
    }

    await route.fulfill({ json: record })
  })

  await page.route('**/api/v1/portal/contract', async (route: Route) => {
    await route.fulfill({
      json: { applicationId: null, appointment: null, contract: null },
    })
  })

  await page.route('**/api/v1/portal/documents', async (route: Route) => {
    if (route.request().method() === 'POST') {
      uploadedDocument = true
      await route.fulfill({ json: { id: '44444444-4444-4444-4444-444444444444' } })
      return
    }

    await route.fulfill({ json: checklist })
  })

  await page.route('**/api/v1/portal/photo', async (route: Route) => {
    if (route.request().method() === 'PUT') {
      uploadedPhoto = true
      await route.fulfill({ json: { fileId: '55555555-5555-5555-5555-555555555555' } })
      return
    }

    await route.fulfill({ status: 404, body: '' })
  })

  await page.route('**/api/v1/portal/health', async (route: Route) => {
    await route.fulfill({
      json: {
        questionnaireId: null,
        version: null,
        status: 'none',
        submitted: false,
        submittedAt: null,
        complete: false,
        answered: 0,
        required: 0,
        missingRequired: [],
        conditions: [],
        questions: [],
      },
    })
  })

  await page.goto('/portal/expediente')

  await expect(page.getByRole('heading', { name: 'Hola, Lucía Mena' })).toBeVisible()
  await expect(page.getByText('20% completado. Siguiente paso: Foto del candidato.')).toBeVisible()
  await expect(page.getByLabel('Calle')).toHaveValue('Avenida Reforma')
  await expect(page.getByText('Falta')).toHaveCount(2)

  await page.getByLabel('Calle').fill('Calle Nueva')
  await page.getByRole('button', { name: 'Guardar datos' }).click()

  await expect.poll(() => saved).not.toBeNull()
  const body = saved as Record<string, unknown>
  expect(body.curp).toBeUndefined()
  expect(body.nss).toBeUndefined()

  await page.getByLabel('Subir Identificación oficial').setInputFiles({
    name: 'identificacion.pdf',
    mimeType: 'application/pdf',
    buffer: Buffer.from('%PDF-1.7 identificacion'),
  })
  await expect.poll(() => uploadedDocument).toBe(true)

  await page.getByLabel('Subir una foto').setInputFiles({
    name: 'foto.png',
    mimeType: 'image/png',
    buffer: Buffer.from([0x89, 0x50, 0x4e, 0x47]),
  })
  await expect.poll(() => uploadedPhoto).toBe(true)
})
