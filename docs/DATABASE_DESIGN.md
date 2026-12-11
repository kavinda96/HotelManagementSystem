# Database design

## Existing schema

The single `RazorPagesMovieContext` uses SQL Server and Identity. The restored `InitialCreate` migration and model snapshot define the present baseline. Its foreign keys and secondary indexes are largely for Identity. Verify actual deployed definitions before onboarding an existing database. Operational links such as `RoomReservationcs.ResevationId`, `Bill.InvoiceNo`, note IDs, and third-party references lack the same constraints. Reservations duplicate room IDs and numbers in comma-separated strings. Integer status and validity flags, nullable fields, keyless `RoomChargeResult`, checkout-time prices, and ambiguous `SecondaryUserId` audit references need reconciliation. Preserve existing invoice totals.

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

## Migration approach for Phase 05

1. Audit a disposable copy for orphans, duplicate active room rows, overlap, inconsistent flags and ledger references. Keep counts and unresolved exceptions visible.
2. Review a baseline and recovery plan, add nullable scope columns and keys additively, and seed a configurable initial tenant and property. Backfill in bounded, restartable batches using verified provenance. Resolve orphan rows with owner guidance.
3. Validate parity and scope on representative copies, add constraints and indexes after data repair, and make scope required after compatible code is deployed. Rehearse tested restore and forward recovery before rollout.
4. Run cross-scope negative tests for GET, mutations, direct foreign-key violations, jobs, exports, and provider callbacks on SQL Server. Introduce real tenant access only after all applicable data paths pass.

Phase 03 performs no migration or data rewrite.

For the initial Phase 05 read-only checklist, SQL audit, and migration review gates, see [Phase 05 data audit and migration plan](PHASE_05_DATA_AUDIT.md).
