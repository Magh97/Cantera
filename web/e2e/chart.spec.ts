import AxeBuilder from '@axe-core/playwright'
import { expect, test, type APIRequestContext, type Page } from '@playwright/test'

/**
 * T-046's criterion: switching mode keeps the selected unit and the three views show the same
 * number of positions. The count is asserted against the header, which comes from the same
 * response the three modes draw.
 *
 * T-047's criterion: selecting a unit shows only its descendants, and the highlighted chain is the
 * one the endpoint describes. The chain assertion walks `parentPositionId` in the response and
 * compares that walk, title by title and in order, with what the ficha shows.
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

async function unit(
  request: APIRequestContext,
  authorization: { Authorization: string },
  data: { code: string; name: string; parentId?: string },
): Promise<string> {
  const response = await request.post('/api/v1/org-units', { headers: authorization, data })
  expect(response.ok()).toBeTruthy()

  return (await response.json()).id as string
}

async function position(
  request: APIRequestContext,
  authorization: { Authorization: string },
  data: { code: string; title: string; unitId: string; parentPositionId?: string },
): Promise<string> {
  const response = await request.post('/api/v1/positions', {
    headers: authorization,
    data: { ...data, singleHeadcount: false },
  })
  expect(response.ok()).toBeTruthy()

  return (await response.json()).id as string
}

async function seed(request: APIRequestContext, authorization: { Authorization: string }) {
  const suffix = Math.random().toString(36).slice(2, 6).toUpperCase()

  const root = await unit(request, authorization, { code: `CH-${suffix}-1`, name: `Matriz ${suffix}` })
  const child = await unit(request, authorization, {
    code: `CH-${suffix}-2`,
    name: `Operaciones ${suffix}`,
    parentId: root,
  })
  const grandchild = await unit(request, authorization, {
    code: `CH-${suffix}-3`,
    name: `Turno ${suffix}`,
    parentId: child,
  })

  await position(request, authorization, {
    code: `CH-${suffix}-P1`,
    title: `Cargo ${suffix} 1`,
    unitId: root,
  })
  await position(request, authorization, {
    code: `CH-${suffix}-P2`,
    title: `Cargo ${suffix} 2`,
    unitId: child,
  })
  await position(request, authorization, {
    code: `CH-${suffix}-P3`,
    title: `Cargo ${suffix} 3`,
    unitId: grandchild,
  })

  return { root, child, grandchild, suffix }
}

/** A line of three positions across three units, each one reporting to the previous. */
async function seedLine(request: APIRequestContext, authorization: { Authorization: string }) {
  const suffix = Math.random().toString(36).slice(2, 6).toUpperCase()

  const root = await unit(request, authorization, { code: `LN-${suffix}-1`, name: `Matriz ${suffix}` })
  const child = await unit(request, authorization, {
    code: `LN-${suffix}-2`,
    name: `Operaciones ${suffix}`,
    parentId: root,
  })
  const grandchild = await unit(request, authorization, {
    code: `LN-${suffix}-3`,
    name: `Turno ${suffix}`,
    parentId: child,
  })

  const head = await position(request, authorization, {
    code: `LN-${suffix}-P1`,
    title: `Dirección ${suffix}`,
    unitId: root,
  })
  const middle = await position(request, authorization, {
    code: `LN-${suffix}-P2`,
    title: `Jefatura ${suffix}`,
    unitId: child,
    parentPositionId: head,
  })
  const tail = await position(request, authorization, {
    code: `LN-${suffix}-P3`,
    title: `Supervisión ${suffix}`,
    unitId: grandchild,
    parentPositionId: middle,
  })
  await position(request, authorization, {
    code: `LN-${suffix}-P4`,
    title: `Enlace ${suffix}`,
    unitId: child,
  })

  return { root, child, grandchild, tail, suffix }
}

