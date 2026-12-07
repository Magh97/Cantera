import { defineConfig, devices } from '@playwright/test'

/**
 * The browser suite runs against the built SPA served by `vite preview`, which proxies
 * /api to the API on its TLS port. scripts/e2e.ps1 starts the API; this file starts
 * the preview server and waits for it.
 *
 * CI: `dotnet test` never needs a browser. This suite runs in its own step, so a machine
 * without Chromium can still build and test the backend.
 */
export default defineConfig({
  testDir: './e2e',
  timeout: 60_000,
  // The proxy occasionally answers a request after the default five seconds under load; ten
  // keeps a slow login from failing a test that is otherwise correct.
  expect: { timeout: 10_000 },
  fullyParallel: false,
  // One worker: the specs share one API and one database, and cross-file parallelism made an
  // occasional response sit long enough for the browser to give up on it.
  workers: 1,
  retries: 1,
  reporter: [['list']],
  use: {
    baseURL: process.env.CANTERA_E2E_URL ?? 'http://localhost:4173',
    trace: 'retain-on-failure',
  },
  webServer: process.env.CANTERA_E2E_URL
    ? undefined
    : {
        command: 'npm run preview -- --port 4173 --strictPort',
        url: 'http://localhost:4173',
        reuseExistingServer: true,
        timeout: 60_000,
      },
  projects: [
    // Three engines as the plan declares. CI and the scripts run chromium by default
    // (`--project=chromium`) because downloading three browsers for every build is not
    // worth it; the other two are one flag away when a rendering bug needs them.
    { name: 'chromium', use: { ...devices['Desktop Chrome'] } },
    // The installed Google Chrome, for a check against the browser the client actually uses:
    // `npx playwright test --project=chrome`.
    { name: 'chrome', use: { ...devices['Desktop Chrome'], channel: 'chrome' } },
    { name: 'firefox', use: { ...devices['Desktop Firefox'] } },
    { name: 'webkit', use: { ...devices['Desktop Safari'] } },
  ],
})
