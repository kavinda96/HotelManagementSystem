# Testing strategy

## [07D delivery gates](PHASE_07D_IMPLEMENTATION_PLAN.md)

Run CommercialRecordTests, PropertyReservationScopeTests and PropertyOwnershipRehearsalTests, then the complete Windows suite. Use migrated disposable LocalDB. Compare private reports before and after upgrade. Performance and multi-desk release criteria remain open until D7.

## Current verification paths

From the repository root, build and run the xUnit project explicitly because the solution contains only the app.

```powershell
dotnet build RazorPagesMovie.sln -t:Rebuild
dotnet test tests/HotelManagementSystem.Tests/HotelManagementSystem.Tests.csproj
```

For SQL Server tests, use a local disposable instance with create/drop permission. The tests generate unique names and clean up their own databases.

```powershell
sqllocaldb start MSSQLLocalDB
$env:HOTEL_TEST_SQLSERVER = 'Server=(localdb)\MSSQLLocalDB;Integrated Security=True'
try {
    dotnet test tests/HotelManagementSystem.Tests/HotelManagementSystem.Tests.csproj
} finally {
    Remove-Item Env:HOTEL_TEST_SQLSERVER -ErrorAction SilentlyContinue
}
```

From the repository root, run Playwright with its Windows fixture runner.

```powershell
cd tests/browser
npm.cmd ci
npx.cmd playwright install chromium
npm.cmd test
```

The browser runner builds a temporary app, generates credentials, migrates its own disposable database, turns outbound integrations off, and captures screenshots on failure. See the [runner instructions](../tests/browser/README.md). Historical Windows results and the current Cloud results are listed in [project status](PROJECT_STATUS.md).

## Future gates

| Layer | Required evidence |
| --- | --- |
| Unit | Local-date and timezone boundaries, legal lifecycle transitions, currency rounding, taxes, quote snapshots, provider mappings and state transitions. |
| SQL Server integration | Concurrent overlapping booking and hold expiry, idempotent posting and payment callbacks, transactional outbox recovery, and rollback after injected failures. SQL Server tests are required for locks, constraints and query translation. |
| Tenant isolation | Every tenant-owned operation runs with same-tenant access and denied cross-tenant/property access. Include identical user-visible IDs, revoked membership, direct insert constraints, bulk updates, caches, reporting, jobs, webhooks, exports and storage. |
| Contract | Signed and invalid webhooks, wrong merchant/amount/currency, reordered and duplicate events, timeouts, partial refunds and reconciliation. Use sanitized fixtures, then approved sandbox identities. |
| Browser | Reservation to invoice, staff restrictions, cross-property permissions, accessible management UI and localized public booking. Keep authentication active. |
| Operational | Load and latency with SQL Server, least-privilege probes, backup/restore, expand-and-contract recovery, and alert drills on isolated infrastructure. |

GitHub Actions should run locked dependency restore, advisory/code scanning, app build, xUnit and an explicit SQL Server/Playwright gate on disposable infrastructure. Capture redacted logs and failure artifacts with bounded retention. A skipped required check needs a separate verified run before release approval.

## V2 evidence protocol

Map every case to [gates](ACCEPTANCE_CRITERIA.md) and save redacted results against a commit. Do not count a filtered or skipped SQL suite as success. CI on a source branch is historical evidence only. Documentation changes require relative link, trace and diff checks. No runtime or migration is needed for documentation review.

| Layer | Fixtures and failure injection | Expected evidence |
|---|---|---|
| Unit | Night boundaries, leap dates, DST gaps, child bands, rounding and block cutoffs | Deterministic outputs under a controlled clock and locale. |
| SQL Server | Independent connections released at a barrier, overlapping stays and reversed lock order | Repeat 100 races, one winner for the final slot, no orphan holds or duplicate journals. |
| Isolation | Two hotels in one tenant and another tenant, duplicate codes, revoked user and stale switch | Denials across handlers, jobs, exports, blobs and reports with unchanged foreign rows. |
| Contract | Old client fixtures, stale ETag, conflicting retry payload, callback before response and crash after commit | Stable errors, single effects and replayable receipt. |
| Browser | Authenticated owner, desk, cashier, cleaner and guest journeys in two locales | Keyboard and screen reader review, matching money and printed results, touch and theme checks. |
| Migration | Clean install and restored older snapshots including the Phase 7 branch | Pre/post counts, foreign key checks, financial control totals and timed independent recovery. |
| Capacity | Proposed pilot test of 20 concurrent staff and 50 searches per second for 30 minutes, hot property plus control | Target p95 reads under 500 ms and booking under 2 s excluding provider waits. Record locks, lag, errors and neighbouring impact. Rebase to approved forecasts. |

Use synthetic data, isolated disposable databases and approved provider sandboxes only. Require human review for accessibility, operational recovery, tax examples and high-risk changes.

## Phase 07D · commercial reservations

DeskSearchTests covers allocation, bounds and synthetic search time. PropertyReservationScopeTests exercises SQL contention, replay, approvals and per-night writes. scoped.spec.mjs exercises the multi-room journey on a disposable installation. Record CI evidence by commit.

[Review gates and operator instructions](PHASE_07D_IMPLEMENTATION_PLAN.md)
