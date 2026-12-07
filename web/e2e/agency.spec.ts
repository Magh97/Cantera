import { expect, test } from '@playwright/test'

/**
 * V2-130. The agency screens in the browser: the placement board opens for the agency, and the
 * client inbox is reachable with its own title. The submission flow itself is proven by the API.
 */
test('the agency screens open with their tables', async ({ page }) => {
  await page.goto('/')
  await page.getByLabel('Correo corporativo').fill(process.env.CANTERA_E2E_EMAIL ?? 'admin@acme.test')
  await page.getByLabel('Contraseña').fill(process.env.CANTERA_E2E_PASSWORD ?? 'Cantera.2026!')
  await page.getByRole('button', { name: 'Entrar' }).click()
  await expect(page.getByRole('navigation', { name: 'Áreas' })).toBeVisible()

  await page.getByRole('link', { name: 'Colocaciones' }).click()
  await expect(page.getByRole('heading', { name: 'Colocaciones' })).toBeVisible()
  await expect(page.getByText('Honorarios pendientes')).toBeVisible()

  await page.goto('/clientes')
  await expect(page.getByRole('heading', { name: 'Envíos recibidos' })).toBeVisible()
})
