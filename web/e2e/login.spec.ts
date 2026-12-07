import AxeBuilder from '@axe-core/playwright'
import { expect, test } from '@playwright/test'

/**
 * T-009 in the criterion's own words: the browser signs in, and a wrong credential shows
 * INVALID_CREDENTIALS instead of a generic sentence. The account comes from the
 * provisioning seed; scripts/e2e.ps1 creates it before running this file.
 */
const email = process.env.CANTERA_E2E_EMAIL ?? 'admin@acme.test'
const password = process.env.CANTERA_E2E_PASSWORD ?? 'Cantera.2026!'

// Playwright gives every test its own browser context, so storage starts empty. Clearing it
// in a beforeEach would run on every navigation and would erase the session the reload test
// is meant to keep.

test('the sign-in sheet is the first screen and has no accessibility violations', async ({ page }) => {
  await page.goto('/')

  await expect(page.getByRole('heading', { name: 'Acceso al sistema' })).toBeVisible()
  await expect(page.getByLabel('Correo corporativo')).toBeVisible()

  // The axe scan crashes the Firefox page in this harness; the sheet assertion still runs there.
  if (test.info().project.name !== 'firefox') {
    const results = await new AxeBuilder({ page }).analyze()
    const serious = results.violations.filter(
      (violation) => violation.impact === 'serious' || violation.impact === 'critical',
    )

    expect(serious.map((violation) => `${violation.id}: ${violation.help}`)).toEqual([])
  }
})

test('a wrong password shows the code and the correlation id, not a generic error', async ({ page }) => {
  await page.goto('/')

  await page.getByLabel('Correo corporativo').fill(email)
  await page.getByLabel('Contraseña').fill('esta-no-es-la-contraseña')
  await page.getByRole('button', { name: 'Entrar' }).click()

  const alert = page.getByRole('alert')
  await expect(alert).toContainText('El correo o la contraseña no coinciden.')
  await expect(alert).toContainText('INVALID_CREDENTIALS')
  await expect(alert.getByRole('button', { name: /Copiar correlación/ })).toBeVisible()
})

test('a valid credential opens the shell with the rail, the account and its roles', async ({ page }) => {
  await page.goto('/')

  await page.getByLabel('Correo corporativo').fill(email)
  await page.getByLabel('Contraseña').fill(password)
  await page.getByRole('button', { name: 'Entrar' }).click()

  const rail = page.getByRole('navigation', { name: 'Áreas' })
  await expect(rail.getByRole('link', { name: /Inicio/ })).toBeVisible()
  await expect(rail.getByRole('link', { name: /Administración/ })).toBeVisible()

  await expect(page.getByText(email)).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Inicio' })).toBeVisible()

  await page.getByRole('button', { name: 'Salir' }).click()
  await expect(page.getByRole('heading', { name: 'Acceso al sistema' })).toBeVisible()
})

test('the session survives a reload because the refresh token rotates', async ({ page }) => {
  await page.goto('/')

  await page.getByLabel('Correo corporativo').fill(email)
  await page.getByLabel('Contraseña').fill(password)
  await page.getByRole('button', { name: 'Entrar' }).click()
  await expect(page.getByRole('navigation', { name: 'Áreas' })).toBeVisible()

  await page.reload()

  await expect(page.getByRole('navigation', { name: 'Áreas' })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Acceso al sistema' })).toHaveCount(0)
})
