import { readFileSync } from 'node:fs'
import { expect, test, type Page } from '@playwright/test'

/**
 * T-123 and TEN-05/SYS-07. The install starts unlicensed, the screen activates a signed file and
 * shows its seats and exact expiry, and an altered copy is refused without replacing the licence in
 * use. The file survives a reload because activation wrote it to the configured path.
 */
const email = process.env.CANTERA_E2E_EMAIL ?? 'admin@acme.test'
const password = process.env.CANTERA_E2E_PASSWORD ?? 'Cantera.2026!'

const valid = readFileSync('e2e/fixtures/license.dev.json', 'utf8')
const tampered = readFileSync('e2e/fixtures/license.tampered.dev.json', 'utf8')

async function signIn(page: Page) {
  await page.goto('/')
  await page.getByLabel('Correo corporativo').fill(email)
  await page.getByLabel('Contraseña').fill(password)
  await page.getByRole('button', { name: 'Entrar' }).click()
  await expect(page.getByRole('navigation', { name: 'Áreas' })).toBeVisible()
}

test('the licence screen activates a signed file and refuses an altered one', async ({ page }) => {
  await signIn(page)
  await page.getByRole('link', { name: 'Administración' }).click()
  await page.getByRole('link', { name: 'Licencia' }).click()
  await expect(page.getByRole('heading', { name: 'Licencia', level: 1 })).toBeVisible()
  await expect(page.getByText('Sin licencia', { exact: true })).toBeVisible()

  await page.getByLabel('Archivo de licencia').setInputFiles({
    name: 'license.dev.json',
    mimeType: 'application/json',
    buffer: Buffer.from(valid),
  })
  await page.getByRole('button', { name: 'Activar la licencia' }).click()

  await expect(page.getByText(/Licencia activada con 25 asientos/)).toBeVisible()
  await expect(page.getByText('Válida', { exact: true })).toBeVisible()
  await expect(page.locator('.facts')).toContainText('31 dic 2031')

  // An altered file keeps its old signature: the API refuses it and the stored licence stays.
  await page.getByLabel('Archivo de licencia').setInputFiles({
    name: 'license.tampered.dev.json',
    mimeType: 'application/json',
    buffer: Buffer.from(tampered),
  })
  await page.getByRole('button', { name: 'Activar la licencia' }).click()

  await expect(page.getByRole('alert')).toContainText('LICENSE_INVALID')
  await expect(page.getByText('Válida', { exact: true })).toBeVisible()

  await page.reload()
  await expect(page.getByRole('heading', { name: 'Licencia', level: 1 })).toBeVisible()
  await expect(page.getByText('Válida', { exact: true })).toBeVisible()
  await expect(page.locator('.facts')).toContainText('25')
})
