import { expect, test } from '@playwright/test'

/**
 * The ESP / EN selector. The surface opens in Spanish by default; choosing EN stores the choice
 * and reloads the page in English, and choosing ESP brings Spanish back. The reload is the point:
 * every screen re-renders in one language, never a half-translated mix.
 */
test('the language selector switches the interface between Spanish and English', async ({ page }) => {
  await page.goto('/')

  await expect(page.getByRole('heading', { name: 'Acceso al sistema' })).toBeVisible()

  await page.getByLabel('Idioma').selectOption('en')

  await expect(page.getByRole('heading', { name: 'System sign-in' })).toBeVisible()
  await expect(page.getByRole('button', { name: 'Sign in' })).toBeVisible()
  await expect(page.getByLabel('Company email')).toBeVisible()

  await page.getByLabel('Language').selectOption('es')

  await expect(page.getByRole('heading', { name: 'Acceso al sistema' })).toBeVisible()
  await expect(page.getByRole('button', { name: 'Entrar' })).toBeVisible()
})
