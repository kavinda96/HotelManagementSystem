# Phase 07D · Commercial reservations

Owner approved architecture, staged release. Integration baseline c9e41cd. D2–D7 are under review on top of D1. The [20-phase roadmap](ROADMAP.md) stays in force. Every increment needs a focused branch, PR, Windows evidence and owner review before promotion.

## D1 · How to review

A commercial booking references the existing reservation and its booking customer. A new scoped desk sale receives a stable BookingId. Each ordinary sold unit receives a LineId. One linked product uses one line even when its accepted component set includes many rooms. Versions refer to the precise Revisions.Id, actor, time, action and protected JSON contract. Assignment rows describe the resources in that historical version and never imply current availability. Read latest version for current terms and use existing inventory checks for saleability.

Party slots are anonymous and revision-local. The customer need not stay. Accepted plan composition supplies ages only where evidenced. A new single-line sale assigns the party to that line each night. Old multi-unit sales retain unknown distribution. Builder sales persist the exact slots on each night. Never infer one adult per room. A calendar day belongs to [arrival, departure). Line gross, included tax and supplement are sums of the component nights. Included tax and supplements are already in gross. Use source revisions for detailed breakdown, rate versions, agency and booking adjustments. These records do not post a charge.

In a disposable scoped installation create a two-night Standard sale, then a separate two-room sale and a linked buyout. Expect 1, 2 and 1 commercial lines respectively. Check a BB child quotation with two adults and one age eight. Use Move to change rooms within type. Confirm unchanged line ID and accepted amounts across both versions. Inspect history and repeat checkout to ensure no second charge. Old bookings retain their existing paths. No new menu or public API. The builder extends this baseline with protected type allocations and opt-in manager exceptions.

## Builder acceptance

1. Open Accommodation → Occupancy policies. Select a type, review its adult and child limits, set normal and approved physical totals, supervision, equipment limits, nightly charges and evidence. Enable only specifically permitted exceptions. Publish and check the new version. Confirm a stale tab cannot republish. New builder types start with an adult-only total ceiling until reviewed.
2. In Create Reservation open the builder. Compare four adults for three nights with two available doubles and a two-room preference. At USD 35 per night each the expected gross is USD 210 before any extra charges. Select a combination, pin one room, distribute guests, inspect both lines and try duplicate slots. Then build the same stay manually. Choose different eligible plans and verify the separate policy text and charges.
3. Price-only quotes ignore occupied rooms and holds but still check mapped, sellable equipment and maintenance. They cannot be converted. Uncheck price only and review again. Quotes expire in 15 minutes. A successful hold protects all rooms for ten minutes. A changed quote requires renewed acceptance. Test release and expiration from another session.
4. Where authorised, request one commercial exception per rule with a reason. In Review exception requests have a property manager approve or reject. Recheck the amount with required supplements. Try the same operation as desk staff, exceed the physical maximum and change the party after approval. Each must prevent reuse.
5. Confirm with synthetic lead details. Repeat the same conversion after a lost response. Expect one booking, stable line IDs and one nightly slot per person. Check billing history, move only a provisional line within type, cancel and verify release. Check in and settle a separate stay. Reconcile the accepted gross before finalisation.

## Implementation limits and measurement

All builder lines span the same half-open stay. A continuous provisional unit is protected immediately at hold. Exact units cannot move. Under Move, staff may transfer a provisional line to a suitable vacant same-type unit or use Confirm assignment to lock its existing room. Check the room number and the new ConfirmAssignment revision. Locking is one-way. Stale, occupied or conflicted instructions must fail. Existing reservations retain their agreed prices. Historical revisions without saved numbers display current catalogue labels. No automatic splitting or reshuffling of other guests. For direct adult-only standard stays, expand Individual beds and exclusive groups to compare single linked offers. Quick booking rechecks the selected product and current amounts. Verify resource overlap again on hold and confirmation. The builder does not combine independent bed products and groups. Old unmapped quick sales retain compatibility. Confirm type evidence before cutover. Approvals use the existing property manager authority and support occupancy with equipment, stay length, lead and calendar closures. Enable independent manager review to prohibit self-approval. Negotiated agreement pricing and waivers are outside this release.

Search enumerates type and party distributions with deterministic ranking, scoped in-memory rate data and ten results per page (up to three pages). The default traversal stops at 10,000 nodes or 2.5 seconds. A placement stops after 20,000 attempts. Incomplete results do not establish optimality or exhaustion. The timing test excludes database and network latency. Measure dense hotel data, simultaneous clerks, SQL waits and tail latency separately. Nearby ranking uses recorded building, wing and floor, with unknown locations ranked last. It does not guarantee adjacency. Property ranking sums the published type priorities, lower first. Preferred room is a soft preference, unlike a guaranteed exact selection. A scoped booking handler and its reference can be captured without applying a negotiated discount. Paging rechecks the party, tariff and plan identities, occupancy versions and available units. A changed search requires a fresh comparison. Configure DeskSearch:Milliseconds (100–3000) and DeskSearch:Nodes (100–50000) to tune the default search budget. Mixed linked product combinations remain open.

## Operator runbook · LocalDB only

Use Developer PowerShell in RazorPagesMovie. Stop all writers. Verify the integration baseline, database name, connection and migration history. These instructions assume HotelBlueSkyDev on (localdb)\MSSQLLocalDB through 20261214081500_TypePricing. Earlier installations need the separate reviewed cutovers. Protect private reports and backups outside git.

```powershell
git fetch origin
git switch codex/phase-07d-commercial-reservations
git pull --ff-only
dotnet tool restore
dotnet ef dbcontext info
dotnet ef migrations list
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File ../scripts/database/07d1-preview.ps1
dotnet ef migrations script 20261214081500_TypePricing 20261215120000_CommercialDesk --output "$env:TEMP\Keeper-07D.sql"
dotnet run --project ../tools/LocalDbAudit -- HotelBlueSkyDev --catalogue-rehearsal
```

Review private classifications, date anomalies, active and historical assignments, unknown distributions, product membership, scope and monetary controls. Resolve unscoped or inconsistent records separately. No price selection or guest inference is authorised. Inspect generated SQL including index build time and locks. Rehearsal works on disposable copies, repeats upgrade and checks independent restore. Keep a separate COPY_ONLY backup with CHECKSUM, verify it and test independent restoration. Rehearsal copies do not replace this backup.

Only with owner cutover approval on the verified target, run

```powershell
dotnet ef database update 20261215120000_CommercialDesk
dotnet ef migrations list
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File ../scripts/database/07d1-preview.ps1
```

The preview filename keeps the D1 prefix for compatibility. On a fresh transition expect zero policy, decision, quote and claim rows and no allocation mismatches. If already at D1, generate SQL starting at 20261215090000_ReservationFoundation. Compare the two private reports by property and booking, currency, assignment and ledger controls. Mixed-currency sums are checksums only. Expect missing scoped headers to be zero. Time-dependent active counts may decrease as holds expire. The migration does not backfill line versions, guest allocations or financial transactions. Historical review remains required before enabling pooled operations. If controls disagree, keep writes stopped, retain both databases, restore the pre-change backup separately and verify its matching build. Reconcile any intervening activity before switching. No destructive Down. An older writer on the upgraded database would create gaps.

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

## Competitive planning boundary

The [delivery plan](COMPETITIVE_PHASE_PLAN.md) maps proposed extensions to existing owners. Preserve overnight inventory, linked-resource contention tests, accepted terms and exact allocations. Before offering shorter stays, prove interval conflicts across every writer. Keep postponement disabled until Finance can reconcile retained credit. These conditional features do not reopen completed gates.
