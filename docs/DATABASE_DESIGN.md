# Database design

## [07D delivery gates](PHASE_07D_IMPLEMENTATION_PLAN.md)

The SQL-only ReservationFoundation migration adds CommercialBookings and CommercialVersions, ReservationLines and ReservationLineVersions, ReservationLineAssignments, ReservationLineNights, ReservationPartySlots and ReservationGuestNights. Composite scope and booking keys tie each version to its original revision. Unique slot per service date prevents double allocation. Unknown historical evidence stays unknown. EF model snapshot is unchanged. Use migrations for setup.

## Phase 07C · integrated

TypeRates and UnitRecords are append-only with property, code, version, actor, UTC and JSON payload. Code holds a stable type key for tariffs or the server-resolved Room.Id text for unit records. Application checks resolve scoped operational references before publication. The unique scoped version index rejects competing revisions. Existing Room.Price, Room.PriceUSD, InventoryProducts.USD/LKR and Seasons are retained read-only for reconciliation. RoomReservationcs.roomPrice is historical contract data. Revisions hold authoritative nightly amounts. See the upgrade runbook before applying the additive migration.

[Decision](adr/0009-type-pricing.md) · [Pricing and upgrade runbook](PHASE_07C_RATE_PLANS.md)

## Historical schema before Phase 05

The single `RazorPagesMovieContext` uses SQL Server and Identity. The restored `InitialCreate` migration and model snapshot defined the original baseline. Its foreign keys and secondary indexes are largely for Identity. Verify actual deployed definitions before onboarding an existing database. Operational links such as `RoomReservationcs.ResevationId`, `Bill.InvoiceNo`, note IDs, and third-party references lack the same constraints. Reservations duplicate room IDs and numbers in comma-separated strings. Integer status and validity flags, nullable fields, keyless `RoomChargeResult`, checkout-time prices, and ambiguous `SecondaryUserId` audit references need reconciliation. Preserve existing invoice totals.

## Tenant and property ownership

- **Tenant** is the subscribed business. **Hotel** is a property owned by one tenant. **User** is a global Identity account. **Membership** grants an active account tenant or property scope. Role and permission assignments attach to membership, with explicit allowed scope and revocation.
- Operational rows carry required tenant and hotel IDs once migrated. Tenant-level records such as subscriptions omit hotel scope and have separate access contracts. A guest begins property-scoped; tenant-wide guest sharing requires a later product and privacy decision.
- Keep existing integer IDs during expansion. Add alternate keys such as `(TenantId, HotelId, ReservationId)` and composite foreign keys from assignments, notes and folios. Hotel references must prove `(TenantId, HotelId)`. Prevent cross-property links even where identifiers happen to coincide; choose restrictive deletes.
- Scope unique values to their owners, for example `(TenantId, HotelId, RoomNo)` and invoice sequence or external booking reference within the correct property/merchant/provider scope. Review collation and normalization. Use filtered unique active assignment constraints where applicable; uniqueness of assignment rows alone cannot exclude overlapping intervals.
- Every read, projection, write, bulk operation, export, job, cache key and blob reference carries verified scope. Use explicit query predicates plus EF filters as defense in depth. Intercept tracked saves to validate ownership; review raw SQL, `IgnoreQueryFilters`, bulk APIs and connection-level access independently. Cross-property reporting requires explicit authorized property sets.
- Keep storage routing behind a tenant placement abstraction. Shared Azure SQL is the initial target; dedicated databases can follow without changing user-visible IDs. Use least privilege and consider SQL Row-Level Security only after validating connection pooling and administrative operations.

## Booking and money

Keep `[arrival, departure)` local-date intervals and independent physical occupancy. Measure serializable writes and deadlocks on real SQL Server. Add property-prefixed indexes for room/night conflict searches, assignment status, reservation dates, and invoice ledger queries. Consider per-room/night claims with a unique composite key if load or public holds warrant it. One transaction must acquire or release inventory and persist the corresponding booking or hold. Use row versions for ordinary edits where applicable.

Persist a booking-time quote snapshot per room/night with currency, rate and policy versions, tax/service breakdown, FX and rounding inputs, and accepted total. Use separate decimal precision for monetary amounts and rates, for example `decimal(19,4)` for internal amounts and `decimal(19,8)` for FX subject to range analysis. Round at documented posting boundaries using the currency's minor-unit rules. Do not mix currencies in one aggregate without explicit conversion. Track event UTC separately from local dates and business periods. Corrections after posting use attributable reversals or adjustments with UTC, actor, reason, and correlation ID.

## Historical migration approach for Phase 05

