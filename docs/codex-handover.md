# HotelManagementSystem — Codex handover

## Goal
Evolve the existing hotel reservation application into a reliable, commercial hotel PMS and integrated restaurant POS. Preserve working business features and database compatibility where practical. Stabilize and verify the existing application before undertaking architectural or frontend rewrites.

## Repository and branch
- Repository: kavinda96/HotelManagementSystem
- Working branch: feature/reservation-engine (based on feature/security-hardening)
- Keep master untouched; work on the existing feature branch or a new branch derived from it and submit changes for review. Do not merge or deploy without owner approval.

## Current stack and context
- Windows development laptop, currently not configured; owner has source code in GitHub only, no existing local database.
- ASP.NET Core Razor Pages, .NET 8, C#, EF Core 8, SQL Server, ASP.NET Core Identity, Bootstrap.
- Solution: RazorPagesMovie.sln. Main project: RazorPagesMovie/RazorPagesMovie.csproj.
- Existing initial EF migration creates schema including Identity tables but does not seed data.
- Registration requires authentication; new installations need a secure first-admin bootstrap.
- Existing functionality includes room availability, reservation calendar, check-in/out, billing, food/beverages, third-party booking sources, currency rates, dashboard and user management.

## Work already committed (not yet built or run)
- Cleared three SMTP password configuration values on feature/security-hardening; documented rotation/runtime configuration in docs/security-setup.md.
- Added reservation guard and serializable SQL Server transactions for reservation create/edit and billing checkout-date changes, validation, same-day turnover using half-open date ranges, date-only availability requests, and parser unit tests.
- Added tests/HotelManagementSystem.Tests and docs/reservation-engine-testing.md with staging checks. These tests have not been executed; SQL Server concurrency behavior is unverified. Billing checkout date UI was already commented out; backend handler was changed but UI remains disabled.
- No new migration, production deployment, or changes to master.
- Prior SMTP credentials may still be exposed in history/master. ExchangeRateUpdater also needs secret audit for embedded API keys. Do not print or copy secrets into logs, prompts, or commits. Treat genuine exposed credentials as compromised and have owner rotate them. Do not rewrite history or change repository visibility without approval.

## Next task — build and fresh Windows setup (highest priority)
1. Inspect current changes, compile solution with .NET 8, and run tests. Fix compilation or runtime defects with minimal focused changes. Report exact commands, outcomes and any environment limitations; never claim unrun tests passed.
2. Audit migration/model compatibility and confirm fresh SQL Server Express or LocalDB initialization in a disposable development database. Do not touch any production database. Use an isolated database for SQL Server integration/concurrency tests; SQLite is not a substitute for SQL Server locking verification.
3. Implement an opt-in, development-only first-admin bootstrap using Identity UserManager/RoleManager; use secrets supplied locally, never a default password or committed credential. Inspect ApplicationUser flags and role authorization, assign only the intended privileges, and ensure repeated setup does not create duplicates, reset credentials or expose public registration.
4. Supply optional, idempotent synthetic demo data for hotel settings, rooms, menu items, and reservations, avoiding real guest data. Check required settings and how the exchange rate service behaves without external credentials. Make external integrations safe to disable in local development.
5. Write a clear Windows setup README: install prerequisites, clone correct branch, configure local SQL Server connection via user secrets, restore local EF tool manifest from RazorPagesMovie directory, apply migrations, set up first admin, start app and run tests. Test commands should use the correct working directories and not assume the repo is already cloned locally. Document troubleshooting.
6. Review reservation changes for regressions (including model binding, historical/finalized bookings, date overlap, edit preservation, cancelled reservations, race conditions, and check-in/out behavior). Add real SQL Server integration tests where feasible. Verify no orphan reservation headers and that concurrent overlapping requests cannot both commit.
7. Report changes and test results; prepare a reviewable PR if the owner requests one. No automatic merge/deploy.

## Later roadmap (not part of first task)
Improve billing/payments and price snapshots; role permissions and audit trails; modular application architecture; modern UI (React/TypeScript is a proposal, not a requirement); restaurant POS and stock; housekeeping and reports; channel integrations subject to approved API access; multi-property support and tenant isolation. Avoid premature rewrites.

## Useful commands (from repository root)
- dotnet restore RazorPagesMovie.sln
- dotnet build RazorPagesMovie.sln
- dotnet test tests/HotelManagementSystem.Tests/HotelManagementSystem.Tests.csproj

For EF tooling, cd RazorPagesMovie and run dotnet tool restore, then dotnet ef database update only after verifying the development connection string. The existing local tool manifest pins dotnet-ef 8.0.8; review compatible updates separately.

Owner's immediate objective: get the existing system running from scratch on a Windows laptop, with a safe local database and administrator login, then continue development.
