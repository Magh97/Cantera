import { expect, test } from '@playwright/test'

/**
 * V2-030. The editor drives the real API: the administrator opens Salud, creates a draft, adds a
 * question and publishes it. The published row and the read-only state are what the screen shows.
 */
const adminEmail = process.env.CANTERA_E2E_EMAIL ?? 'admin@acme.test'
const adminPassword = process.env.CANTERA_E2E_PASSWORD ?? 'Cantera.2026!'

test('the administrator creates and publishes a health questionnaire', async ({ page }) => {
  await page.goto('/')
  await page.getByLabel('Correo corporativo').fill(adminEmail)
  await page.getByLabel('Contraseña').fill(adminPassword)
  await page.getByRole('button', { name: 'Entrar' }).click()
  await expect(page.getByRole('navigation', { name: 'Áreas' })).toBeVisible()

  await page.getByRole('link', { name: /Salud/ }).click()
  await expect(page.getByRole('heading', { name: 'Cuestionario de salud' })).toBeVisible()

  await page.getByRole('button', { name: 'Nueva versión' }).click()
  await expect(page.getByText('Borrador').first()).toBeVisible()

  await page.getByLabel('Pregunta nueva').fill('¿Tienes alguna alergia?')
  await page.getByLabel('Tipo').selectOption('single_choice')
  await page.getByRole('button', { name: 'Agregar pregunta' }).click()

  await expect(page.getByText('¿Tienes alguna alergia?').first()).toBeVisible()

  await page.getByRole('button', { name: 'Publicar' }).click()

  await expect(page.getByText('Publicada').first()).toBeVisible()
  await expect(page.getByRole('button', { name: 'Nueva versión' })).toBeVisible()
})
