import { expect, test, type APIRequestContext, type Page } from '@playwright/test'

/**
 * T-121's criteria in the browser: the filters narrow the log to one entity id, the row says who
 * made the change, and the entry shows the two snapshots and the recorded reason. The action that
 * writes the entry is a role replacement through the API, so the test does not depend on a flow
 * that other specs already exercise.
 */
const email = process.env.CANTERA_E2E_EMAIL ?? 'admin@acme.test'
const password = process.env.CANTERA_E2E_PASSWORD ?? 'Cantera.2026!'

async function token(request: APIRequestContext): Promise<string> {
  const response = await request.post('/api/v1/auth/login', { data: { email, password } })
  expect(response.ok()).toBeTruthy()

  return (await response.json()).accessToken as string
}

async function signIn(page: Page) {
  await page.goto('/')
  await page.getByLabel('Correo corporativo').fill(email)
  await page.getByLabel('Contraseña').fill(password)
  await page.getByRole('button', { name: 'Entrar' }).click()
  await expect(page.getByRole('navigation', { name: 'Áreas' })).toBeVisible()
}

test('the audit query filters by entity id and the entry shows both snapshots', async ({
  page,
  request,
}) => {
  const authorization = { Authorization: `Bearer ${await token(request)}` }
  const suffix = Math.random().toString(36).slice(2, 8)

  const created = await request.post('/api/v1/users', {
    headers: authorization,
    data: {
      email: `auditoria-${suffix}@acme.test`,
      fullName: `Cuenta de auditoría ${suffix}`,
      password: 'Cantera.2026!',
      roles: [],
    },
  })
  expect(created.ok()).toBeTruthy()
  const userId = ((await created.json()) as { user: { id: string } }).user.id

  const replaced = await request.put(`/api/v1/users/${userId}/roles`, {
    headers: authorization,
    data: { roles: ['requester'] },
  })
  expect(replaced.ok()).toBeTruthy()

  await signIn(page)
  await page.getByRole('link', { name: 'Administración' }).click()
  await page.getByRole('link', { name: 'Auditoría' }).click()
  await expect(page.getByRole('heading', { name: 'Auditoría' })).toBeVisible()

  await page.getByLabel('Entidad', { exact: true }).fill('user_role')
  await page.getByLabel('Id de la entidad').fill(userId)
  await page.getByRole('button', { name: 'Consultar' }).click()

  const row = page.getByRole('row', { name: /user_role/ }).first()
  await expect(row).toBeVisible()
  await expect(row).toContainText('replace')
  await expect(row).toContainText(email)

  await row.getByRole('button', { name: 'Abrir' }).click()

  await expect(page.getByRole('heading', { name: 'Entrada de auditoría' })).toBeVisible()
  await expect(page.getByText('user_role · replace')).toBeVisible()
  await expect(page.getByText('Sin motivo registrado')).toBeVisible()

  const diff = page.getByRole('table')
  await expect(diff.getByRole('row', { name: /roles/ })).toContainText('requester')
})
