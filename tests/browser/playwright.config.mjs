import { defineConfig } from '@playwright/test';

const url = process.env.HOTEL_BROWSER_URL;
export default defineConfig({
  testDir: '.',
  testMatch: process.env.KEEPER_WORKLOAD_DB ? 'workload.mjs' : process.env.PropertyScope__ReservationsEnabled === 'true' ? 'scoped.spec.mjs' : '*.spec.mjs',
  testIgnore: process.env.PropertyScope__ReservationsEnabled === 'true' ? [] : ['scoped.spec.mjs'],
  workers: 1,
  // A replacement worker cannot reuse the in-memory MFA key of the seeded account.
  maxFailures: 1,
  timeout: 60_000,
  reporter: [['list'], ['html', { open: 'never' }], ['json', { outputFile: 'test-results/report.json' }]],
  use: {
    baseURL: url,
    screenshot: 'only-on-failure',
    launchOptions: { executablePath: process.env.HOTEL_BROWSER_CHROMIUM },
  },
  webServer: url ? {
    command: `dotnet run --no-build --no-launch-profile --urls "${url}"`,
    cwd: process.env.HOTEL_BROWSER_APP ?? '../../RazorPagesMovie',
    url: `${url}/css/site.css`,
    reuseExistingServer: false,
    timeout: 60_000,
  } : undefined,
});
