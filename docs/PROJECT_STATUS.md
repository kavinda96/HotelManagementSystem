# KEEPER implementation status · 16 December 2026

## Accommodation capacity and occupancy

Use the room type buttons in Accommodation → Capacity and occupancy to switch between types without reloading. Search narrows the buttons by type, code or room number. Save changes before submitting another form. The selected type shows type defaults, normal totals, physical maximums and room overrides. Save type defaults first. Expand Edit occupancy rules on the same type card to publish supervision, age, equipment and approval rules. Individual adult and child limits are subject to the combined occupancy limits. Bed counts describe furniture.

Use Rates & pricing → Extra bed and cot prices for nightly equipment charges after publishing the first policy. Rate plans control included guests and age-based charges. The two editors use the same versioned policy record. Each save preserves the other section and rejects stale versions. Reload after another editor publishes. No data conversion is required.

Rate plans display type limits for reference. Only the younger child pricing threshold and included adults change guest charges. Legacy plan child age ceilings are retained in history and on revision. The type policy sets the maximum child age for new quotes. Check any plans whose previous child cut-off differed before rollout. Without a published policy, the default total is the type adult limit, including for plan quotes that previously added child places. Review and publish authorised family limits before rollout. No existing bookings are repriced.

Regression check on a disposable property: publish a policy, set both currencies, edit the policy again, verify prices and limits persist, then quote a booking with equipment.

## Property settings navigation

The menu lists only sections the signed-in user can access. Hotel groups property details, contact information and local time with links for language and branding. Reservations groups room suggestions, cancellation policy and online booking policy. Guest communication contains the website, guest messages and email configuration with delivery history. Administration contains cashier shifts and owner-only Audit & Recovery. Save before changing sections. Existing website previews, email history and policy URLs continue to work. Verify owner navigation with the scoped browser suite and confirm limited staff see only their assigned settings.

## Owner-only Audit & Recovery

Feature branch only. No database migration or automatic cleanup. Before rollout, use disposable LocalDB to run the full test project, including StaffStoreTests.PropertySessionAndIndependentApproval. Verify the flow in the browser using a synthetic hotel and accounts.

1. As the property owner, open Property settings → Audit & Recovery (`/PropertySettings?tab=audit`). Enable test reservation removal and recovery and save. It defaults to off for every hotel. Open Billing → Folio → Void test reservation. Confirm the property, guest, dates, currency, amount and receipt history. The name must start with the separate word “Test”. This is only a marker. Never rename a real stay to make it eligible.
2. Owners can remove test stays at any reservation stage, including booked, in-house, checked out, finalized, cancelled and no-show. The separate test name marker is required. Only simple direct checkout drafts with one generated room charge, no linked journal and no receipts except fully refunded advances qualify for charge voiding. Otherwise removal is operational only. The original folio, invoices, cash transactions and journal remain. No refunds, credit notes or financial reversals are generated. Owners should reconcile outstanding test balances separately in Billing. Operational sales reports exclude removed tests, so reconcile any differences with the posted ledger.
3. Give a reason of 5–250 characters without personal information, attest no guest stayed and type the exact phrase shown. The server rechecks property membership, ownership, the reviewed stay, charge and receipts under a serializable transaction with the cashier lock.
4. Verify the owner bill preserves receipts and reflects the reviewed charge treatment. Verify Audit & Recovery records the reason, actor, stay ID and voided charge. The reservation uses validity 3, retains its original status and releases assignments. The room charge uses transaction status 2. Cash movements remain on their original dates. This does not rewrite closed accounting periods or undo housekeeping work.
5. Verify the stay no longer counts in reservations, availability, occupancy, booking totals or active stays. Verify unpaid retained amounts remain visible for owner review. Check repeat submissions, stale forms, manager access and another property fail. Verify an ordinary stay still checks out and finalizes normally.

