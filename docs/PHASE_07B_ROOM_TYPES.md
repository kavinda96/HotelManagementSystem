# Phase 7B · Book by room type

> Historical branch plan. The [V2 implementation plan](PHASE_07_IMPLEMENTATION_PLAN.md) supersedes the milestone labels and release order.

First increment on the Phase 7 branch. Managers can add a comma-separated batch under an existing type. Create and Edit group available numbers by type, bed count and both stay totals. Quantity immediately selects numbered rooms for review and the existing booking transaction checks them. Managers configure names in Property Settings → Room types. New properties start empty. Existing room codes retain their legacy labels until renamed. New types use a generated stable identifier and a property-scoped SysPara entry. Only unused types can be removed. No migration is needed for this increment. Rates and beds are still configured on room batches. A relational catalog with type defaults and guest limits, pooled inventory and deferred assignment remain planned before Phase 8.

## Front desk workflow

1. In Rooms, a manager creates **Deluxe Double** with a code, guest limits, bed configuration, amenities and default USD and LKR rates. Within that type they add **001, 002 and 003** individually or in a batch. Preview duplicates and invalid rows before saving. Preserve leading zeros and allow labels like A-12.
2. Staff enter stay dates, guests per room and quantity. Show types with full-stay availability, nightly prices, included taxes and total in the selected currency. Permit a mix of types. Offer **Assign later** by default and **Choose room** for specific requests.
3. Booking two Deluxe Doubles leaves one available. Show **Deluxe Double × 2 · 2 unassigned** on lists and arrivals. Show unassigned stays in a separate calendar lane. Confirm the type to the guest without promising a number.
4. From arrivals, assign 001 and 003, together or separately. Assignment consumes no additional inventory. Require a ready, available number for every arriving room before check-in. Show conflicts and valid alternatives. Audit changes with actor, time, old and new values and reason. Require manager approval and a disclosed price decision for upgrades.
5. Keep the existing direct room-number workflow. It must see exactly the same inventory as type bookings. Cancellation releases only the affected units. A failed change retains the previous booking and rate.

## Delivery order

### A. Catalog and migration

- Use stable type IDs, property-unique codes and property-unique room numbers. Enforce tenant and property relationships in SQL and authorize every read and write. One physical room belongs to one active type. Retire records with history. Block changes that would strand a future stay or live hold.
- Add nullable relationships first. Preview the existing RoomType text grouped per property. Flag blanks, collisions, inconsistent capacities, different room prices and seasonal exceptions for manager review. Never infer guest limits from bed counts alone. Keep unresolved rooms on the existing numbered path and outside pooled sales.
- Preserve room IDs, assignments, holds, rate versions, invoices and history. Rehearse migration and restore on a disposable copy. Reconcile room counts, booked nights and totals by property and currency before enabling sales. Keep the old text through verification. Disable new type sales during rollback and reconcile outstanding unassigned bookings before reverting readers.

### B. Pricing and inventory

- Store one stay unit per room requested, including the sold type, guest counts, nightly price snapshots and optional confirmed room. Keep a separate internal provisional allocation for each unassigned unit. Never expose provisional numbers as guest promises.
- Require a feasible continuous room for every unit across all nights. Allow rearrangement of provisional allocations while protecting fixed assignments and checked-in stays. If feasibility cannot be established, decline the sale. Exclude blocked rooms and active holds. Use hotel-local arrival inclusive and departure exclusive dates.
- Route exact-number bookings, type bookings, holds, edits, cancellations, early arrivals and outages through the same transactional inventory check. Lock affected inventory in stable order, recheck before commit, handle retries idempotently and reject partial multi-room commits. Convert a hold once. Release expired holds once.
- Sell a consistent type rate with seasonal overrides. Resolve legacy room-specific exceptions before pooling. Snapshot the booked type label, currency, rate version, discount, gross and included tax per night. Preserve unchanged nights on edits. Renumbering or same-type assignment must never reprice a sold night.

### C. Release evidence

Require SQL Server concurrency and isolation tests, browser coverage for both workflows, backup and recovery evidence and owner review before enabling per property.

| Scenario | Expected outcome |
| --- | --- |
| Two desks race for the last Deluxe, one by number and one by type | Exactly one succeeds, including when the winner uses a hold. |
| 001 is fixed on night one and 002 on night two, with no other rooms | A two-night stay is unavailable even though one room is free each night. |
| Two of three rooms booked, then assigned and reassigned | One remains sellable throughout. Same-type changes preserve the invoice. |
| Two rooms requested with only one available, or guest limit exceeded | No partial booking, charge or orphan hold. |
| Hold expires, booking cancels or a guest departs | Capacity returns exactly once for the eligible dates. Same-day turnover requires readiness. |
| Another property uses identical codes and numbers | No cross-property reads, assignments, price changes or inventory leakage. |
| Existing numbered reservation after migration | Original room, nightly amounts, taxes and revision history reconcile. |

## Later milestones

Phase 8 posts the sold nightly snapshots to folios. Phase 9 carries the workflow into the new UI. Phase 10 onboards each property's catalog. Phases 11–12 expose type availability and quotes without internal room numbers. Phase 14 maps provider categories and rate plans to the same inventory. Phase 19 feeds housekeeping readiness and maintenance blocks into assignment.