test('the three modes show the same count and keep the selected unit', async ({ page, request }) => {
  const authorization = { Authorization: `Bearer ${await token(request)}` }
  const { root, suffix } = await seed(request, authorization)

  await signIn(page)
  await page.getByRole('link', { name: 'Catálogos' }).click()
  await page.getByRole('link', { name: 'Organigrama' }).click()

  await page.getByLabel('Alcance').selectOption(root)

  // Three positions in the scope: one in the root, two under its child and grandchild.
  await expect(page.getByTestId('position-count')).toHaveText('3 posiciones en el alcance')
  await expect(page.getByRole('row', { name: new RegExp(`Cargo ${suffix} 1`) })).toBeVisible()

  await page.getByRole('tab', { name: 'Árbol' }).click()
  await expect(page.getByTestId('position-count')).toHaveText('3 posiciones en el alcance')
  await expect(page.locator('.tree').getByText(`Operaciones ${suffix}`)).toBeVisible()
  await expect(page.getByLabel('Alcance')).toHaveValue(root)

  await page.getByRole('tab', { name: 'Grafo' }).click()
  await expect(page.getByTestId('position-count')).toHaveText('3 posiciones en el alcance')
  await expect(page.getByRole('group', { name: /Grafo del organigrama/ })).toBeVisible()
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

test('selecting a position highlights the chain the endpoint describes and lists its reports', async ({
  page,
  request,
}) => {
  const authorization = { Authorization: `Bearer ${await token(request)}` }
  const { root, tail, suffix } = await seedLine(request, authorization)

  await signIn(page)
  await page.goto('/catalogos/organigrama')
  await page.getByLabel('Alcance').selectOption(root)
  await expect(page.getByTestId('position-count')).toHaveText('4 posiciones en el alcance')

  await page.getByRole('button', { name: `Supervisión ${suffix}` }).click()

  // The chain is walked over the response, not retyped in the test: same identifiers, same order.
  const response = await request.get(`/api/v1/org-chart?unitId=${root}`, { headers: authorization })
  expect(response.ok()).toBeTruthy()
  const chart = await response.json()

  const positions: { id: string; title: string; parentPositionId?: string }[] = []
  const walk = (nodes: typeof chart.roots) => {
    for (const node of nodes) {
      positions.push(...node.positions)
      walk(node.children)
    }
  }
  walk(chart.roots)

  const byId = new Map(positions.map((candidate) => [candidate.id, candidate]))
  const expected: string[] = []
  let cursor = byId.get(tail)
  while (cursor) {
    expected.unshift(cursor.title)
    const parentId = cursor.parentPositionId ?? null
    cursor = parentId ? byId.get(parentId) : undefined
  }

  expect(expected).toEqual([`Dirección ${suffix}`, `Jefatura ${suffix}`, `Supervisión ${suffix}`])
  await expect(page.getByTestId('chain').locator('li')).toHaveText(expected)

  // The deepest position reports to nobody: an empty list, not a blank panel.
  await expect(page.getByTestId('reports')).toHaveCount(0)
  await expect(page.getByText('Ninguno.')).toBeVisible()

  // One step up the same line: the chain shortens and the position just left appears as a report.
  await page.getByRole('button', { name: `Jefatura ${suffix}` }).click()
  await expect(page.getByTestId('chain').locator('li')).toHaveText([`Dirección ${suffix}`, `Jefatura ${suffix}`])
  await expect(page.getByTestId('reports').locator('li')).toHaveText([`Supervisión ${suffix}`])

  // Clearing the selection returns to the root state, and the hint says how to start again.
  await page.getByRole('button', { name: 'Quitar selección' }).click()
  await expect(page.getByTestId('chain')).toHaveCount(0)
  await expect(page.getByText(/Elige un cargo en cualquiera de los tres modos/)).toBeVisible()
})

test('clicking a unit scopes the chart to its descendants, with the keyboard alone', async ({ page, request }) => {
  const authorization = { Authorization: `Bearer ${await token(request)}` }
  const { root, child, suffix } = await seedLine(request, authorization)

  await signIn(page)
  await page.goto('/catalogos/organigrama')
  await page.getByLabel('Alcance').selectOption(root)
  await expect(page.getByTestId('position-count')).toHaveText('4 posiciones en el alcance')

  await page.getByRole('tab', { name: 'Árbol' }).click()

  // Nothing outside the unit survives the scope: the head's position is gone, the rest remain.
  await page.getByRole('button', { name: `Operaciones ${suffix}` }).focus()
  await page.keyboard.press('Enter')

  await expect(page.getByLabel('Alcance')).toHaveValue(child)
  await expect(page.getByTestId('position-count')).toHaveText('3 posiciones en el alcance')
  await expect(page.getByRole('button', { name: `Dirección ${suffix}` })).toHaveCount(0)
  await expect(page.getByRole('button', { name: `Jefatura ${suffix}` })).toBeVisible()
  await expect(page.getByRole('button', { name: `Supervisión ${suffix}` })).toBeVisible()

  // The scope is a real scope: the input reports it, so a reload or a link can reproduce it.
  await expect(page.getByLabel('Alcance')).toHaveValue(child)
  await expect(page.locator('.tree').getByText(`Turno ${suffix}`)).toBeVisible()
})

test('the graph opens with the scope and each click reveals exactly one level', async ({ page, request }) => {
  const authorization = { Authorization: `Bearer ${await token(request)}` }
  const { root, suffix } = await seedLine(request, authorization)

  await signIn(page)
  await page.goto('/catalogos/organigrama')
  await page.getByLabel('Alcance').selectOption(root)
  await page.getByRole('tab', { name: 'Grafo' }).click()

  // Nothing is open: one node, and the number says how much is behind it.
  await expect(page.locator('.chart__node')).toHaveCount(1)
  await expect(page.locator('.chart__hidden')).toHaveText('+2')
  await expect(page.getByRole('button', { name: new RegExp(`Turno ${suffix}`) })).toHaveCount(0)

  // One click, one level: the child appears, the grandchild does not, and the child carries its own count.
  await page.getByRole('button', { name: new RegExp(`^Matriz ${suffix}`) }).click()
  await expect(page.locator('.chart__node')).toHaveCount(2)
  await expect(page.locator('.chart__hidden')).toHaveText('+1')
  await expect(page.getByRole('button', { name: new RegExp(`Turno ${suffix}`) })).toHaveCount(0)

  await page.getByRole('button', { name: new RegExp(`^Operaciones ${suffix}`) }).click()
  await expect(page.locator('.chart__node')).toHaveCount(3)
  await expect(page.locator('.chart__hidden')).toHaveCount(0)

  // Closing forgets the branch. Reopening shows its child and not the level that had been open,
  // which is the difference between a click revealing one level and a click restoring a session.
  await page.getByRole('button', { name: new RegExp(`^Matriz ${suffix}`) }).click()
  await expect(page.locator('.chart__node')).toHaveCount(1)
  await expect(page.locator('.chart__hidden')).toHaveText('+2')

  await page.getByRole('button', { name: new RegExp(`^Matriz ${suffix}`) }).click()
  await expect(page.locator('.chart__node')).toHaveCount(2)
  await expect(page.locator('.chart__hidden')).toHaveText('+1')
})

test('the expanded set survives a mode switch', async ({ page, request }) => {
  const authorization = { Authorization: `Bearer ${await token(request)}` }
  const { root } = await seedLine(request, authorization)

  await signIn(page)
  await page.goto('/catalogos/organigrama')
  await page.getByLabel('Alcance').selectOption(root)
  await page.getByRole('tab', { name: 'Grafo' }).click()
  await page.locator('.chart__node').first().click()
  await expect(page.locator('.chart__node')).toHaveCount(2)

  await page.getByRole('tab', { name: 'Tabla' }).click()
  await page.getByRole('tab', { name: 'Árbol' }).click()
  await page.getByRole('tab', { name: 'Grafo' }).click()

  // The mode changed twice and the graph came back as it was left: same two nodes, same hidden count.
  await expect(page.locator('.chart__node')).toHaveCount(2)
  await expect(page.locator('.chart__hidden')).toHaveText('+1')
  await expect(page.getByTestId('position-count')).toHaveText('4 posiciones en el alcance')
})

test('the graph answers the keyboard and passes an accessibility scan', async ({ page, request }) => {
  const authorization = { Authorization: `Bearer ${await token(request)}` }
  const { root, suffix } = await seedLine(request, authorization)

  await signIn(page)
  await page.goto('/catalogos/organigrama')
  await page.getByLabel('Alcance').selectOption(root)
  await page.getByRole('tab', { name: 'Grafo' }).click()
  await expect(page.getByRole('group', { name: /Grafo del organigrama/ })).toBeVisible()

  // Tab out of the mode strip lands on the first node, then on that node's position link.
  await page.getByRole('tab', { name: 'Grafo' }).focus()
  await page.keyboard.press('Tab')
  expect(await page.evaluate(() => document.activeElement?.getAttribute('aria-label'))).toContain(`Matriz ${suffix}`)

  await page.keyboard.press('Tab')
  await page.keyboard.press('Enter')

  await expect(page.getByTestId('chain').locator('li')).toHaveText([`Dirección ${suffix}`])
  await expect(page.getByTestId('reports').locator('li')).toHaveText([`Jefatura ${suffix}`])

  // The scan runs over the graph with one branch open, where the badge and the open fill live.
  await page.getByRole('button', { name: new RegExp(`^Matriz ${suffix}`) }).click()
  await expect(page.locator('.chart__node')).toHaveCount(2)

  const results = await new AxeBuilder({ page }).analyze()
  const serious = results.violations.filter(
    (violation) => violation.impact === 'serious' || violation.impact === 'critical',
  )

  expect(serious.map((violation) => `${violation.id}: ${violation.help}`)).toEqual([])
})