6. Open Property settings → Audit & Recovery. Search by guest, reservation number, actor ID or reason. Dates are inclusive in hotel time. Removal events only includes historical removals. The page shows 20 events per page and the Excel download includes all filtered events up to 5,000. Narrow the date range for larger exports. The owner sees status, stay details, original and resulting charge totals and net paid. Receipts remain in Billing.
7. On the latest removal, enter a reason and type RESTORE # followed immediately by the displayed ID. This reactivates only the previously active assignments and any draft charge voided by that removal. It preserves the original status, including cancellation. No refund, payment, housekeeping update or guest email is generated. Check that a competing booking or active hold prevents restoration of a live stay. Verify the competitor is untouched. Repeat an old submission and confirm the refusal in the audit.
8. Disable the checkbox to withdraw access. Existing records remain intact. Re-enabling exposes previous events. Test that managers and staff cannot see or submit the setting, removal, restore, history or export. Exercise both English and Sinhala.

The recovery record is stored in the existing hotel-scoped StaffHistory subject. Legacy removals lack exact assignment snapshots and remain read-only. Oversized snapshots exceeding 450 characters block removal. Business-rule refusals are audited with a fixed reason. Authentication and handler denials use existing security controls. A database failure may prevent audit persistence. For disputed entries or legacy recovery, preserve the audit and reconcile against a separately restored backup. Never restore by changing validity alone.

## Smart room allocation · single scheduled move

**Rollout status:** feature branch only. Off by default. Rehearse the SQL and browser flows on an isolated property before enabling on production. No migration or backfill. Owners and managers select Property settings → Smart room suggestions → Same category only or Allow category changes. Turning this off stops new split bookings. Keep the segment-aware version running to service existing ones. Rolling back to a binary without segment support can double count charges and occupancy.

1. Open Availability → Find smart combinations. Quick Booking and the reservation builder have a new-tab shortcut. Enter dates and adults. Set a move date or let the finder choose the latest feasible move per pair. Use the layout substring, exact amenity and minimum segment length to narrow suggestions. Continuous stays rank first, then same-category and cross-category moves. The first ten of each group (continuous or split) are shown. Check physical bed compatibility manually.
2. Review split stay opens a fresh Quick Booking. Verify both rooms and the move date with the guest. Choose a plan that covers both categories or standard rates. Direct and partner bookings use existing source, payer, approval and verification rules. For a supported BB voucher, dates and guest count must match. A whole-stay price covers both segments together. Individual night prices are entered chronologically. Review the total and one guest party before saving.
3. Split confirmations take the reservation builder’s per-property transaction lock before reading inventory. Both segments are rechecked and saved within the same serializable transaction. A competing confirmation must see the committed booking and report an availability conflict. If the lock cannot be acquired within five seconds, refresh availability before retrying. One reservation, two dated room assignments and two commercial lines share the guest slots on different nights. Calendar ⇄ bars open the same bill. The booking history records SplitCreate and SplitTransfer. The original room remains occupied until the transfer is confirmed.
4. Check the party into the first inspected room before its segment ends. On transfer day check Dashboard or Housekeeping, inspect the destination and use Billing → Confirm room change with move permission. Confirm only after the move. The old room becomes dirty. Change departure updates the final room only and must leave at least one night there. Checkout marks the currently occupied room dirty. Keep one payment history and the standard invoice workflow.

Supported scope is one adult party changing rooms once. No simultaneous split groups, child allocations, individual beds, linked offers, trade contracts, temporary holds, early check-in, arrival rescheduling or drag reassignment for split stays. The original form in another tab is not copied into a split booking. A late arrival after the first segment expires needs staff review.

### Release checks

Run the test project with HOTEL_TEST_SQLSERVER pointing only at disposable Windows LocalDB. Run SplitStaySingleSaveRecordsEveryGuestNight first to check the eight dated guest assignments without contention. SplitStayCommitsOnceAndProtectsTheOtherHotel exercises a concurrent save, property isolation, dates and charges. Run node tests/browser/quick-external-total.cjs --scheduled-move for client validation recovery. Browser harnesses mock server responses.

On a signed-in test property check a 4–12 February stay moving on the 9th. Expect five nights plus three, with the first room free from the 9th and second room free before the 9th. Verify stale review rejection, a blocked second segment, cancellation, signed-in cross-property denial, discounts, partner settlement and payment reversal. Also rehearse a move due today, inspection failure, repeated transfer, dirty-room state, departure changes, checkout and invoice totals. Test feature-off Quick Booking and Multi Booking separately.

