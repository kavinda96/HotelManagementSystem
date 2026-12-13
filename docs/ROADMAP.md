# Master development roadmap

Build in order. Begin each phase from its verified baseline and use its evidence and owner review as the exit gate. The target product is described in [Product vision](PRODUCT_VISION.md).

| Phase | Scope | Acceptance gate |
| --- | --- | --- |
| 01 | Development environment | Fresh Windows LocalDB setup, build, first administrator and clean disposable smoke run. |
| 02 | Core system stabilization | PR #2 merged into `codex/windows-development-setup`; booking, lifecycle, billing, staff and Windows smoke verified. |
| 03 | Product foundation and architecture | Owner reviews current assessment, decisions, baseline evidence, risks and phase gates. Documentation only. |
| 04 | .NET 10 LTS technology upgrade | Pinned toolchain, compatible runtime/dependencies, advisory disposition and parity across unit, SQL Server and Playwright checks. |
| 05 | Multi-tenancy and database foundation | Audited additive migration and recovery rehearsal; scoped keys, backfill and isolation tests pass. |
| 06 | Security, authorization and audit | Deny-by-default permissions, MFA for privileged accounts, audit trails and negative access tests. |
| 07 | Commercial reservation and inventory | Quotes, room-night pricing, amendments, holds and same-day turnover preserve inventory under concurrent requests. |
| 07B | [Room types and numbered rooms](PHASE_07B_ROOM_TYPES.md) | Book by type or number against shared inventory, assign before check-in and prove migration, pricing, isolation and concurrency safety. |
| 08 | Financial engine, folios, currencies, tax and night audit | Historical prices reproduce; ledger, reversal, reconciliation and rollover scenarios balance. |
| 09 | Premium management UI and design system | Incremental React and TypeScript screens meet accessibility and workflow parity with Razor Pages. |
| 10 | Hotel configuration and onboarding | Onboard two different synthetic properties without code changes and verify their rules remain isolated. |
| 11 | Secure public booking API | Independent deployment, restricted SQL grants, hold expiry and concurrency, contract and abuse tests pass. |
| 12 | Dynamic hotel customer websites | Configurable pages, accessible localized templates, SEO metadata and booking integration verified. |
| 13 | Payment gateway integration | Approved sandbox passes merchant routing, webhook validation, replay, late payments, refund and settlement tests. |
| 14 | Channel Manager integration | Commercial access confirmed; mapping, imports, restrictions, inventory/rate updates, retries and reconciliation verified. |
| 15 | Guest communication and notifications | Scoped templates and preferences with durable delivery, retries and redacted diagnostics. |
| 16 | Production readiness, security and performance | Security review, load results, observability, recovery rehearsal and operational sign-off. |
| 17 | Azure deployment and Hotel Blue Sky pilot | Approved deployment and rollback, staging drill, pilot onboarding, staff sign-off and support ownership. |
| 18 | Commercial SaaS administration and subscriptions | Isolated subscriptions, entitlement checks, lifecycle and support auditing. |
| 19 | Restaurant POS, inventory, kitchen display, housekeeping and maintenance | Auditable tickets and stock, retry-safe folio posting, operational assignments and end-to-end parity. |
| 20 | Revenue management, advanced analytics, CRM, AI and international expansion | Scoped and reproducible analytics, consent and human review, local compliance and locale-specific acceptance. |

## Phase 04 implementation scope

Create a dedicated upgrade branch. Pin a supported .NET 10 SDK and align both app and test target frameworks, ASP.NET Core/Identity, EF provider and tools, scaffolding and test dependencies. Evaluate Sqlite, web scaffolding and Newtonsoft.Json usage before retaining or removing them. Compare EF 8 to 10 behavior through documented breaking changes, query translation, SQL Server engine and compatibility level, compiled Razor, Identity cookies and account flows, and background service startup. Confirm the Windows IDE, CI images, and SDK runtimes support the chosen patch. Re-audit transitives rather than selecting the newest unfiltered major.

Validate generated model compatibility, fresh isolated initialization, existing-copy compatibility, SQL locking, Windows LocalDB and browser parity. Review dependency advisories with owner-visible decisions. Keep the existing migration history and UI; defer tenant schema, payment and provider work to their phases. See [platform ADR](adr/0005-supported-dotnet-platform.md).
