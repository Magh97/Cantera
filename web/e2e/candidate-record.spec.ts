import { expect, test, type Page, type Route } from '@playwright/test'

/**
 * V2-024. The expediente tab inside the candidate detail: masked identifiers, the checklist with its
 * review and the link RH resends. The candidate and the API are answered at the edge so the case
 * focuses on the screen; the real review and access endpoints are covered by the integration suite.
 */
const candidateId = '11111111-1111-1111-1111-111111111111'
const adminEmail = process.env.CANTERA_E2E_EMAIL ?? 'admin@acme.test'
const adminPassword = process.env.CANTERA_E2E_PASSWORD ?? 'Cantera.2026!'

async function signIn(page: Page) {
  await page.goto('/')
  await page.getByLabel('Correo corporativo').fill(adminEmail)
  await page.getByLabel('Contraseña').fill(adminPassword)
  await page.getByRole('button', { name: 'Entrar' }).click()
  await expect(page.getByRole('navigation', { name: 'Áreas' })).toBeVisible()
}

test('the expediente tab shows the masked profile, reviews a document and resends the link', async ({ page }) => {
  let reviewed = false

  await page.route(`**/api/v1/candidates/${candidateId}`, async (route: Route) => {
    await route.fulfill({
      json: {
        id: candidateId,
        fullName: 'Lucía Mena',
        email: 'lucia@example.test',
        phone: null,
        blocked: false,
        sourceChannelId: null,
        sourceChannelName: null,
        anonymizedAt: null,
        applications: [],
        timeline: [],
      },
    })
  })

  await page.route(`**/api/v1/candidates/${candidateId}/record`, async (route: Route) => {
    await route.fulfill({
      json: {
        candidateId,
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
          sections: [{ key: 'personal', name: 'Datos personales', status: 'complete', available: true, detail: null }],
        },
        nextStep: 'Foto del candidato',
        photo: null,
        documents: [],
      },
    })
  })

  await page.route(`**/api/v1/candidates/${candidateId}/documents`, async (route: Route) => {
    if (route.request().method() === 'POST') {
      reviewed = true
      await route.fulfill({ json: {} })
      return
    }

    await route.fulfill({
      json: {
        candidateId,
        complete: false,
        required: 1,
        approved: 0,
        rejected: 0,
        pending: 1,
        items: [
          {
            documentTypeId: '22222222-2222-2222-2222-222222222222',
            key: 'identification',
            name: 'Identificación oficial',
            required: true,
            documentId: '44444444-4444-4444-4444-444444444444',
            status: 'pending',
            reason: null,
            fileId: '55555555-5555-5555-5555-555555555555',
            fileName: 'identificacion.pdf',
            version: 1,
          },
        ],
      },
    })
  })

  await page.route(`**/api/v1/candidates/${candidateId}/documents/44444444-4444-4444-4444-444444444444/review`, async (route: Route) => {
    reviewed = true
    await route.fulfill({ json: { status: 'approved' } })
  })

  await page.route(`**/api/v1/candidates/${candidateId}/portal-access`, async (route: Route) => {
    await route.fulfill({
      json: {
        candidateId,
        accessId: '66666666-6666-6666-6666-666666666666',
        link: 'https://localhost/portal?acceso=66666666-6666-6666-6666-666666666666',
        expiresAt: '2027-01-01T00:00:00Z',
        emailSent: false,
        recipient: 'lucia@example.test',
      },
    })
  })

  await page.route(`**/api/v1/candidates/${candidateId}/photo`, async (route: Route) => {
    await route.fulfill({ status: 404, body: '' })
  })

  await signIn(page)
  await page.goto(`/candidatos/${candidateId}`)
  await page.getByRole('tab', { name: 'Expediente' }).click()

  await expect(page.getByText('GALM****A1')).toBeVisible()
  await expect(page.getByText('Pendiente de revisión')).toBeVisible()

  await page.getByRole('button', { name: 'Aprobar' }).click()
  await expect.poll(() => reviewed).toBe(true)

  await page.getByRole('button', { name: 'Reenviar acceso' }).click()
  await expect(page.getByText(/portal\?acceso=/)).toBeVisible()
})
