import original from '../../../tests/browser/playwright.config.mjs'
import { fileURLToPath } from 'node:url'
import { requireFixture } from './capture.mjs'

// Only the repository's scoped LocalDB runner may supply the browser host.
const listing = process.argv.includes('--list')
if (!listing) requireFixture()
export default {
  ...original,
  testDir: fileURLToPath(new URL('../../results/scoped/', import.meta.url)),
  testMatch: 'marketing.spec.mjs',
  webServer: listing ? undefined : original.webServer,
  outputDir: fileURLToPath(new URL('../../results/browser-output/', import.meta.url)),
  reporter: 'list',
  use: { ...original.use, screenshot: 'off', trace: 'off', video: 'off' },
}
