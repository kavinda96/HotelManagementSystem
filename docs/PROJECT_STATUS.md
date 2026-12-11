# Project status and Phase 03 assessment

Phase 04 implementation and current validation are recorded in the [upgrade notes](DOTNET_10_UPGRADE.md). The rest of this document records the Phase 03 baseline and assessment.
## Executive summary

The verified Phase 02 implementation is PR #2, merged into `codex/windows-development-setup` at `0e00e74015fd1ce16dc72109054be9704b9e31e5`. It contains the tested `codex/core-system-stabilisation` head `cddf5d3`. The Phase 03 branch, `codex/phase-03-product-foundation`, began at that merge with a clean working tree. The repository is still a local single-property PMS. The next delivery should move it to supported .NET 10 LTS and resolve the package advisories before introducing tenancy. See [PR #2](https://github.com/kavinda96/HotelManagementSystem/pull/2) and the [roadmap](ROADMAP.md).

## Existing implementation

| Area | Current evidence |
| --- | --- |
| Build and test layout | `RazorPagesMovie.sln` includes only the net8.0 web project. xUnit is a separate net8.0 project. Playwright is a separate Node package with a Windows LocalDB runner. There is no GitHub Actions workflow in this baseline. |
| Web and business logic | Razor handlers and browser JavaScript manage UI and some writes. `ReservationLifecycle` and `ReservationBookingGuard` centralize serializable status changes and half-open inventory checks. `Billing/Index` still manages several ledger writes, attachments and UI workflows. |
| Persistence | `RazorPagesMovieContext` includes Identity and all business entities and also runs dashboard queries. The single initial migration mostly constrains Identity relationships; booking and billing links need data audits before enforcing business foreign keys. |
| Authorization | Identity with `ApplicationUser`; Admin-only staff provisioning, authenticated PMS operations, and local development bootstrap. Legacy scaffolded account pages still contain managers typed to `IdentityUser`. The Phase 2 audit describes current permission and PII limitations. |
| Configuration and policy | `SysPara` provides global hotel details. `HotelToday()` uses UTC+05:30, the rate worker selects Sri Lanka time, and catalog and checkout logic assume LKR/USD. Settings, tax, timezone and branding lack tenant/property scope and policy history. |
| External operations | Optional SMTP and FX use application configuration. FX uses a process-local timer and updates current catalog amounts. No durable jobs, provider adapters, public booking host, hosted observability or production deployment exist. |
| Frontend | Razor Pages, Bootstrap, locally vendored assets and CDN scripts coexist. The layout loads jQuery 3.5.1, jQuery UI 1.12.1, Bootstrap 5.1.3 and html2pdf 0.9.3 from CDNs. npm audit covers the Playwright package tree only. |

## Prioritized debt register

| Priority | Risk and action | Target |
| --- | --- | --- |
| P0 before hosting | .NET 8 is out of support; NuGet reports five high-severity transitive packages. Upgrade to .NET 10, verify reachable tooling/runtime paths and resolve the advisory graph. | 04 |
| P0 before tenant onboarding | No tenant/property ownership or composite scope constraints. Inventory, jobs, settings and reports are global. Build additive ownership, verified backfill and negative data access tests. | 05–06 |
| P1 | Missing business foreign keys, nullable reference fields, duplicated room display strings and weak indexes permit drift. Audit legacy data, reconcile, then add reviewed constraints and indexes. | 05 |
| P1 | Broad staff access, inconsistent Identity account pages and potential historical integration credentials. Enforce least privilege and MFA, rotate genuine secrets, and audit account workflows. | 06 |
| P1 | Checkout prices read current room rates; no accepted quote snapshot, stable ledger posting kind, or complete reversals. Preserve historical totals and implement versioned pricing and audit. | 07–08 |
| P1 | Hardcoded Sri Lankan clock and LKR/USD paths, global configuration and manual invoice number assumptions. Introduce property policy, business dates and scoped numbering before multi-property usage. | 07–10 |
| P2 | Database context and page handlers combine queries, policies and persistence. Separate use cases incrementally and retain verified routes. | 04 onward |
| P2 | Process-local FX timer, scattered response handling, PDF/JS/CDN dependencies and nullable/switch warnings. Review pinned assets and introduce durable, monitored delivery in the relevant phases. | 04, 09, 15–16 |

