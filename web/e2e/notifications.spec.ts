import { expect, test } from '@playwright/test'

/**
 * V2-089. The centre in the browser: the signed-in account opens its inbox, marks everything read,
 * and RH reads the event catalogue with the channels each event uses.
 */
test('the centre opens the inbox and the event catalogue', async ({ page }) => {
  await page.goto('/')
  await page.getByLabel('Correo corporativo').fill(process.env.CANTERA_E2E_EMAIL ?? 'admin@acme.test')
  await page.getByLabel('Contraseña').fill(process.env.CANTERA_E2E_PASSWORD ?? 'Cantera.2026!')
  await page.getByRole('button', { name: 'Entrar' }).click()
  await expect(page.getByRole('navigation', { name: 'Áreas' })).toBeVisible()

  await page.getByRole('link', { name: /Notificaciones/ }).click()
  await expect(page.getByRole('heading', { name: 'Notificaciones' })).toBeVisible()
  await expect(page.getByRole('heading', { name: /Bandeja/ })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Catálogo de eventos' })).toBeVisible()

  await page.getByRole('button', { name: 'Marcar todo como leído' }).click()
  await expect(page.getByText(/sin leer/)).toHaveCount(0)
})