## Phase 8.1–8.5 · Voucher review
Hotel names are advisory. Common formatting differences and a leading or trailing “Hotel” are ignored. A missing or different name prompts review without requiring retyping. Confirm the property and partner before filling the booking. The active workspace determines the property.

* Start with a fresh Quick Booking and expand Import partner voucher. PDF.js reads a one-room, adults-only text PDF in the browser. Scans, multiple reservations, amendments and cancellations need manual review. No OCR or external model. A supported template checks arithmetic first. Failed known reconciliations must not be bypassed by guessing a total.
* The fallback reads colon or equals labels, ISO or day-first numeric dates and explicit USD/LKR amounts. Review means a suggestion, Matched means a recognized layout, Mapped means a saved preference. None means the reservation is confirmed. Missing, ambiguous or unsupported fields require manual verification. Always compare the hotel, guest, dates, adult count, meal, currency and price with the original. Partner payment is editable. Recheck after editing.
* Check voucher and rooms sends the reference, partner, current property, dates, party count, room and meal labels, and filters to KEEPER. The PDF stays local. The existing property-scoped reference and booking checks run again at pricing and save. No inventory is held by a review. Smart suggestions respect property settings, room access, capacity, bed layout and amenity filters. Clear the filters to broaden a search. Open a split suggestion and leave the source tab open during transfer. A short-lived same-origin browser channel passes the draft for the same property, user and route. The new tab checks the reference again. Confirm the voucher in either tab. If transfer expires, import the PDF on the split page. Explicitly accept the move.
* To remember an alias, select the partner, category and meal, check again and choose Save partner mapping. Managed owners and managers with external pricing and creation access can save up to 500 entries per property. Use only generic room and meal labels. Saving again replaces that partner's exact label pair. StaffStore versions and audits changes. No schema migration. A recognized meal takes precedence over a conflicting saved preference.
* Fill booking only after reviewing. Select the physical room, verify the external confirmation and preview accommodation price. Compare calculated, source and agreed totals before creating the booking. Existing normal bookings and the multi-room builder do not call the voucher handler.
* Test with node --test tests/browser/voucher-parser.mjs and node tests/browser/voucher-import.cjs after building orchid. Browser server responses are simulated. Run the Windows LocalDB suite for real property scopes, cross-hotel denial and mapping persistence.

## Quick Booking · partner voucher import

On a fresh Quick Booking, staff with external pricing permission can open **Import partner voucher**. Build the browser assets with `npm ci` and `npm run build` in orchid before publishing. PDF.js reads the file locally. The application never uploads or stores the original. Only the editable booking fields enter the usual booking workflow.

Supported examples are Ceylon Experiences and Exotic Holidays International reservation reports and Aitken Spence Travels reservation orders. Use a text PDF (5 MB and four pages maximum), one room, adults only, USD, and a single active BB plan for breakfast. Column-ordered Ceylon Experiences reports also support RO with a single active ST or RO room-only plan, including [Special] rates. Verify the printed hotel against the current workspace, partner, payer, lead guest, dates, room and total. Never import a voucher addressed to a different property into a real booking. Partner pays is the editable default for each voucher. Ceylon and Exotic reports with a standalone USD net price use Whole stay total. Printed nightly prices must reconcile when present. Only exact partner names are preselected. The printed room label, other guests and notes remain review information. Select the actual available room manually, enter missing details and verify the external amount. The existing server checks the reference, permission, quote, occupancy and availability. Staff must confirm before saving. An import does not reserve inventory.

Use manual entry for scans, unsupported formats or conflicting amounts. No OCR service, saved partner room mappings, voucher archive or automatic guest creation. Test with `node --test tests/browser/voucher-parser.mjs` and `node tests/browser/voucher-import.cjs` from the repository root after building orchid. The browser harness uses a synthetic PDF and a simulated form. Before production rollout test with a signed-in non-production property including a duplicate reference and an unavailable room.

## Quick Booking · room allocation

Quick Booking supports multiple numbered rooms at standard or negotiated whole-stay prices. Review the editable adult counts for each room before confirming. Three adults across two rooms default to 2 + 1. The server checks the exact total and each room policy, then stores guest slots with the nightly charges. Use Multi Booking for children, extra beds or individual plans.

