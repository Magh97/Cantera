import { expect, test } from '@playwright/test'

/**
 * V2-108. The time dashboard in the browser: the team role opens Tiempos, sees the four tables and
 * the period, and the filters for organization and recruiter are offered.
 */
test('the time dashboard opens with its tables and filters', async ({ page }) => {
  await page.goto('/')
  await page.getByLabel('Correo corporativo').fill(process.env.CANTERA_E2E_EMAIL ?? 'admin@acme.test')
  await page.getByLabel('Contraseña').fill(process.env.CANTERA_E2E_PASSWORD ?? 'Cantera.2026!')
  await page.getByRole('button', { name: 'Entrar' }).click()
  await expect(page.getByRole('navigation', { name: 'Áreas' })).toBeVisible()

  await page.getByRole('link', { name: 'Tiempos' }).click()
  await expect(page.getByRole('heading', { name: 'Tiempos del equipo' })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Aging por etapa' })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Duración y SLA por etapa' })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'SLA por reclutador' })).toBeVisible()
  await expect(page.getByRole('combobox', { name: 'Organización' })).toBeVisible()
  await expect(page.getByRole('combobox', { name: 'Reclutador' })).toBeVisible()
})
