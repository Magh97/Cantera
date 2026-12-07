import AxeBuilder from '@axe-core/playwright'
import { expect, test } from '@playwright/test'

/**
 * V2-133. axe over the new screens: the time dashboard, the placements board and the client inbox.
 * A serious or critical finding fails the case; Firefox skips the scan because axe crashes its page
 * in this harness, and the other three engines keep the check.
 */
const screens = [
  { path: '/tiempos', heading: 'Tiempos del equipo' },
  { path: '/colocaciones', heading: 'Colocaciones' },
  { path: '/clientes', heading: 'Envíos recibidos' },
]

test('the new screens have no serious accessibility violations', async ({ page }) => {
  await page.goto('/')
  await page.getByLabel('Correo corporativo').fill(process.env.CANTERA_E2E_EMAIL ?? 'admin@acme.test')
  await page.getByLabel('Contraseña').fill(process.env.CANTERA_E2E_PASSWORD ?? 'Cantera.2026!')
  await page.getByRole('button', { name: 'Entrar' }).click()
  await expect(page.getByRole('navigation', { name: 'Áreas' })).toBeVisible()

  for (const screen of screens) {
    await page.goto(screen.path)
    await expect(page.getByRole('heading', { name: screen.heading, level: 1 })).toBeVisible()

    if (test.info().project.name === 'firefox') {
      continue
    }

    const results = await new AxeBuilder({ page }).analyze()
    const serious = results.violations.filter(
      (violation) => violation.impact === 'serious' || violation.impact === 'critical',
    )

    expect(
      serious.map((violation) => `${screen.path} ${violation.id}: ${violation.help}`),
    ).toEqual([])
  }
})
