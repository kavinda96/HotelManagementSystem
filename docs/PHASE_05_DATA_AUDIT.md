# Phase 05 data audit and migration plan

This first increment is based on the Phase 04 merge `43733a0`. It adds a read-only SQL audit and a synthetic SQL Server test. The owner’s disposable audit of HotelManagementDev returned zero findings on all 21 checks. The approved [ownership rehearsal](#approved-ownership-rehearsal) covers the additive schema on a synthetic copy.

## Run the automated audit

From the repository root, run the command below, substituting the database name from your own LocalDB connection string if it differs from `HotelManagementDev`.

```powershell
dotnet run --project tools/LocalDbAudit -- HotelManagementDev
```

The runner uses only the Windows `MSSQLLocalDB` instance. It makes a copy-only backup, restores it under a unique audit database name with separate files, and runs the read-only report on that copy. It prints fixed labels and counts as JSON, then cleans up its temporary copy and backup. The source data and schema remain untouched. The original database name must consist of letters, numbers, underscores or hyphens. Run under the LocalDB owner with enough space for the temporary backup and restore. If cleanup fails, keep the listed temporary files private and check the reported copy and path. Share only the JSON counts.

## Run manually on an isolated copy

Use a disposable Windows SQL Server Express LocalDB database named `HotelPhase05Audit_Review` or another name beginning with `HotelPhase05Audit_`. For an existing-data audit, make and verify a backup using SQL Server tools, then restore it under the disposable name with distinct data and log file paths. Do not point the application at the restored copy while auditing it. For a synthetic rehearsal, initialize a freshly named database using the existing development migration and demo setup or run the automated test below. The audit rejects other database names and non-LocalDB servers. A database name is a guard, so still verify the target is disposable. When available, use an account granted read-only access to the copy.

From the repository root, with the Windows SQL Server command-line tools installed:

```powershell
sqllocaldb start MSSQLLocalDB
sqlcmd -S '(localdb)\MSSQLLocalDB' -E -d HotelPhase05Audit_Review -b -i .\scripts\database\phase05-audit.sql
```

Alternatively, open the SQL file in SQL Server Management Studio, connect to the LocalDB instance and select the disposable database in the database dropdown before executing. The file issues no DDL or data writes and returns only fixed check names and counts. If expected tables or columns are missing, stop and compare the copy to the checked-in initial migration. Keep the copy and any backups private. Do not commit guest data, row identifiers, credentials, or screenshots of records.

The Windows verification workflow runs the test on a fresh SQL Server Express LocalDB database with synthetic data. It exercises backup, restore and audit of a synthetic source and verifies orphan room and invoice references, a finalized invoice/ledger difference, overlapping bookings, same-day turnover and preservation of the source row counts. For manual verification, follow [the test commands](TESTING_STRATEGY.md#current-verification-paths) with the LocalDB connection setting.

## Triage and evidence

| Check families | How to interpret results |
| --- | --- |
| Reservations, room assignments and overlaps | Identify missing parents, live bookings without assignments, invalid local dates, cancelled bookings still assigned, unknown state flags and duplicate assignment groups. Overlaps count pairs of different live reservations for the same room, using the existing half-open date rule. Same-day turnover is allowed. |
| Billing and notes | `Bill.InvoiceNo` currently refers to `Reservations.Id`, despite its name. Separate null references from dangling ones. Preserve every saved finalized amount even when the active ledger disagrees. Investigate the reason with the owner and define any later adjustment separately. |
| Account attribution and providers | `Reservations.UserId` and note authors use legacy numeric `SecondaryUserId`; the Identity key is a string. Treat ambiguous and missing authors as unresolved. Preserve original identifiers. Never guess a user, property or provider assignment based on a similar name. |
| Inventory and settings keys | Review blank rooms and duplicate room numbers or hotel setting keys under the current database collation. Agree the canonical normalization before introducing uniqueness. |
| Additional copy review | Check the migration history and actual column types, inventory flags, historical invoice number rules, comma-delimited room summaries, and data outside the checked-in schema. The aggregate audit does not establish eligibility to migrate by itself. |

Record backup/restore evidence, database schema version, application branch, audit counts, and a disposition for every finding. Distinguish groups, pairs and rows when tallying. Compare reservation, room, assignment, note and billing row counts before and after future backfill and verify saved final totals per reservation privately. Keep exception counts visible. Do not delete, relink, recalculate old invoices, or infer ownership merely to get a zero count.

## Proposed migration sequence for review

1. **Agree ownership and baseline.** Confirm the existing database belongs to one initial tenant and property before mapping it. Agree configurable tenant/property codes, business timezone and the initial membership allowlist. Preserve Identity account IDs. Existing Admin membership must be granted deliberately; legacy flags or author IDs do not establish property access.
2. **Expand additively.** Review a migration that creates tenant, hotel and membership records and adds nullable scope to existing operational tables. Keep existing primary keys and read compatibility. Treat reservations, rooms, assignments, billing, notes, rate/config records, menu and third-party handlers as property-owned unless a separately reviewed model supports tenant-wide data.
3. **Backfill with evidence.** Freeze writes for the first single-property rehearsal or use a verified dual-write path before a live backfill. Use restartable batches driven by approved scope, with unresolved rows quarantined from new tenant access. Verify counts, ownership, original dates, statuses, authors and saved invoice totals against the copy. Do not expand real data into a second property.
4. **Enforce relationships and authorization.** Validate required scope and use composite keys and foreign keys to prevent cross-property links. Add scoped uniqueness after reconciliation. Authorize operations on the server and test reads, writes, direct relationships, reports and job inputs using two synthetic properties. Keep all tenant-facing activation behind the isolation gate outlined in the [database design](DATABASE_DESIGN.md).
5. **Rehearse recovery.** Preserve an independently verified restorable backup and baseline branch. Rehearse additive changes, old-app compatibility, and recovery on a copy. Keep old values and writes recoverable until parity is signed off. After scope becomes required, rolling back app binaries alone might not be safe. Freeze writers and use a reviewed restore or forward repair instead of dropping data.

Owner approval is needed for the real ownership mapping and any migration execution outside a disposable test database. The next implementation increment can start once the audit findings have dispositions, Phase 04 behavior is reproduced on a copy, and the expected cross-property tests are agreed.

## Approved ownership rehearsal

The approved rehearsal maps synthetic legacy rows to one development tenant and one development property. A second synthetic property in the same tenant tests whether an account with a membership in only the development property can read its reservations. Hotel Blue Sky configuration is a separate future step.

`AddPropertyOwnership` creates tenant, hotel and hotel membership tables. It adds optional tenant/property columns to the ten existing operational tables, with checks that both scope columns are set together and foreign keys that validate the hotel belongs to the tenant. Memberships reference existing Identity accounts. The migration leaves pre-existing rows unscoped, preserves their keys and values, and grants no memberships. Its reverse path is blocked because dropping ownership would discard data.

The Windows integration test creates a uniquely named LocalDB database, installs the Phase 04 schema, inserts synthetic legacy records, applies the ownership migration, runs a test-only transactional backfill and then installs the property link constraints. It verifies that re-running the same stamp changes no rows, saved invoice amounts remain intact, a membership-scoped reservation query excludes the other property, and SQL Server rejects mismatched hotel/tenant pairs. It drops only its generated test database.

Existing application routes still follow the single-property behavior. The test query is a rehearsal of the future authorization pattern. Before enabling another live property, route all operations through verified membership scope, enforce ownership on cross-table links such as room assignments and ledgers, and test those paths across two properties. Separately approve the real account allowlist, data mapping, and migration execution. Do not apply this migration to the existing development database as part of this rehearsal.

## Rehearse the migration on a copy of your database

From the repository root on the audit branch, run:

```powershell
dotnet run --project tools/LocalDbAudit -- HotelManagementDev --rehearse
```

The runner makes a copy-only backup and restores it under a temporary database name. If any audit counts are nonzero it prints them and stops before migration. Otherwise it records baseline counts and booking and ledger values on the copy, applies the ownership migration, creates the development tenant and property, and assigns previously unscoped records. After committing that backfill it applies `EnforcePropertyLinks` on the copy. It checks counts for the ten operational tables and compares booking dates, states, assignments, invoice totals and ledger values before and after. A successful run exits with code 0 and reports `Completed: true`, `VerifiedPropertyLinks: 5` and the ten verified counts in `ScopedRows`. All five foreign keys must be enabled and trusted. No guest data or record identifiers appear in the JSON. It then removes both temporary copies and the backup. No memberships are granted by this command.

Use the real database name only as the source argument. The tool generates and verifies the target itself. Share only the JSON output. Tenant activation and any work on the original database require a separate decision.

## Scoped reservation rehearsal

`PropertyScope:ReservationsEnabled` turns on the scoped reservation rehearsal. It starts only in Development against a disposable `HotelPhase05Tenancy_*` database on `(localdb)\MSSQLLocalDB`. The default app configuration retains the existing single-property behavior. The rehearsal blocks other feature routes and outbound exchange-rate jobs while scoped reservations are active.

The server resolves the signed-in Identity account to exactly one active membership for every reservation or availability request. Zero or multiple active memberships fail closed. The browser cannot choose or submit its own tenant or property ID. Property scope filters reads, and the reservation write guard stamps newly created reservations and assignments from the verified scope. Create and edit validate the rooms and any third-party handler against that same scope before applying changes. A request targeting another property's reservation receives the same outcome as a missing record.

The Windows SQL Server test runs the request middleware and reservation handlers with two synthetic properties. It checks denied access for an inactive member, rejection of foreign room and agency references, rejection of foreign edits and cancellation, and preservation of each property's availability and reservation values. The standard browser suite verifies the unchanged single-property entry point. See the scoped billing and report coverage below. An active property switcher, rollout and production backfill remain separate work.

## Scoped billing, reports and settings

The existing disposable-development flag also permits Billing, the dashboard, calendar and finalized-reservation report. Ledger lines, reservation notes, menu lookups, and hotel settings are filtered by verified property. New charges and notes inherit the active ownership from the server. Billing first checks the reservation is visible in the active property, and finalization includes only the active property's ledger lines. The current settings service exposes property settings for display. Settings administration requires a separate property grant. Outbound invoice email remains gated.

The two-property integration fixture verifies foreign invoice reads, note reads/writes and void/charge attempts are rejected, same-property writes are stamped, finalized totals exclude a mismatched ledger line, calendar and dashboard use scoped inventory and stays, and hotel names and menu items resolve to the active property. The test also exercises the single-property browser regression in the separate workflow step.

Before cutover, enforce ownership on cross-table links at the database level, close the paths that can create unassigned rows, and prepare an approved membership allowlist. Repeat migration and rollback checks on a disposable copy and verify all routes intended for daily use. The current flag is deliberately limited to disposable Windows LocalDB rehearsals.

## Property link constraints

Apply `EnforcePropertyLinks` **after** the ownership backfill on a disposable database. The rehearsal runner stops at this constraint migration even if newer migrations exist. Once the constraints exist, stamping linked legacy rows one table at a time would temporarily split their scope and fail.

Five checked foreign keys protect assignment-to-room, assignment-to-reservation, note-to-reservation, invoice-to-reservation and reservation-to-handler links. A persisted key encodes either legacy scope or both ownership GUIDs. This lets legacy rows link to each other while preventing a null scope from bypassing a foreign key. Optional null invoice and handler IDs retain their existing meaning. A persisted bigint copy of the reservation ID matches the invoice type. SQL Server validates existing links and rejects orphans or mismatches without rewriting them. Investigate failures on the copy before retrying. Keep writers frozen during backfill and validation.

Run the focused test on Windows from the repository root with LocalDB available. The fixture generates its own database name, uses only synthetic records and requests cleanup in a finally block.

```powershell
$env:HOTEL_TEST_SQLSERVER = 'Server=(localdb)\MSSQLLocalDB;Database=master;Integrated Security=True;TrustServerCertificate=True'
dotnet test tests/HotelManagementSystem.Tests --filter FullyQualifiedName~PropertyOwnershipRehearsalTests
```

The offline test checks the generated migration script. The database test must also pass with no skips to verify actual enforcement, including named error 547 failures and an allowed same-property write.

## Membership and required ownership rehearsal

The standard `--rehearse` command grants no memberships. After backfill and link enforcement it adds checked, trusted constraints on the temporary copy requiring both ownership IDs on all ten operational tables. Expect `RequiredScopeTables` to be 10, `VerifiedPropertyLinks` to be 5 and `VerifiedMemberships` to be 0. The runner also verifies two unique indexes (`VerifiedUniqueKeys` = 2) on trimmed room numbers and setting keys per tenant and hotel, using the database collation. Blank values or trimmed keys over 1,668 bytes stop the rehearsal to avoid truncation. These checks and indexes exist only on the discarded copy. The ordinary application still supports legacy unassigned records.

For an optional rehearsal with an explicitly approved list, keep a JSON array of exact Identity account IDs in a private file outside the repository. Use PowerShell from the repository root with the path supplied in `HOTEL_APPROVED_IDS_FILE`.

```powershell
Get-Content -Raw -LiteralPath $env:HOTEL_APPROVED_IDS_FILE | dotnet run --project tools/LocalDbAudit -- HotelManagementDev --rehearse --members-stdin
```

Empty, duplicate, padded and unknown IDs fail the rehearsal. The runner compares exact IDs and verifies the final active set on the copy. Only the count appears in the success report. Never use names, author numbers or administrator flags as a substitute for the approved list. The source receives no membership changes.

The request tests cover inactive, absent, ambiguous and revoked access, rejected membership and hotel creation, and cross-tenant reads and writes. Before live use, obtain approval for the hotel mapping, timezone and exact account list. Review the key limits and complete writer coverage, test recovery with a verified backup, and review all remaining gated routes and jobs. Keep the scoped feature disabled outside the disposable environment.

## Scoped administration and exchange rates

The disposable scoped mode requires exactly one active membership. Room, food, beverage, third-party and property display settings pages also require an Identity user claim named `hotel:manage` whose value is the active hotel GUID in D format. The server reads the current grant from the database on every request. A global Admin role does not grant this permission. Account management remains closed. The copy runner never creates management claims.

The settings page edits existing display values for HOTELNAME, PHONE, EMAIL, ADDRESS1 and ADDRESS2. Provider credentials and routing stay outside the settings editor. Test new hotel assignments and grant revocation with synthetic accounts before authorizing any real mapping.

The scheduler remains disabled in scoped development. Its database operation reads `ExchangeRates:TenantId` and `ExchangeRates:HotelId` from server configuration, validates the pair, then saves the rate and affected room or menu prices atomically. It rejects missing targets once hotels exist. Without any hotel rows, legacy operation can still run without a target. Windows integration tests inject synthetic rates and never contact a provider. Keep the job disabled during cutover.

## Recovery and cutover gates

A completed rehearsal now requires `RecoveryVerified` to be true. The runner restores the same checksum-protected backup into an independent, uniquely named database after applying changes on the first copy. It compares the original migration history, ten operational counts and the booking, assignment and invoice fingerprint. Budget space for the backup and two restored databases. No source restore or down migration runs. Both copies and the temporary backup are disposable.

Before any cutover:

1. Obtain an approved tenant, hotel, timezone, exact Identity list and separate management grants. Verify daily routes, blocked operations and scheduled targets.
2. Freeze writers and jobs. Keep a separate durable, checksum-verified backup and matching application version. Rehearse the restore independently. The audit runner deletes its temporary backup.
3. Stop on any audit discrepancy, rejected grant, missing constraint, changed value or failed restore. Keep the existing database offline from new writers until verification and owner sign-off.
4. If recovery is needed before reopening writes, restore to a separate target, verify parity, then obtain approval before switching connections. After writes resume, reconcile later changes before switching to avoid losing bookings or payments. Do not run destructive down migrations.

The feature still runs only against disposable development databases. Live configuration, write activation, rollout and migration require a separate decision.

## Option A for local development

Stop the app, scheduled tasks and every other writer. Keep them stopped through the switch. Close any open sessions editing the database. Run from the repository root in Developer PowerShell:

```powershell
dotnet run --project tools/LocalDbAudit -- HotelManagementDev --prepare-blue-sky
```

The command creates a retained copy-only backup under `%LOCALAPPDATA%\HotelManagementSystem\Backups` and restores it twice. It audits the first restore and compares the two legacy snapshots. It migrates only the second restore, verifies the single unlocked Admin account and Demo Hotel mapping, preserves Identity credentials, provisions the property membership and management grant, and renames the existing property to Hotel Blue Sky. It checks for source drift before publishing the verified database as `HotelBlueSkyDev`. There is no second active hotel. The original database stays on the legacy schema. Keep the backup private and copy it to secure independent storage. Do not delete the Data directory, which contains the attached database files.

Confirm the command succeeded, recovery is verified, one membership is present, and all 25 expected records are accounted for. Do not proceed on a mismatch. The command refuses to replace any existing target. The following setting selects the migrated database for Development:

```powershell
dotnet user-secrets set 'ConnectionStrings:RazorPagesMovieContext' 'Server=(localdb)\MSSQLLocalDB;Database=HotelBlueSkyDev;Integrated Security=True;MultipleActiveResultSets=True' --project RazorPagesMovie
```

Check for overriding connection settings. Start the application in Development and sign in with the same account. Verify the hotel name, rooms, billing, dates, reports and property settings before accepting new writes. The app enforces scoped operation for this catalog. Global account management, email delivery and scheduled rate updates remain gated. Existing contact details and currency amounts are preserved.

Before new writes, stop the app and restore the previous connection setting and matching application version if verification fails. After any new writes, freeze both databases and reconcile the changes before switching back. Never overwrite either database during recovery.

## Phase 5 review checklist

The login header uses KEEPER without looking up a property. The authenticated header uses the active hotel's display name. Both menus use the same links. In scoped mode, room, menu, third-party and settings administration require the current hotel management grant. The middleware independently authorizes requests. The dashboard clock, greeting and dashboard reporting date use the active hotel's timezone. The legacy default is Asia/Colombo. Booking rules elsewhere still assume Sri Lanka time. Review them before onboarding a property in another timezone.

Run Windows verification against disposable databases. Require zero skipped database tests and both browser suites to pass. Check the scoped browser report for branding before and after login, a Colombo date boundary with a Los Angeles browser, desktop and mobile navigation, isolated room listings, settings persistence, reservation creation and billing. The operational smoke test also loads availability, calendar, finalized reservations, food and third-party pages. LocalDB tests separately exercise authorization failures, lifecycle actions, invoice totals, migration and recovery.

For the activated development property, verify the header, room and reservation counts, historical invoices and granted navigation without modifying real bookings. Retain the pre-cutover backup. No migration is required for these UI changes. Merge and deployment remain separate decisions. Privileged MFA, expanded role policies and security audit trails belong to Phase 6.
