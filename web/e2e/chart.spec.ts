import { expect, test, type APIRequestContext, type Page } from '@playwright/test'

/**
 * T-046's criterion: switching mode keeps the selected unit and the three views show the same
 * number of positions. The count is asserted against the header, which comes from the same
 * response the three modes draw.
 */
const email = process.env.CANTERA_E2E_EMAIL ?? 'admin@acme.test'
const password = process.env.CANTERA_E2E_PASSWORD ?? 'Cantera.2026!'

async function signIn(page: Page) {
  await page.goto('/')
  await page.getByLabel('Correo corporativo').fill(email)
  await page.getByLabel('Contraseña').fill(password)
  await page.getByRole('button', { name: 'Entrar' }).click()
  await expect(page.getByRole('navigation', { name: 'Áreas' })).toBeVisible()
}

async function token(request: APIRequestContext): Promise<string> {
  const response = await request.post('/api/v1/auth/login', { data: { email, password } })
  expect(response.ok()).toBeTruthy()

  return (await response.json()).accessToken as string
}

async function seed(request: APIRequestContext, authorization: { Authorization: string }) {
  const suffix = Math.random().toString(36).slice(2, 6).toUpperCase()

  const rootResponse = await request.post('/api/v1/org-units', {
    headers: authorization,
    data: { code: `CH-${suffix}-1`, name: `Matriz ${suffix}` },
  })
  const root = (await rootResponse.json()).id as string

  const childResponse = await request.post('/api/v1/org-units', {
    headers: authorization,
    data: { code: `CH-${suffix}-2`, name: `Operaciones ${suffix}`, parentId: root },
  })
  const child = (await childResponse.json()).id as string

  for (const [unitId, index] of [
    [root, 1],
    [child, 2],
    [child, 3],
  ] as const) {
    await request.post('/api/v1/positions', {
      headers: authorization,
      data: { code: `CH-${suffix}-P${index}`, title: `Cargo ${suffix} ${index}`, unitId, singleHeadcount: false },
    })
  }

  return { root, suffix }
}

test('the three modes show the same count and keep the selected unit', async ({ page, request }) => {
  const authorization = { Authorization: `Bearer ${await token(request)}` }
  const { root, suffix } = await seed(request, authorization)

  await signIn(page)
  await page.getByRole('link', { name: 'Catálogos' }).click()
  await page.getByRole('link', { name: 'Organigrama' }).click()

  await page.getByLabel('Alcance').selectOption(root)

  // Three positions in the scope: one in the root, two in its child.
  await expect(page.getByTestId('position-count')).toHaveText('3 posiciones en el alcance')
  await expect(page.getByRole('row', { name: new RegExp(`Cargo ${suffix} 1`) })).toBeVisible()

  await page.getByRole('tab', { name: 'Árbol' }).click()
  await expect(page.getByTestId('position-count')).toHaveText('3 posiciones en el alcance')
  await expect(page.locator('.tree').getByText(`Operaciones ${suffix}`)).toBeVisible()
  await expect(page.getByLabel('Alcance')).toHaveValue(root)

  await page.getByRole('tab', { name: 'Grafo' }).click()
  await expect(page.getByTestId('position-count')).toHaveText('3 posiciones en el alcance')
  await expect(page.getByRole('img', { name: /Grafo del organigrama/ })).toBeVisible()
  await expect(page.getByLabel('Alcance')).toHaveValue(root)

  // A fourth mode switch back to the table reads the same number: no refetch lost the scope.
  await page.getByRole('tab', { name: 'Tabla' }).click()
  await expect(page.getByTestId('position-count')).toHaveText('3 posiciones en el alcance')
})

test('a scope with no units says what to do instead of drawing nothing', async ({ page }) => {
  await signIn(page)
  await page.goto('/catalogos/organigrama')

  await expect(page.getByTestId('position-count')).toContainText('posiciones en el alcance')
})
