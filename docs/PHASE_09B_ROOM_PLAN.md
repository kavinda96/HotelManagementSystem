# R09B • Overview and Calendar

First screen pair on the Orchid shell. No financial, schema, membership or booking command changes.

## Development preview

From the repository root on the 09B branch with the configured development property, run these in the same PowerShell session. Stop any older development server first.

```powershell
npm.cmd --prefix orchid ci
npm.cmd --prefix orchid run build
$env:Orchid__Shell = 'true'
dotnet run --project .\RazorPagesMovie
```

The overview is available to staff with both Homepage and Calendar access. Finance alone retains the dashboard without desk data. Desk users retain Calendar without receiving Homepage access. The server checks the list, care and billing grants independently. The sidebar, queues and booking links do not grant authority. Set both Orchid switches to false and restart to restore classic rendering. The per-route Classic override for Calendar also suppresses the embedded planner.

## Operational contract

- Both screens render a shared property-scoped plan. Overlay data retains checkout half-days, room holds, tentative and group claims, linked products and maintenance. A free cell rechecks availability in the existing booking journey. Current arrivals are apricot, in-house stays mint and upcoming bookings lavender. The label and stay dialog remain available.
- The default Orchid range is seven days. Calendar retains its 14-day classic default, explicit ranges up to 93 days, property-local clock, filters, fullscreen and reservation detail controls. Open calendar carries the chosen dates.
- Today's desk stays on the property business date as the plan moves. Counts use the reservation list predicates. Preview the first five by ID and open All for the full list. No arrival times are inferred. The first 16 active rooms show occupied or the bed-aware inspection state. Inspected does not imply bookable. View opens the full care workflow.
- React owns queue and density controls. Server Razor retains all links and operational writes. No guest names are persisted by the browser components. Selecting classic navigation restores the original dashboard presentation. The flag must be disabled server-side to roll back queries.

## Verification

After building, run `python orchid/check_shell.py` for offline browser fixtures. Run solution build and the separate test project with disposable Windows LocalDB for SQL coverage. With the browser test dependencies installed and Orchid__Shell enabled, run the focused authenticated test from the repository root.

```powershell
node .\tests\browser\run-localdb.mjs --scoped --grep "scoped booking reaches billing"
```

Verify property isolation, date retention, filtering, classic rollback, finance-only denial and overlapping stays. Repeat the existing workload before enabling beyond development. Full R09B and G09 remain open.
