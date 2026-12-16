# Phase 07 implementation plan · R07 / G07

07A, 07B and [07C](PHASE_07C_RATE_PLANS.md) are integrated. Follow the [07D increments and release gates](PHASE_07D_IMPLEMENTATION_PLAN.md). Verify [ADR 0009](adr/0009-type-pricing.md) and reconciliation before pooled inventory. Type quotes do not hold or assign rooms.

## 07A · Establish a trustworthy catalogue

1. Compare the nine branch commits with the accepted integration head. Record the specific changes, migration IDs and matching binaries for a clean Phase 6 installation and an already-upgraded Phase 7 copy. Protect existing holds, snapshots, session return paths and invoice retry tests. Resolve competing documentation in favour of the reviewed roadmap. Review application changes separately.
2. Inventory Room.RoomType tokens, property SysPara labels, blank/duplicate codes, whitespace, case and leading zeros. Produce a per-property dry-run mapping with counts, conflicts and price exceptions. Do not copy another hotel's catalogue or infer occupancy from beds. Unresolved units remain on their existing safe path and outside pooled sales.
3. Define scoped AccommodationType, Unit and bed identities, display names, codes, capacity by adult/child, bed layout, amenities, accessibility features, active dates and retirement. Support type defaults and unit overrides with explicit provenance. Introduce nullable references first, scoped keys and migration audit. Keep old readers and sold terms intact. See [schema](DATABASE_DESIGN.md).
4. Expose list, preview, create, edit and retire commands through manager-authorised application services. Use optimistic versions and idempotent batch creation. Return field errors per row. A conflict aborts the entire batch. Deny retirement that strands inventory. Provide desk read-only search. Keep Razor until 09.
5. On disposable fixtures compare both upgrade paths, run mapping twice, reconcile room IDs, assignments, active holds, night totals, taxes and invoices, restore and compare again. Prove stale edits, foreign references and duplicate codes fail. Same code in another hotel succeeds. Renaming leaves historical display snapshots unchanged. Capture evidence for owner review.

Exit with a reviewed data dictionary, mapping report, tested compatibility switch, two-property fixtures, API examples and restore record. No repricing, pooled sales, payment adapter or UI rewrite in A. Roll back by disabling new writes, draining pending commands, checking legacy representation and restoring the last compatible reader. If reconciliation fails freeze writes and follow the approved restore procedure.

## Remaining increments

| ID | Depends | Deliverable | Exit case |
|---|---|---|---|
| 07B | A | Physical resources, sellable types, exclusive bundles and dated blocks | A villa and a child room racing for the same night cannot both win. A private dorm conflicts with a bed in either direction. Reject cycles and duplicate leaves. |
| 07C | A,B | Central type calendars, consolidated accommodation operations, explicit eligible types, absolute and derived versioned plans, seasonal overrides, occupancy supplements, child bands, meal inclusions, cancellation/deposit terms and restrictions | Compare a mixed-season stay with manual totals. Enforce minimum/maximum stay, closed arrival/departure, stop-sell and lead time. A stale offer needs reconfirmation. |
| 07D | B,C | Shared quote, expiring hold, allocation and confirmation commands for type and exact sales | Two desks contend for the last room. Exactly one succeeds. Expiry versus confirmation has one terminal outcome. No partial multi-unit sale. |
| 07E | D | Amendments, partial cancellation, no-show, extensions, moves, early arrival, group blocks, company and agent contracts | Release unused block at cutoff, count pickup once, preserve commission basis, reject failed moves atomically and retain original rates on unchanged nights. |
| 07F | A,D | Property guest profiles, duplicate review, party members, registration, contact preferences and stay links | Match suggestions require confirmation. Prevent cross-property search, audit merge and correction, keep guest names out of diagnostic logs. |
| 07G | D,E,F | Assignment, arrivals and departures, dirty/clean/inspected queue and outages | Require a ready unit at arrival. Checkout creates cleaning work once. Maintenance blocks sale, reopening requires authority. An unassigned booking consumes capacity exactly once. |
| 07H | A–G | Reconciliation, operational reports, contract and regression suite | Explain arrivals, departures, room nights and gaps by business date. Replay interruptions and reconcile sold units and snapshots with Phase 8 inputs. |

Verify linked-resource conflicts with synthetic inventory before pilot. Keep advanced bed and buyout sales disabled until their own gates pass. During A, investigate provider eligibility and data contracts without connecting accounts. Capture pricing and policy decisions in the [backlog](PRODUCT_BACKLOG.md).

## Phase 07D · commercial reservations

07D follows type pricing. Consolidated review covers policy, search, provisional assignment, protected conversion, staff UX and rehearsal. Independent operational amendments remain in 07E and 07G.

[Review gates and operator instructions](PHASE_07D_IMPLEMENTATION_PLAN.md)

## Operations review

[Phase 7 operations and upgrade checks](PHASE_07_OPERATIONS.md) covers the follow-up work on mixed bookings, guest registration, group holds, agreements, housekeeping and day controls. Keep the release gate open until the remaining acceptance items are cleared.

## Competitive planning boundary

The [delivery plan](COMPETITIVE_PHASE_PLAN.md) maps proposed extensions to existing owners. Preserve overnight inventory, linked-resource contention tests, accepted terms and exact allocations. Before offering shorter stays, prove interval conflicts across every writer. Keep postponement disabled until Finance can reconcile retained credit. These conditional features do not reopen completed gates.