1. Audit a disposable copy for orphans, duplicate active room rows, overlap, inconsistent flags and ledger references. Keep counts and unresolved exceptions visible.
2. Review a baseline and recovery plan, add nullable scope columns and keys additively, and seed a configurable initial tenant and property. Backfill in bounded, restartable batches using verified provenance. Resolve orphan rows with owner guidance.
3. Validate parity and scope on representative copies, add constraints and indexes after data repair, and make scope required after compatible code is deployed. Rehearse tested restore and forward recovery before rollout.
4. Run cross-scope negative tests for GET, mutations, direct foreign-key violations, jobs, exports, and provider callbacks on SQL Server. Introduce real tenant access only after all applicable data paths pass.

Phase 03 performs no migration or data rewrite.

For the initial Phase 05 read-only checklist, SQL audit, and migration review gates, see [Phase 05 data audit and migration plan](PHASE_05_DATA_AUDIT.md).

## V2 schema review and target

Observed on integration through EnforcePropertyLinks. PropertyOwnershipModel configures tenants, hotels, memberships and nullable paired shadow keys on ten operational types. Scoped filters and tracked-write checks in RazorPagesMovieContext depend on resolved context. Inspect migration SQL as well as the snapshot and actual constraint trust before relying on enforcement. The unmerged CommercialInventory adds holds, seasons and revisions. Its labels use SysPara and room tokens. Preserve those source keys for backfill.

### Logical records to introduce

Each property row below carries TenantId and HotelId with scoped alternate keys and composite relationships. Store UTC instants, local service dates and a separate open business date. Use rowversion for mutable commands. Retire referenced records and version effective terms. Avoid cascading deletion of history.

| Aggregate | Keys and data | Enforcement |
|---|---|---|
| Accommodation | Type(code, name, capacity), Unit(number, type), Resource(parent, bed), ProductLeaf(product, leaf, validity) | Normalised codes and numbers unique per property. Reject cycles, overlapping definitions and remapping sold dates. |
| Supply | ResourceNight(leaf, date), Allocation(unitStay, interval, provisional), Hold(expiry, state) | Unique active occupancy per scoped leaf/night. Index property/date/type and expiry/state. Never duplicate occupancy on hold conversion. |
| Demand | Booking, StayUnit, Assignment, Block, Pickup, Revision | Distinguish booked type from assigned unit. Store occupancy per stay unit. Link original and amended revisions. Release block capacity only once. |
| Terms | PlanVersion, Restriction, QuoteNight, SoldNight | Preserve label, currency, nightly base, occupancy, tax components, discounts, commission, FX source, policy text/version and rounding. Index stay/revision/date. |
| People | Guest, StayGuest, Organisation, Agreement, Registration, Consent | Scope identifiers and relationship roles. Encrypt sensitive details. Store profile corrections independently of statutory snapshots. |
| Finance | Folio, Journal, Line, Tender, AllocationOfFunds, Shift, Close, Invoice, ARItem | Unique scoped source operation, invoice series/number and close date. Reversals reference originals. Separate recognition from cash receipt. |
| Reliability | CommandReceipt, Inbox, Outbox, JobLease, ReconciliationCase | Unique scoped command key and provider/merchant/event. Index due time, state and lease expiry. Limit payload retention. |

Lock relevant property/resource/date ranges in stable order under a serializable transaction or equivalent tested SQL locking. Recheck occupancy after waits. Resolve expired holds atomically using server time. Enforce unique occupied slots as a final guard. Bound retries on deadlock with the same request key. Measure slot growth and lock escalation on long stays. Partition or archive closed history only after profiling.

### Finance contract for R08

Use decimal amounts, explicit ISO currency, high precision intermediate rates and approved minor-unit rounding per tax jurisdiction. Assign residual minor units deterministically. Example for a currency with two decimals, gross 110 including 10% tax yields revenue 100 and tax 10. Debit guest receivable 110 and credit the two components. A deposit first credits a liability. Applying it debits that liability and credits the receivable. Never recognise revenue twice. Balance transaction and functional books with explicit FX differences. Freeze closed periods and reverse with dated compensating entries.

Order close by business date. Resolve arrivals and departures, post eligible nights once, reconcile cash, deposits, transfers and aged debt, require supervisor disposition of variances, commit close and open the next date once. Rebuild reports from postings and snapshots. Test interruption after each step.

## Phase 07D · commercial reservations

CommercialDesk adds DeskPolicies, DeskQuotes, DeskDecisions and DeskClaims. Composite tenant and hotel keys scope each row. Allocated evidence identifies explicit nightly guest slots. Prior Unknown and SingleLine values retain their meanings.

[Review gates and operator instructions](PHASE_07D_IMPLEMENTATION_PLAN.md)