See [Phase 2 technical audit](core-system-audit.md), [security assessment](SECURITY.md) and [database risk and recovery plan](DATABASE_DESIGN.md).

## Baseline checks on the Phase 02 merge

| Check | Result |
| --- | --- |
| .NET SDK | 8.0.428 on Cloud Linux. |
| `dotnet build RazorPagesMovie.sln -t:Rebuild` | Passed, 82 warnings and zero errors. Warnings are primarily nullable reference and initialization issues, non-exhaustive switches and unused members. |
| `dotnet test tests/HotelManagementSystem.Tests/HotelManagementSystem.Tests.csproj` | 31 passed, 0 failed, 2 SQL Server cases skipped. |
| SQL Server concurrency | Skipped in this run. There is no Windows LocalDB on Linux and the SQL Server image blob host returned proxy HTTP 403. The owner previously confirmed the SQL Server integration rerun passed after the fixture fix. |
| Playwright `public.spec.mjs` | 1 passed in Cloud Chromium against a loopback host. Four signed-in scenarios were unrun on Cloud because they require the isolated database. The owner reported all five passing on Windows before PR #2 merged. |
| `dotnet list <project> package --vulnerable --include-transitive` | Advisory results returned for the app and xUnit project. Exit status zero did not mean clean. See the package table below. |
| `dotnet list RazorPagesMovie.sln package --outdated` | EF Core and Identity packages at 8.0.8 and scaffolding at 8.0.5 are behind published versions. The latest unfiltered versions are not compatibility recommendations. |
| `npm audit` in `tests/browser` | Zero reported npm advisories. This does not assess separately loaded CDN/static assets. |

| Reported severity | Resolved transitive packages |
| --- | --- |
| High | Microsoft.Build 17.8.3 ([GHSA-w3q9-fxm7-j8fq](https://github.com/advisories/GHSA-w3q9-fxm7-j8fq)), Microsoft.Extensions.Caching.Memory 8.0.0 ([GHSA-qj66-m88j-hmgj](https://github.com/advisories/GHSA-qj66-m88j-hmgj)), SQLitePCLRaw.lib.e_sqlite3 2.1.6 ([GHSA-2m69-gcr7-jv3q](https://github.com/advisories/GHSA-2m69-gcr7-jv3q)), System.Formats.Asn1 6.0.0 ([GHSA-447r-wph3-92pm](https://github.com/advisories/GHSA-447r-wph3-92pm)), System.Text.Json 8.0.4 ([GHSA-8g4q-xg66-9fp4](https://github.com/advisories/GHSA-8g4q-xg66-9fp4)). |
| Moderate | Azure.Identity 1.10.3 and Microsoft.Identity.Client 4.56.0. |
| Low | Microsoft.Identity.Client 4.56.0, NuGet.Packaging 6.11.0 and NuGet.Protocol 6.11.0. |

The scan identifies vulnerable dependency versions. Runtime reachability, dev-only exposure and exploitability were not assessed. No package, migration, application behavior, or hosted resource changed in this phase.

## Owner review

Review the diagrams and proposed ADRs against the approved product, especially payment settlement ownership, public API SQL permissions, property-specific configuration and the cutover order. The [testing strategy](TESTING_STRATEGY.md) has exact Windows commands and expected isolation. Re-run the appropriate checks on a disposable LocalDB instance when comparing baselines. Approve the [Phase 04 scope](ROADMAP.md#phase-04-implementation-scope) before implementation.
