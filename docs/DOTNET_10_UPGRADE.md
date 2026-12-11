# Phase 04 .NET 10 LTS upgrade

The phase branch starts at the Phase 03 documentation commit on top of the verified Phase 02 merge. The app and test project target `net10.0`, the repository selects SDK 10.0.405 with patch roll-forward within its feature band, and ASP.NET Core Identity, EF Core SQL Server, EF design-time support and the local EF CLI use 10.0.16. xUnit stays on v2. The test SDK and Visual Studio adapter were updated for the new runtime.

The app had no SQLite provider usage or scaffold-time dependency in its build or runtime paths. Removed SQLite and the old web scaffolding reference, and replaced Visual Studio EF tooling with the EF Design dependency used by the local CLI manifest. The optional exchange-rate updater uses the built-in JSON parser for the existing numeric fields.

## Results

| Check | Result |
| --- | --- |
| Solution build | Passed, 78 warnings and zero errors. Remaining warnings include existing nullable and unused-member issues. |
| xUnit | 31 passed, zero failed, two SQL Server cases skipped. |
| NuGet advisory scans | Both app and test projects reported no vulnerable packages with transitives included. The five former high-severity findings were absent. |
| EF model and migration SQL | No pending changes. Generated migration statements matched the prior SQL after normalizing batch separators and the EF product version. No migration was created or applied. |
| Playwright | Anonymous protected-route smoke passed with Cloud Chromium. Four signed-in cases were unrun because the Cloud environment lacks LocalDB and its SQL Server image blob host is blocked. |

## Windows parity gate

Install the .NET 10 SDK noted in the [Windows README](../README.md). From the repository root on this branch, verify `dotnet --version` prints 10.0.405 or a later 10.0.4xx patch. Run the build, SQL Server integration suite, and Playwright commands in the [testing strategy](TESTING_STRATEGY.md) against disposable databases. Expect 33 xUnit tests and five Playwright tests, all passing. The Playwright runner copies the SDK pin into the temporary checkout, creates a fresh database and uses generated credentials.

For existing database compatibility, launch against a disposable copy of your Windows development database after confirming its connection string. Verify administrator login, dashboard, a booking and billing. No database update is required for an existing migrated database. Confirm these Windows checks before merging the upgrade or beginning Phase 05.
