import { expect, test, type APIRequestContext, type Page } from '@playwright/test'

/**
 * T-026's criterion: reparenting a unit to one of its descendants is blocked before submit, and the
 * dialog says why. The select simply does not offer the unit or anything under it.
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

async function seedTree(request: APIRequestContext, authorization: { Authorization: string }) {
  const suffix = Math.random().toString(36).slice(2, 6).toUpperCase()

  const root = await request.post('/api/v1/org-units', {
    headers: authorization,
    data: { code: `TREE-${suffix}-1`, name: `Matriz ${suffix}` },
  })
  expect(root.ok()).toBeTruthy()
  const rootId = (await root.json()).id as string

  const child = await request.post('/api/v1/org-units', {
    headers: authorization,
    data: { code: `TREE-${suffix}-2`, name: `Operaciones ${suffix}`, parentId: rootId },
  })
  expect(child.ok()).toBeTruthy()
  const childId = (await child.json()).id as string

  const grandchild = await request.post('/api/v1/org-units', {
    headers: authorization,
    data: { code: `TREE-${suffix}-3`, name: `Almacén ${suffix}`, parentId: childId },
  })
  expect(grandchild.ok()).toBeTruthy()

  return { rootId, childId, suffix }
}

test('reparenting into its own tree is not even offered and the dialog says why', async ({ page, request }) => {
  const authorization = { Authorization: `Bearer ${await token(request)}` }
  const { rootId, childId, suffix } = await seedTree(request, authorization)

  await signIn(page)
  await page.getByRole('link', { name: 'Catálogos' }).click()
  await page.getByRole('link', { name: 'Organización' }).click()

  const rootRow = page.locator('.tree__row', { hasText: `TREE-${suffix}-1` })
  await expect(rootRow).toBeVisible()
  await rootRow.getByRole('button', { name: 'Mover' }).click()

  const dialog = page.getByRole('dialog')
  await expect(dialog).toBeVisible()
  await expect(dialog).toContainText('No aparecen')

  // The unit itself and its descendants are absent from the options; a sibling root is not.
  const options = dialog.getByRole('option')
  await expect(options.filter({ hasText: `TREE-${suffix}-1` })).toHaveCount(0)
  await expect(options.filter({ hasText: `TREE-${suffix}-2` })).toHaveCount(0)
  await expect(options.filter({ hasText: `TREE-${suffix}-3` })).toHaveCount(0)
  await expect(options.filter({ hasText: 'Sin padre' })).toHaveCount(1)

  // Moving the child up to the root is allowed and persists.
  await dialog.getByRole('button', { name: 'Cancelar' }).click()
  const childRow = page.locator('.tree__row', { hasText: `TREE-${suffix}-2` })
  await childRow.getByRole('button', { name: 'Mover' }).click()
  await page.getByLabel('Nueva unidad padre').selectOption('')
  await page.getByRole('dialog').getByRole('button', { name: 'Mover' }).click()

  await expect(page.getByRole('dialog')).toHaveCount(0)

  const units = await (await request.get('/api/v1/org-units', { headers: authorization })).json()
  const moved = units.find((unit: { id: string }) => unit.id === childId)
  expect(moved, 'the child unit is still in the tree').toBeTruthy()

  // Nulls are omitted from the JSON (the envelope needs that for `field`), so an absent parent
  // arrives as a missing key, not as null.
  expect(moved.parentId ?? null).toBeNull()
  expect(units.some((unit: { id: string }) => unit.id === rootId)).toBe(true)
})

test('the positions list shows the holder count and the single-headcount mark', async ({ page, request }) => {
  const authorization = { Authorization: `Bearer ${await token(request)}` }
  const suffix = Math.random().toString(36).slice(2, 6).toUpperCase()

  const unit = await request.post('/api/v1/org-units', {
    headers: authorization,
    data: { code: `POS-${suffix}-U`, name: `Unidad ${suffix}` },
  })
  const unitId = (await unit.json()).id as string

  await request.post('/api/v1/positions', {
    headers: authorization,
    data: { code: `POS-${suffix}-1`, title: `Cargo único ${suffix}`, unitId, singleHeadcount: true },
  })
  const shared = await request.post('/api/v1/positions', {
    headers: authorization,
    data: { code: `POS-${suffix}-2`, title: `Cargo compartido ${suffix}`, unitId, singleHeadcount: false },
  })
  const sharedId = (await shared.json()).id as string

  await request.post('/api/v1/employees', {
    headers: authorization,
    data: {
      employeeNumber: `POS-${suffix}-E1`,
      fullName: 'Persona Uno',
      positionId: sharedId,
      hireDate: '2024-01-10',
    },
  })

  await signIn(page)
  await page.goto('/catalogos/organizacion')

  const unique = page.getByRole('row', { name: new RegExp(`Cargo único ${suffix}`) })
  await expect(unique).toContainText('Única')
  await expect(unique.locator('td').nth(3)).toHaveText('0')

  const sharedRow = page.getByRole('row', { name: new RegExp(`Cargo compartido ${suffix}`) })
  await expect(sharedRow).toContainText('Varias')
  await expect(sharedRow.locator('td').nth(3)).toHaveText('1')
})
