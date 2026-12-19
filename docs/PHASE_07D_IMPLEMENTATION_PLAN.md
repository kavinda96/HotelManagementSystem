# Phase 07D · Commercial reservations

Owner approved architecture, staged release. Integration baseline c9e41cd. Only D1 is under implementation here. The [20-phase roadmap](ROADMAP.md) stays in force. Every increment needs a focused branch, PR, Windows evidence and owner review before promotion.

## D1 · How to review

A commercial booking references the existing reservation and its booking customer. A new scoped desk sale receives a stable BookingId. Each ordinary sold unit receives a LineId. One linked product uses one line even when its accepted component set includes many rooms. Versions refer to the precise Revisions.Id, actor, time, action and protected JSON contract. Assignment rows describe the resources in that historical version and never imply current availability. Read latest version for current terms and use existing inventory checks for saleability.

Party slots are anonymous and revision-local. The customer need not stay. Accepted plan composition supplies ages only where evidenced. A new single-line sale assigns the party to that line each night. Multiple units retain unknown distribution until explicit allocation is supported. Never infer one adult per room. A calendar day belongs to [arrival, departure). Line gross, included tax and supplement are sums of the component nights. Included tax and supplements are already in gross. Use source revisions for detailed breakdown, rate versions, agency and booking adjustments. These records do not post a charge.

In a disposable scoped installation create a two-night Standard sale, then a separate two-room sale and a linked buyout. Expect 1, 2 and 1 commercial lines respectively. Check a BB child quotation with two adults and one age eight. Use Move to change rooms within type. Confirm unchanged line ID and accepted amounts across both versions. Inspect history and repeat checkout to ensure no second charge. Old bookings retain their existing paths. No new menu or public API. No pooled confirmations or manual exceptions enabled.

## Operator runbook · LocalDB only

Use Developer PowerShell in RazorPagesMovie. Stop all writers. Verify the integration baseline, database name, connection and migration history. These instructions assume HotelBlueSkyDev on (localdb)\MSSQLLocalDB through 20261214081500_TypePricing. Earlier installations need the separate reviewed cutovers. Protect private reports and backups outside git.

```powershell
git fetch origin
git switch codex/phase-07d1-reservation-foundation
git pull --ff-only
dotnet tool restore
dotnet ef dbcontext info
dotnet ef migrations list
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File ../scripts/database/07d1-preview.ps1
dotnet ef migrations script 20261214081500_TypePricing 20261215090000_ReservationFoundation --output "$env:TEMP\Keeper-D1.sql"
dotnet run --project ../tools/LocalDbAudit -- HotelBlueSkyDev --catalogue-rehearsal
```

Review private classifications, date anomalies, active and historical assignments, unknown distributions, product membership, scope and monetary controls. Resolve unscoped or inconsistent records separately. No price selection or guest inference is authorised. Inspect generated SQL including index build time and locks. Rehearsal works on disposable copies, repeats upgrade and checks independent restore. Keep a separate COPY_ONLY backup with CHECKSUM, verify it and test independent restoration. Rehearsal copies do not replace this backup.

Only with owner cutover approval on the verified target, run

```powershell
dotnet ef database update 20261215090000_ReservationFoundation
dotnet ef migrations list
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File ../scripts/database/07d1-preview.ps1
```

Compare the two private reports by property and booking, currency, assignment and ledger controls. Mixed-currency sums are checksums only. Expect missing scoped headers to be zero. Time-dependent active counts may decrease as holds expire. The migration does not backfill line versions, guest allocations or financial transactions. Historical review remains required before enabling pooled operations. If controls disagree, keep writes stopped, retain both databases, restore the pre-change backup separately and verify its matching build. Reconcile any intervening activity before switching. No destructive Down. An older writer on the upgraded database would create gaps.

## Mandatory delivery and acceptance matrix

| Increment | Brief sections | Decision and exit evidence |
|---|---|---|
| D1 | 1, 12–13, 19, 22–23 | [Commercial identity](adr/0010-commercial-lines.md). SQL scope, restore and repeat upgrade, independent line dates in schema, legacy unknowns, one buyout vs multiple lines, accepted price continuity and negative scope tests. |
| D2 | 6–11, 13 | [Occupancy](adr/0012-occupancy-approvals.md). Replace header-only bounds with property limits and system ceilings. Per-night guest completeness, infants, supervision, equipment, hard capacity, evidence-backed permissions, pricing separation and invalidation. |
| D3 | 2–5, 16–17, 20 | [Quotations](adr/0013-commercial-quotes.md). Shared manual and ranked alternatives, independent plans and dates, per-line calculation and immutable quote versions. Four adults can split into two doubles. Filter invalid distributions and deduplicate permutations. |
| D4 | 14–15, 23 | [Claims](adr/0011-pooled-claims.md). Continuous feasible provisional allocations, fragmentation, exact locks, maintenance, expiry and shared leaves. Only then advertise availability-backed alternatives. |
| D5 | 17–19, 23 | Atomically convert complete holds to confirmed lines. Last-unit contention, replay, expiry race, stale quote and approval, all-or-none rollback. No double inventory consumption. |
| D6 | 2–5, 9, 21 | Playwright walk-in, manual type, exact unit and editable recommendations. Preserve entries after failure. Show unallocated counts, per-line status, warning or approval actions, policy and charge breakdown, hold expiry and review. |
| D7 | 20, 22–27 | Full Windows regression, migration reconciliation, SQL contention and latency measurements. Verify data recovery and owner acceptance. Document unmeasured or incomplete coverage. |

D2–D7 must retain all gates in section 24 of the owner brief. D2 validates every create, edit, hold, assignment, transfer, extension and check-in command server-side. Replace fixed hotel offsets with a shared property calendar. D3 accepts adults, child ages, infants, optional quantity, type, physical preferences, meal plan, currency, accessibility, bed, cot, source and agreement references. D5 rechecks approved prices and policies after locks. D6 keeps simple bookings fast. Expose no unverified path through a different handler.

## Release boundaries

07E owns independent amendments, cancellations, extensions, group release and pickup, negotiated agreements, upgrades and guest moves. Preserve unaffected line prices and release only affected claims. 07F links guest slots to profiles with consent. 07G owns physical arrivals, departures, locks and housekeeping. Derive partial statuses from lines and prohibit partial financial operations until postings reconcile. 07H reconciles sold nights, assignments and charges. Phase 08 owns folios, company and guest routing, allocations, discounts, taxes, commissions, reversals, receivables, refunds and night audit. Reference booking, line, service date and source event. Never charge twice.

Phase 09 replaces staff presentation. Phase 10 exposes policy administration. 11–15 reuse the same commands across public booking, websites, payments, distribution and guest services. 16–17 gate production and pilot. 18–20 retain commercial platform, advanced operations and analytics scope.
