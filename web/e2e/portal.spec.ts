import { expect, test } from '@playwright/test'

/**
 * V2-022. The portal is a public surface: it asks for the identifier in the link and the CURP,
 * answers the same way for an invalid pair and never shows the internal rail. Opening the record
 * without a token returns to the access sheet.
 */
test('the portal asks for the access and the CURP and refuses an invalid pair uniformly', async ({ page }) => {
  const accessId = '00000000-0000-0000-0000-000000000000'

  await page.goto(`/portal#acceso=${accessId}`)

  await expect(page.getByRole('heading', { name: 'Acceso al portal' })).toBeVisible()
  await expect(page.getByLabel('Identificador de acceso')).toHaveValue(accessId)
  await expect(page).not.toHaveURL(/acceso=/)
  await expect(page.getByRole('navigation', { name: 'Áreas' })).toHaveCount(0)

  await page.getByLabel('CURP').fill('GALM900515HDFRZSA1')
  await page.getByRole('button', { name: 'Entrar al portal' }).click()

  await expect(page.getByText('El identificador de acceso o la CURP no coinciden.')).toBeVisible()
  await expect(page.getByText('UNAUTHORIZED')).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Acceso al portal' })).toBeVisible()
})

test('the expedition without a token returns to the access sheet', async ({ page }) => {
  await page.goto('/portal/expediente')

  await expect(page.getByRole('heading', { name: 'Acceso al portal' })).toBeVisible()
  await expect(page.getByRole('navigation', { name: 'Áreas' })).toHaveCount(0)
})

test('a legacy query link still prefills the access sheet and is stripped from the bar', async ({ page }) => {
  const accessId = '11111111-1111-1111-1111-111111111111'

  await page.goto(`/portal?acceso=${accessId}`)

  await expect(page.getByRole('heading', { name: 'Acceso al portal' })).toBeVisible()
  await expect(page.getByLabel('Identificador de acceso')).toHaveValue(accessId)
  await expect(page).not.toHaveURL(/acceso=/)
})