Open Multi Booking from multiple selected rooms to review allocation in a new tab. Dates, party counts, child ages, currency, room IDs and plan selection are passed for review. Enter source, pricing, guest identity and payment separately. A successful inline save clears the form edit warning before redirecting.

## Multi Booking · validation recovery

Contact validation focuses the first rejected field. Correct it and confirm again while the hold remains active. Rejected contact or advance details leave the current quote, guest and payment entries in place. The original hold expiry still applies. The two-room browser fixture in `tests/browser/multi-source.cjs` checks both failures and compares retry payloads.

## Quick Booking · validation recovery

The enhanced form requests inline validation on the original Create POST. A 422 keeps the live form and focuses the first invalid field. Check All Reservations before retrying an uncertain save. No guest or payment draft is written to browser storage. Manual refresh and navigation discard unsaved entries.

## Multi Booking · source pricing

Direct excludes external pricing. Changing the partner reference clears verification. Confirmation shows the server-held total for all rooms, including resumed holds. Browser fixture in `tests/browser/multi-source.cjs`.

## Quick Booking · external stay total

Create waits for missing external price previews and displays errors before confirmation. The validation summary includes field errors when the server returns the form.

Direct bookings exclude external pricing. Returning to Direct clears an external quote and restores Standard pricing. External prices automatically preview once the reference, reason, amount and verification are supplied. Review and advance controls use the stamped server total. Editing the amount requires verification again. Run `node tests/browser/quick-external-total.cjs` with Playwright Chromium for the simulated two-night LKR regression.

## Phase 07 operations · under review

PR #12 builds on #10 and #11. See the [upgrade and acceptance guide](PHASE_07_OPERATIONS.md) for bed inspections, mixed stays, complimentary in-house transfers, separate Standard lines and reconciliation. The current migration target is ShortHolds, following BedCare and TentativeStays. The Linux verification copy built with 59 warnings and no errors. Of 110 .NET tests, 102 passed and eight SQL Server cases were skipped. A simulated Chromium multi-room journey passed. These checks exclude live database and authenticated Windows evidence. Keep the pilot gate open pending browser regression results, operator acceptance, a restore rehearsal with a property copy and representative workload measurements. No Phase 08 posting changes are included.

## 07D.2–07D.7 · implementation review

Review the builder branch against the D1 foundation. The [operator guide](PHASE_07D_IMPLEMENTATION_PLAN.md) lists manual checks, evidence gaps and recovery. A green branch run does not imply owner sign-off, a database upgrade or release readiness.

## 07D.1 · under review

PRs #7–9 merged. Integration c9e41cd includes central type pricing. [Windows run for the 07C head](https://github.com/kavinda96/HotelManagementSystem/actions/runs/49249951076) recorded 81 .NET and 13 browser passes. The owner reported matching development controls and pricing acceptance. The [commercial foundation](PHASE_07D_IMPLEMENTATION_PLAN.md) needs separate Windows evidence and owner acceptance. No 07D owner upgrade or production deployment is implied. Earlier entries are historical.

[Decision](adr/0009-type-pricing.md) · [Pricing and upgrade runbook](PHASE_07C_RATE_PLANS.md)

## Integration and evidence

