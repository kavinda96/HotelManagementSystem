# Phase 2 Playwright smoke tests

Run this suite on Windows with Node.js 22 or newer, the .NET 10 SDK selected by the repository’s `global.json`, and SQL Server Express LocalDB with the `MSSQLLocalDB` instance. The browser uses the application's existing frontend dependencies, including jQuery and SweetAlert from their configured CDNs.

From the repository root in PowerShell:

```powershell
cd tests/browser
npm.cmd ci
npx.cmd playwright install chromium
npm.cmd test
```

The runner starts the LocalDB instance, builds a temporary application copy, migrates a unique `HotelBrowserSmoke_*` database and seeds synthetic data using the application's Development setup. It generates temporary credentials, starts its own app on a random loopback port and disables email and exchange-rate integrations. The existing app and development database can stay open. The runner attempts cleanup of its own disposable database and application copy after the test process exits. If cleanup fails, it prints the disposable database name. Stop a run by letting Playwright exit where possible so cleanup can finish.

The tests verify administrator login, same-room overlapping reservations, cancellation, nightly availability and calendar boundaries, check-in, checkout and replay, invoice finalization and the stored total, and staff access restrictions. The checkout replay uses the same authenticated browser session and antiforgery token.

Open the Playwright HTML report with:

```powershell
npx.cmd playwright show-report
```

The HTML report shows individual steps, failures and screenshots. The JSON report is at `test-results/report.json`. Screenshots are saved under `test-results` on failure. Run `npm.cmd test -- --headed` to watch the browser or `npm.cmd run list` to list test cases without a database.

The default command also runs a second suite on a generated `HotelPhase05Tenancy_*` database. It signs in through Identity, checks room isolation, edits the active hotel display name and confirms global account management stays blocked. Run only this suite with `node run-localdb.mjs --scoped`. The fixture uses a separate generated password and no external provider.

Scoped runs rebuild Orchid before copying the app and starting LocalDB. Install dependencies once with `npm.cmd --prefix orchid ci` from the repository root. The runner overrides inherited UI settings. Use `node run-localdb.mjs --scoped --classic` only for a separate classic navigation check.

The scoped suite checks KEEPER branding, time-zone conversion, shared desktop and mobile navigation, property settings and a reservation through its billing page. It uses a generated two-property fixture. Test accounts and records never come from the active development database.

### KEEPER UI phases 1 and 2

From the repository root, run `node tests/browser/page-progress.cjs` and
`node tests/browser/desk-search.cjs` with Playwright installed. Set
`CHROMIUM_PATH` to use a local Chromium executable. Both use synthetic data.

- Phase 1 acceptance. Check the saved hotel colour on sign-in, authenticator
  setup, recovery codes and the single receipt toolbar. Verify that empty lists
  remain readable on narrow screens and that print layouts omit toolbar actions.
- Phase 2 acceptance. Cancel must leave a form untouched. Accept must preserve
  the selected action. Cancelled and overlapping searches must leave only the
  newest results active. Verify progress clears on completion, back navigation
  and errors. With reduced motion enabled the skeleton must remain still.

The standalone checks cover progress, confirmation and search behaviour. Run
the authenticated journeys on a disposable test property before rollout. Never
record real authenticator keys, recovery codes, guest data or payments.
