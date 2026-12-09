#!/usr/bin/env node
/**
 * NFR-1.7: the org chart renders in <= 800 ms in each of its three modes with 500 positions
 * and 400 holders. This measures the client render, after the endpoint has answered: the
 * chart loads once and the three tabs are ways of reading the same data (ORG-15).
 *
 *   cd web && npm run build && npm run preview      # or the running dev server
 *   node perf/chart.mjs
 *
 * The Playwright dependency lives in web/node_modules; createRequire resolves it from there
 * so the script does not need a second node_modules at the repository root.
 */
import { createRequire } from 'node:module';

const require = createRequire(new URL('../web/package.json', import.meta.url));
const { chromium } = require('@playwright/test');

const base = process.env.PERF_URL || 'http://perf.localhost:5173';
const email = process.env.PERF_EMAIL || 'perf1@perf.test';
const password = process.env.PERF_PASSWORD || 'Cantera.2026!';
const runs = Number(process.env.RUNS || 20);
const targetMs = 800;

const modes = [
  { name: 'tabla', tab: 'Tabla', selector: 'table.table' },
  { name: 'arbol', tab: 'Árbol', selector: 'ul.tree' },
  { name: 'grafo', tab: 'Grafo', selector: 'svg.chart__canvas' },
];

function percentile(values, p) {
  if (values.length === 0) {
    return 0;
  }

  const sorted = [...values].sort((left, right) => left - right);
  const index = Math.ceil((p / 100) * sorted.length) - 1;
  return sorted[Math.max(index, 0)];
}

const browser = await chromium.launch();
const page = await browser.newPage({
  viewport: { width: 1440, height: 900 },
  // The WSL/Linux measurement uses the development certificate, issued for localhost.
  ignoreHTTPSErrors: true,
});
const samples = Object.fromEntries(modes.map((mode) => [mode.name, []]));

page.on('pageerror', (error) => console.error(`pageerror: ${error.message}`));

try {
  // The sign-in sheet is the index route while there is no session. Sign in there and reach
  // the chart by an in-app link: a full reload rotates the refresh token twice in StrictMode
  // and the second call signs the tab out.
  await page.goto(`${base}/`, { waitUntil: 'domcontentloaded' });
  await page.fill('input[type="email"]', email);
  await page.fill('input[type="password"]', password);
  await page
    .locator('form')
    .filter({ has: page.locator('input[type="email"]') })
    .locator('button[type="submit"]')
    .click();

  const catalogs = page.locator('a[href="/catalogos"]').first();
  await catalogs.waitFor({ state: 'visible', timeout: 30_000 });
  await catalogs.click();

  const chartLink = page.locator('a[href="/catalogos/organigrama"]').first();
  await chartLink.waitFor({ state: 'visible', timeout: 30_000 });

  const loadStart = Date.now();
  await chartLink.click();
  await page
    .waitForFunction(
      () => {
        const count = document.querySelector('[data-testid="position-count"]');
        return count && count.textContent && count.textContent.includes('500');
      },
      { timeout: 30_000 },
    )
    .catch(async (error) => {
      console.log(`url: ${page.url()}`);
      console.log(`body: ${(await page.locator('body').innerText()).slice(0, 600)}`);
      throw error;
    });
  console.log(`chart loaded with 500 positions in ${Date.now() - loadStart} ms (not part of the target)`);

  for (let round = 0; round < runs; round += 1) {
    for (const mode of modes) {
      const start = Date.now();
      await page.getByRole('tab', { name: mode.tab, exact: true }).click();
      await page.waitForSelector(mode.selector, { state: 'visible', timeout: 30_000 });
      samples[mode.name].push(Date.now() - start);
    }
  }
} finally {
  await browser.close();
}

let failed = false;
const summary = {};

for (const mode of modes) {
  const values = samples[mode.name];
  const p95 = percentile(values, 95);
  summary[mode.name] = {
    runs: values.length,
    medianMs: percentile(values, 50),
    p95Ms: p95,
    maxMs: Math.max(...values),
    targetMs,
    pass: p95 <= targetMs,
  };

  if (p95 > targetMs) {
    failed = true;
  }
}

console.log(JSON.stringify({ url: base, host: new URL(base).hostname, modes: summary }, null, 2));

process.exit(failed ? 1 : 0);
