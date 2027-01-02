import { mkdirSync, readFileSync, writeFileSync } from 'node:fs'

// Pin each checkpoint to a reviewed statement. Changes to the upstream fixture
// must be reviewed before enabling captures at a new location.
const source = new URL('../../../tests/browser/scoped.spec.mjs', import.meta.url)
const lines = readFileSync(source, 'utf8').split(/\r?\n/)
const target = new URL('../../results/scoped/', import.meta.url)
const checkpoints = [
  [115, 'First hotel', 'dashboard'],
  [176, 'HIDDEN-202', 'availability', "route === '/Availability'"],
  [176, 'HIDDEN-202', 'calendar', "route === '/Calender/CalenderView'"],
  [191, 'fillReservation', 'quick'],
  [204, 'USD 9.50', 'external'],
  [245, 'Record advance', 'billing'],
  [292, 'approveRoom.first()', 'care'],
  [431, 'Balance due 0.00', 'collection'],
  [472, 'Private receipt note', 'checkout', null, 'checkoutPage'],
  [564, '/Accommodation/Types', 'rooms'],
  [783, '/RatePlans', 'pricing'],
  [968, 'USD 1050.00', 'suggestions'],
  [970, '#lines fieldset', 'builder'],
  [1093, 'COURT', 'occupancy'],
  [1257, '1 of 2 picked up', 'group'],
  [1339, '/Finance', 'finance'],
  [1342, '.rp-bars', 'reports'],
  [1624, '/Expenses', 'expenses'],
  [1667, '123.45', 'stock'],
  [1738, '#results table', 'analytics', "view === 'overview'"],
  [1765, '.staff-box', 'permissions', "name === 'Roles'"],
  [1770, 'Booking requests', 'requests'],
  [1826, 'tab=website', 'website'],
  [2003, '/PropertySettings', 'settings'],
]
const hooks = new Map()
for (const [line, marker, name, when, tab = 'page'] of checkpoints) {
  if (!lines[line - 1]?.includes(marker)) throw new Error('Review scoped fixture checkpoint for ' + name)
  const call =
    (when ? 'if (' + when + ') ' : '') + 'await capture(' + tab + ', ' + JSON.stringify(name) + ');'
  hooks.set(line, (hooks.get(line) || '') + '\n' + call)
}
const spec = lines
  .map((line, i) => line + (hooks.get(i + 1) || ''))
  .join('\n')
  // Resolve the browser project's helpers and Playwright version, even when
  // marketing has a different version installed.
  .replaceAll("from './", "from '../../../tests/browser/")
  .replace("from '@playwright/test'", "from '../../../tests/browser/node_modules/@playwright/test/index.mjs'")
  .replace("new URL('./enable-owner.ps1'", "new URL('../../../tests/browser/enable-owner.ps1'")
mkdirSync(target, { recursive: true })
writeFileSync(
  new URL('marketing.spec.mjs', target),
  "import { capture } from '../../tests/windows/capture.mjs'\n" + spec,
)
console.log(checkpoints.length, 'review checkpoints prepared. No browser or database started.')