Checked remote heads, first-parent history, PR metadata, recorded Windows checks, application sources, model and migrations. Integration is [codex/windows-development-setup](https://github.com/kavinda96/HotelManagementSystem/tree/ade4bbde763b97d94c39c11f80fc0ce3694006f2) at ade4bbd. PRs 2–5 targeted it. The repository default is master. No production or developer database was inspected. No fresh runtime certification or explicit V2 gate approvals are inferred.

| Phase | Observed evidence | Still required |
|---|---|---|
| 01 | Setup files and Windows instructions on integration. [PR 1](https://github.com/kavinda96/HotelManagementSystem/pull/1) remains open against feature/reservation-engine. | Reconfirm clean setup and decide original PR disposition. |
| 02 | [PR 2](https://github.com/kavinda96/HotelManagementSystem/pull/2) merged 0e00e74. Historical report below records owner smoke and SQL skips. | Retain lifecycle regression evidence and resolve remaining debt. |
| 03 | [PR 3](https://github.com/kavinda96/HotelManagementSystem/pull/3) merged 43733a0 including foundation docs and ADRs. | V2 owner decisions open. |
| 04 | Same PR, net10.0, SDK 10.0.405, [recorded success](https://github.com/kavinda96/HotelManagementSystem/actions/runs/48740344506). | Refresh advisory and warning review at next release. |
| 05 | [PR 4](https://github.com/kavinda96/HotelManagementSystem/pull/4) merged 5fb1308. [Windows result](https://github.com/kavinda96/HotelManagementSystem/actions/runs/49008306933). Ownership model, scoped filters and rehearsal tooling exist. | Confirm actual database constraints, scoped jobs, restore evidence and hosted isolation. |
| 06 | [PR 5](https://github.com/kavinda96/HotelManagementSystem/pull/5) merged ade4bbd. [Windows result](https://github.com/kavinda96/HotelManagementSystem/actions/runs/49080682083). Staff policy, privileged MFA and local audit present. | Review recovery, grants, tamper resistance and hosted security. |

## Subsequent work to preserve

[Phase 7 comparison](https://github.com/kavinda96/HotelManagementSystem/compare/ade4bbd...50008fa) contains nine commits outside integration. f21815c through 2695e39 cover pricing, early arrival, holds, revisions, migration and isolation. 13d30ba and c31fcf1 cover invoice recovery, session extension and return after MFA. 3888f57 through 50008fa cover plans, batch room creation, quantity selection and manager-configured labels. [Historical check](https://github.com/kavinda96/HotelManagementSystem/actions/runs/49213271949) succeeded at 50008fa. No open Phase 7 PR appeared in the reviewed list. Branch-only behaviour must be reverified against the future combined head.

An owner development screenshot showed CommercialInventory applied. Integration ends at EnforcePropertyLinks. Preserve the versioned branch and backup. Never assume schemas are interchangeable or replay the migration blindly. Compare migration history and reconcile on a disposable copy first.

## Current risk register

| Priority | Source and impact | Owner and next evidence |
|---|---|---|
| P0 | Program.cs limits scoped operation to approved development LocalDB. PropertyOwnershipModel allows null pairs. Ambiguous memberships fail closed. | Platform, G05/G10/G16. Prove required ownership and explicit switching before hosting. |
| P0 | Reserve handlers write EF entities. Comma-separated selections and per-room holds cannot express linked inventory safely. | Inventory, G07. Introduce one allocation boundary and race tests. |
| P0 | Billing transactions and checkout totals lack a balanced immutable subledger. | Finance, G08. Reconcile by business date before cutover. |
| P1 | Process-local exchange refresh and local audit files risk lost work or evidence across instances. | Operations, G06/G16. Verify durable delivery, monitoring and failover. |
| P1 | Razor handlers bind UI to persistence. Duplicate labels and currency assumptions hinder localisation. | UX and application leads, G07/G09. Compare contract fixtures and accessibility journeys. |
| P1 | Shared SQL contention, dashboard queries and slow external retries can degrade other hotels. | Platform, G16. Measure hot property and neighbouring latency, partition queues and enforce quotas. |

## Historical Phase 03 assessment

The remaining material is retained as a dated baseline. Its versions, next steps and findings do not describe today's integration head.


Phase 04 implementation and current validation are recorded in the [upgrade notes](DOTNET_10_UPGRADE.md). The rest of this document records the Phase 03 baseline and assessment.
### Executive summary

The verified Phase 02 implementation is PR #2, merged into `codex/windows-development-setup` at `0e00e74015fd1ce16dc72109054be9704b9e31e5`. It contains the tested `codex/core-system-stabilisation` head `cddf5d3`. The Phase 03 branch, `codex/phase-03-product-foundation`, began at that merge with a clean working tree. The repository is still a local single-property PMS. The next delivery should move it to supported .NET 10 LTS and resolve the package advisories before introducing tenancy. See [PR #2](https://github.com/kavinda96/HotelManagementSystem/pull/2) and the [roadmap](ROADMAP.md).

### Existing implementation

| Area | Current evidence |
| --- | --- |
| Build and test layout | `RazorPagesMovie.sln` includes only the net8.0 web project. xUnit is a separate net8.0 project. Playwright is a separate Node package with a Windows LocalDB runner. There is no GitHub Actions workflow in this baseline. |
| Web and business logic | Razor handlers and browser JavaScript manage UI and some writes. `ReservationLifecycle` and `ReservationBookingGuard` centralize serializable status changes and half-open inventory checks. `Billing/Index` still manages several ledger writes, attachments and UI workflows. |
| Persistence | `RazorPagesMovieContext` includes Identity and all business entities and also runs dashboard queries. The single initial migration mostly constrains Identity relationships; booking and billing links need data audits before enforcing business foreign keys. |
| Authorization | Identity with `ApplicationUser`; Admin-only staff provisioning, authenticated PMS operations, and local development bootstrap. Legacy scaffolded account pages still contain managers typed to `IdentityUser`. The Phase 2 audit describes current permission and PII limitations. |
| Configuration and policy | `SysPara` provides global hotel details. `HotelToday()` uses UTC+05:30, the rate worker selects Sri Lanka time, and catalog and checkout logic assume LKR/USD. Settings, tax, timezone and branding lack tenant/property scope and policy history. |
| External operations | Optional SMTP and FX use application configuration. FX uses a process-local timer and updates current catalog amounts. No durable jobs, provider adapters, public booking host, hosted observability or production deployment exist. |
| Frontend | Razor Pages, Bootstrap, locally vendored assets and CDN scripts coexist. The layout loads jQuery 3.5.1, jQuery UI 1.12.1, Bootstrap 5.1.3 and html2pdf 0.9.3 from CDNs. npm audit covers the Playwright package tree only. |

### Prioritized debt register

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

### Baseline checks on the Phase 02 merge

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

### Owner review

Review the diagrams and proposed ADRs against the approved product, especially payment settlement ownership, public API SQL permissions, property-specific configuration and the cutover order. The [testing strategy](TESTING_STRATEGY.md) has exact Windows commands and expected isolation. Re-run the appropriate checks on a disposable LocalDB instance when comparing baselines. Approve the [Phase 04 scope](ROADMAP.md#phase-04-implementation-scope) before implementation.

## Staff UI phases 1 and 2 · verification

See the [page inventory and acceptance checks](DESK_UI_COVERAGE.md). Shared browser fixtures cover responsive controls and staff activity warnings. Authenticated property workflows and SQL-backed regression checks remain open.

## Dashboard and report overview

Keep the room plan on Overview. The desk count buttons switch reservation queues. Staff with housekeeping access can filter assigned active rooms by status and select a room to search the calendar. Select it again to clear the search. The board reflects the loaded hotel data, so refresh after changes elsewhere. Verify with 19 active rooms and with a restricted room assignment.

Business overview in Reports charts finalized sales by checkout date, separated by currency, and stayed room nights over sellable capacity for the selected period. Verify a period with no sales, blocked rooms, mixed currencies and a range over 31 days. The dashboard does not receive these charts or financial totals.

## Phase 3 staff workflow checks

- Calendar and Overview remember compact density and preset spans separately in the browser. Explicit links with dates win. Check hover, keyboard preview, details, billing and full screen. The open room-night count uses visible rooms and excludes past nights, inactive units, stays, blocks and holds. Recheck eligibility and prices in booking.
- Quick booking has a five-step guide. Fields stay on one form for validation and hold recovery. Review shows the existing quoted estimate or calculated source price. Verify negotiated prices, linked inventory, guest details, advance and confirmation in a test property.
- Review the guest directory with linked and inactive stays. Check the billing link as a user with and without billing permission. Verify receipt and invoice output independently of screen styling.
- Ctrl+K opens search with saved favourites. Ctrl+Shift+K opens All pages. Filter pending or cleared notifications by title or description. Check both display modes and narrow screens.

Run the Orchid build and check_shell.py plus node tests/browser/phase3-controls.cjs. Browser fixtures use simulated records. They do not validate live prices, financial transactions or property permissions.

## Staff UI phase 4 · English and Sinhala

In All pages → Property settings → Workspace language, the owner or an active Manager can select English or සිංහල. Managers without general settings access see only the language form. The server checks membership, role, hotel and revision again on save. StaffControl stores DeskLanguage in the existing property document. No schema migration is needed. Existing documents default to English. Reload to apply the change or select English to revert.

Sign-in uses Staff:SignInHotelCode or a single unambiguous property. Ambiguous sign-in pages use English. Staff views share Languages/si.json with the Orchid bundle. Rebuild Orchid after pulling. The bundled Noto Sans Sinhala font is distributed under the included SIL OFL. Keep user data, identifiers, posted values and accounting formats separate from translated UI labels.

Acceptance on a disposable SQL database is pending. Verify a manager can change language but cannot edit unrelated settings, another staff session picks up the change on reload, another hotel stays unchanged, and stale, unauthorized and cross-property submissions fail. Check sign-in, two-factor verification, navigation, a reservation and billing in both languages. Review Sinhala wording with hotel staff. Missing labels, some help, errors and dynamic controls remain English. Guest websites and outbound correspondence do not inherit this staff preference.

### Staff UI phase 4.1 · localization review

Run `python orchid/check_language.py` to check literal translation keys in staff Razor, TypeScript and JavaScript. Add `--review` to list possible remaining English markup. The list includes currency codes, options with implicit submission values, and content outside the staff UI. It does not detect every dynamic string. Preserve submitted values when translating options.

The staff catalog now covers more billing, finance, inventory and rate plan controls, notification search, availability and booking validation. The browser fixture checks Sinhala notification filtering, reservation confirmation and unchanged example record text at phone and desktop widths. Tests cover rejected property changes and document serialization. These checks leave live SQL persistence, cross-hotel sessions, remaining English prompts and native speaker review open.

### Staff UI phase 4.2 · grid pagination and theme review

A source scan of 151 Razor views found 28 table definitions. Seven retain their server paging via `data-server-pages`. Twenty use automatic local paging in the shared staff layout. The reservation edit form uses a presentation table and stays together. The dashboard room board pages its filtered results in React. Calendar rows page by room with matching type headers. Staff lists and dynamically inserted records can opt in with `data-page-row` on each sibling item, and `data-page-secondary` for a second independent list under the same parent. Use `data-line-detail` for a supporting table row that should stay with its preceding record.

Local paging defaults to ten records. Sets of five or fewer hide the controls. The size menu offers 5, 10, 25, 50 and 100. Page changes preserve submitted values, filters, totals and edits. Print shows all loaded, unfiltered-out records. Local paging does not fetch records beyond an existing server limit. Use existing server pagination for large datasets.

Run `CHROMIUM_PATH=/usr/bin/chromium node tests/browser/grid-pages.cjs` after the frontend build. The fixture tests phone, tablet and desktop widths in both languages, editing, validation, grouped rows, dynamic replacement, independent lists and print. Check real sessions for permission-specific data, calendar navigation, financial documents and customized themes before rollout. English instructions and dynamic strings remain under review. The language audit covers literal keys and cannot certify complete translation or native wording.

## UI Phase 4.3 · front desk

Owners can set a hotel logo and dashboard greeting in Property settings. Check that the header, invoice and receipt show the correct property logo and that switching properties isolates branding and grid preferences. Alt+Q opens quick actions. Confirm available destinations for each staff role. Check calendar availability with filters, room board paging, the reservation timeline, and access to the bill summary on mobile. The dashboard retains its room plan and omits revenue. Room reassignment by dragging remains separate.

The frontend and .NET builds passed. The language check covered 874 catalogue entries. Targeted Chromium fixtures covered English and Sinhala controls and dashboard interactions at narrow and wide widths. Of 262 .NET tests, 252 passed and 10 were skipped. Live SQL Server, authenticated property switching and printed output still need verification before release.

### Compact billing header

Keep the stay identity and payment balance above the tabs. Check that guest documents expand inline, all tabs remain reachable on narrow screens, and the timeline still reflects the reservation state. Chromium fixture checks at 320, 390, 768 and 1440 pixels passed with English and Sinhala labels. Authenticated checkout and document generation remain live acceptance checks.

## Smart calendar · Phase 5 UI

The shared calendar and dashboard use the existing property-scoped move and departure handlers. Dragging identifies a destination room only. A drop opens a GET review with the displayed revision and never changes dates or writes inventory. A confirmed move affects one selected assignment. Same-type moves and eligible complimentary transfers preserve charges. The existing move transaction rechecks inventory and revision and records the change. Click or right-click a stay to reach the accessible room editor, departure review or billing history. Departure review applies to all rooms on an eligible direct Standard reservation and requires a manager with amendment permission. Review the signed difference before accepting.

While visible, property calendars poll the current authenticated page every 30 seconds. Idle calendars reload on change. Dashboards and busy calendars offer refresh instead. A failed check prompts a manual refresh. This uses full-page reads, so measure load before enabling many concurrent desks.

Verified the build, 252 .NET passes with 10 skips, language catalogue, browser phase3-controls and smart-calendar fixtures. Before release, use a disposable SQL Server hotel and two authenticated sessions. Race two moves into one room and verify only one commits. Retry an old revision, a locked assignment, an unauthorized move, a foreign property id and a blocked night. Check the remaining rooms and original amounts after a transfer, verify actor and revision in history, then shorten and extend a direct Standard booking and compare both quotes. Verify the second calendar updates without losing an open review. These live checks remain pending.

### Room move conflict feedback

The move review carries source, destination and transfer labels in its view model. Browser conflict responses retain HTTP 409 and show the booking-specific rejection with a link to reload eligible rooms. Non-document responses retain their prior format. The move transaction still validates the original revision, occupancy, availability and inventory claims. Test with one valid move and a second browser attempting a stale confirmation. Verify a failed move leaves the original assignment intact. The reported local rejection cannot be identified from the previous generic error screen alone.

### Room change review layout

Calendar moves compare room numbers, type codes and adult and child limits alongside reservation dates and the unchanged price in the accepted currency. Confirm through the existing move handler. Check both languages, consent for transfers and navigation back to the room picker. Browser fixtures fit 320, 390, 820 and 1440 pixel widths. Live SQL confirmation remains unverified.

### Smart calendar — departure changes

- Dashboard and calendar reservation drawers offer Extend stay and Shorten stay alongside room changes and history. Managers review a fresh quote before applying a change. Existing retained nights keep their recorded prices.
- Named partner warnings require a reference or reason and partner pricing permission. Partner changes create a manual channel follow-up. Staff must separately update the external booking and handle any fees or refunds.
- Added nights record the payer. Guest checkout excludes partner and complimentary nights. Complimentary extensions require free pricing permission and approval. Guest-paid extensions cannot reuse partner-only plans.
- Verify on SQL Server before rollout with direct and agency stays, mixed payers at checkout, room conflicts, concurrent edits and channel follow-up. Linked inventory, discounted bookings and unsupported legacy configurations remain restricted.

### Partner extension totals

- On a partner booking, partner payment requires an agreed total in the existing booking currency. Guest payment offers published pricing or an agreed total. Agreed totals use negotiated pricing and applicable discount or increase permissions.
- Acceptance example: adding three equal nights for USD 100 allocates USD 33.33, 33.34 and 33.33 using cumulative proportional rounding. Existing nights stay unchanged. Only guest-paid additions increase guest charges.
- Review the payer, method, dates and total before confirmation. Editing requires another review. The reservation revision records the method and agreed amount. Existing availability, source and plan checks still apply.

### Direct stay extensions

- Direct guest extensions default to published pricing. Staff with negotiated pricing permission can enter an agreed total for added nights only, subject to discount and increase permissions. No partner reference is needed.
- Verify that the original room charges plus the selected extension appear on the guest bill. Shortening and complimentary stays skip the price selector.

## Orchid reservation actions

Open an active reservation from a scoped list, room plan, dashboard queue, guest visit or search result. The shared panel reads the current property and reservation again on every open. The Actions menu also opens from billing and stay details. Review forms remain the authority for changes and payments. Released stays require cancellation access and offer history without active-stay actions. Unconverted holds, cancellation approval and owner recovery keep their dedicated screens.

Acceptance checks cover the two-room summary, date review, keyboard dismissal, finalized billing access, role checks and a mismatched hotel request. Classic views retain the original panels.

The shared drawer and calendar no longer offer Stay details. Existing /Reserve/Details links redirect to Reservations and open the scoped Orchid drawer.
