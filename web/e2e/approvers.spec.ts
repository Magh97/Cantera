import { expect, test, type APIRequestContext, type Page } from '@playwright/test'
import { adminEmail, adminPassword, created, sent, tokenOf, type Headers } from './support/portalSetup'

/**
 * V2-046. The approver catalogue in the browser: the administrator adds an account to a unit, the
 * next request in that unit reports the fixed approver in its chain, and deactivating it takes the
 * level out of the following request.
 */
const password = 'Cantera.2026!'

test('an approver added to a unit enters the chain and deactivating takes it out', async ({
  page,
  request,
}) => {
  const suffix = Math.random().toString(36).slice(2, 6).toUpperCase()
  const headers = { Authorization: `Bearer ${await tokenOf(request, adminEmail, adminPassword)}` }

  const unit = await created(request, headers, '/api/v1/org-units', {
    code: `APR-${suffix}`,
    name: `Unidad aprobadores ${suffix}`,
  })
  const account = await created<{ user: { id: string } }>(request, headers, '/api/v1/users', {
    email: `aprobador-${suffix.toLowerCase()}@acme.test`,
    fullName: `Aprobador ${suffix}`,
    password,
    roles: ['approver'],
  })
  const setup = await requestFixture(request, headers, unit.id, suffix)

  await signIn(page)

  await page.getByRole('link', { name: 'Catálogos' }).click()
  await page.getByRole('link', { name: 'Aprobadores', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Aprobadores de solicitudes' })).toBeVisible()

  await page.getByLabel('Ámbito').selectOption('unit')
  await page.getByLabel('Unidad').selectOption(unit.id)
  await page.getByLabel('Nivel').fill('1')
  await page.getByLabel('Cuenta').selectOption(account.user.id)
  await page.getByRole('button', { name: 'Agregar aprobador' }).click()

  const row = page.getByRole('row', { name: new RegExp(`Aprobador ${suffix}`) })
  await expect(row).toContainText('Activo')
  await expect(row).toContainText('1')

  const withApprover = await chainOf(request, headers, setup.positionId, setup.templateId)
  expect(withApprover.some((row) => row.basis === 'fixed' && row.name === `Aprobador ${suffix}`)).toBeTruthy()

  await row.getByRole('button', { name: 'Desactivar' }).click()
  await expect(row).toContainText('Inactivo')

  const withoutApprover = await chainOf(request, headers, setup.positionId, setup.templateId)
  expect(withoutApprover.some((row) => row.basis === 'fixed')).toBeFalsy()
})

async function requestFixture(
  request: APIRequestContext,
  headers: Headers,
  unitId: string,
  suffix: string,
): Promise<{ templateId: string; positionId: string }> {
  const position = await created(request, headers, '/api/v1/positions', {
    code: `APR-${suffix}-P`,
    title: `Puesto aprobadores ${suffix}`,
    unitId,
    singleHeadcount: false,
  })
  const template = await created(request, headers, '/api/v1/job-templates', {
    name: `Plantilla aprobadores ${suffix}`,
    purpose: 'Sostener el servicio',
    description: 'Responsable de una parte concreta del servicio.',
    positionId: position.id,
    salaryMin: '30000.0000',
    salaryMax: '40000.0000',
    responsibilities: ['Sostener el servicio'],
    skills: [],
  })

  return { templateId: template.id, positionId: position.id }
}

async function chainOf(
  request: APIRequestContext,
  headers: Headers,
  positionId: string,
  templateId: string,
): Promise<{ level: number; basis: string; name: string }[]> {
  const created_ = await created(request, headers, '/api/v1/requests', {
    kind: 'new',
    templateId,
    headcount: 1,
    targetStartDate: '2027-02-01',
    justification: 'La plaza sostiene una parte concreta del servicio y no puede quedar vacía.',
    budgetMonthly: '36000.0000',
    fundingSource: 'Presupuesto de operación',
    positionId,
  })

  await sent(request, headers, 'POST', `/api/v1/requests/${created_.id}/submit`, {})

  const detail = (await (
    await request.get(`/api/v1/requests/${created_.id}`, { headers })
  ).json()) as { chain: { level: number; basis: string; name: string }[] }

  return detail.chain
}

async function signIn(page: Page) {
  await page.goto('/')
  await page.getByLabel('Correo corporativo').fill(adminEmail)
  await page.getByLabel('Contraseña').fill(adminPassword)
  await page.getByRole('button', { name: 'Entrar' }).click()
  await expect(page.getByRole('navigation', { name: 'Áreas' })).toBeVisible()
}
