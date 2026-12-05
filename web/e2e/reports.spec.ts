import { readFileSync } from 'node:fs'
import { expect, test, type Page } from '@playwright/test'

/**
 * T-112 and RPT-01 to RPT-07 in the browser: the seven tabs load with their definition, one date
 * range drives all of them, and the export writes the table that is on screen.
 */
const email = process.env.CANTERA_E2E_EMAIL ?? 'admin@acme.test'
const password = process.env.CANTERA_E2E_PASSWORD ?? 'Cantera.2026!'

const tabs = [
  { label: 'Embudo', definition: 'Postulaciones creadas en el rango' },
  { label: 'Tiempo de cobertura', definition: 'Días hábiles de la aprobación' },
  { label: 'Costo por contratación', definition: 'Costo de publicación' },
  { label: 'Fuentes', definition: 'Postulaciones creadas en el rango por canal' },
  { label: 'SLA', definition: 'Estancias que terminaron en el rango' },
  { label: 'Rechazos', definition: 'Rechazos del rango por motivo' },
  { label: 'Bajas', definition: 'Bajas del periodo por tipo' },
]

async function signIn(page: Page) {
  await page.goto('/')
  await page.getByLabel('Correo corporativo').fill(email)
  await page.getByLabel('Contraseña').fill(password)
  await page.getByRole('button', { name: 'Entrar' }).click()
  await expect(page.getByRole('navigation', { name: 'Áreas' })).toBeVisible()
}

test('the seven reports load with their definition and one export writes the visible table', async ({
  page,
}) => {
  await signIn(page)
  await page.getByRole('link', { name: 'Reportes' }).click()
  await expect(page.getByRole('heading', { name: 'Reportes' })).toBeVisible()

  for (const tab of tabs) {
    await page.getByRole('tab', { name: tab.label }).click()
    await expect(page.getByRole('heading', { level: 2, name: tab.label })).toBeVisible()
    await expect(page.getByText(tab.definition, { exact: false })).toBeVisible()
    await expect(page.getByRole('table').first()).toBeVisible()
  }

  // One range for every tab: January 2026, stated under the title.
  await page.getByLabel('Desde').fill('2026-01-01')
  await page.getByLabel('Hasta').fill('2026-01-31')
  await expect(page.getByText(/ene 2026/).first()).toBeVisible()

  await page.getByRole('tab', { name: 'Embudo' }).click()
  await expect(page.getByText('Postulaciones creadas en el rango', { exact: false })).toBeVisible()

  const [download] = await Promise.all([
    page.waitForEvent('download'),
    page.getByRole('button', { name: 'Exportar lo que se ve' }).click(),
  ])

  expect(download.suggestedFilename()).toBe('reporte-funnel.csv')

  const path = await download.path()
  expect(path).not.toBeNull()
  const text = readFileSync(path!, 'utf8')

  expect(text.replace(/^\uFEFF/, '')).toContain('Embudo')
  expect(text).toContain('Etapa,Postulaciones,Conversión')
})
