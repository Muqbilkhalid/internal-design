import { defineConfig, devices } from '@playwright/test';

// Browser checks for B1 (docs/testing/playwright-howto.md).
//   PW_BASE_URL  web origin (default dev web http://localhost:5180; staging http://localhost:5301)
//   PW_API_URL   API origin used by the seeding helpers (default http://localhost:5189; staging http://localhost:5300)
//   PW_ADMIN_EMAIL / PW_ADMIN_PASSWORD  the seeded admin (password only from the environment, never in a file)
const baseURL = process.env.PW_BASE_URL ?? 'http://localhost:5180';

export default defineConfig({
  testDir: './e2e',
  testMatch: '**/*.spec.ts',
  outputDir: './test-results',
  reporter: [['list'], ['html', { outputFolder: 'playwright-report', open: 'never' }]],
  // One worker: the admin MFA codes and the dev outbox are shared, parallel sign-ins would read each other's codes.
  workers: 1,
  fullyParallel: false,
  retries: 0,
  timeout: 60_000,
  expect: { timeout: 10_000 },
  use: {
    baseURL,
    headless: true,
    screenshot: 'only-on-failure',
    trace: 'retain-on-failure',
    video: 'off',
    actionTimeout: 15_000,
    navigationTimeout: 20_000,
  },
  projects: [
    // Arabic: right-to-left; every case asserts <html dir="rtl" lang="ar">.
    { name: 'ar', use: { ...devices['Desktop Chrome'], locale: 'ar-SA', viewport: { width: 1366, height: 800 } } },
    // English: left-to-right.
    { name: 'en', use: { ...devices['Desktop Chrome'], locale: 'en-US', viewport: { width: 1366, height: 800 } } },
  ],
});
