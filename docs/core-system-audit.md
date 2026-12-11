# Phase 2 technical audit

The application is a .NET 8 Razor Pages monolith with ASP.NET Core Identity, EF Core and SQL Server. The existing page and database architecture is suitable for stabilisation. The review focused on the production paths for room inventory, reservations, billing, availability, the calendar and staff administration. The priorities below reflect impact on guest records, room inventory, money and access.

## Prioritised findings

| Priority | Finding | Phase 2 disposition |
| --- | --- | --- |
| Critical | Billing handlers accepted repeated or out-of-order check-ins, checkouts and finalization. Duplicate checkout could create duplicate charges. | Enforced a server-side transition matrix and placed each operation and its dependent writes inside one serializable transaction. |
| Critical | A prototype endpoint bypassed antiforgery and changed checkout dates without updating room assignments or checking booking conflicts. | Routed the old page to the regular reservation editor and removed its independent write handler. |
| High | Cancellation could change checked-in, checked-out or finalized records and did not coordinate with other transitions. | Restricted cancellation to pending bookings and invalidated active assignments atomically. |
| High | Availability, dashboards and calendar cells disagreed about checkout day, inactive rooms and historical rows. | Shared half-open booking queries across search and validation. Corrected calendar boundaries and separated physical occupancy from nightly inventory. |
| High | Some beverage maintenance pages had no authorization. Staff could create more accounts, and User Management requested the wrong Identity user type. | Require authentication for beverage maintenance. Limit staff provisioning and deletion to administrators. The provisioning flow keeps the administrator signed in. |
| High | Billing trusted posted invoice fields and menu prices. Notes trusted posted author IDs. Finalized bills still accepted writes through individual handlers. | Build bill records from selected input and authoritative prices, use authenticated note authors, and check reservation state for all ledger writes. |
| High | The reservation lists injected guest data into JavaScript arguments. | Render guest fields in HTML-encoded attributes and pass them from the DOM. Apply no-store to authenticated responses. |
| High | Room deletion could orphan historical room assignments. The database has no foreign keys for several business relationships. | Reject deletion of any room with assignment history. Proposed constraints below require a separate data-quality pass. |
| Medium | Raw charge and finalization SQL duplicated business rules and recomputed amounts from current room prices. | Compute checkout charges once, save per-room prices and posted adjustments, and finalize from the active ledger. A booking-time rate snapshot still needs product decisions. |
| Medium | Calendar range was unbounded; reservation and dashboard queries mixed client time, UTC and date casts. | Bound calendar ranges to 93 days and use the existing Sri Lankan business date for core daily reporting and check-in. |
| Medium | Scaffolded Identity account recovery and profile pages use inconsistent Identity types and email services. Password and staff governance remain basic. | Enabled login lockout and fixed runtime types for the administration workflow. Review and test account recovery, staff deactivation, MFA and permission separation before wider rollout. |
| Medium | Invoice email accepts a browser-generated PDF and historical SMTP and exchange-rate secrets may exist in Git history. | Bound PDF size and require a finalized valid reservation before sending. Keep runtime configuration out of Git and rotate previously committed credentials. Server-generated invoices and delivery audit remain follow-up work. |
| Medium | Razor Pages and scripts contain duplicated status logic, commented legacy paths, modal helpers and repeated queries. | Removed duplicate billing SQL and the alternate reservation mutation. Consolidate repeated view rules and paginate large screens in follow-up work. |

## Database and concurrency review

Identity tables have their scaffolded keys and indexes. Business rows have primary keys, while reservation-to-room, reservation-to-ledger and reservation-to-note links are mostly integer fields without database constraints. Legacy active flags and comma-delimited room IDs coexist with normalized room-assignment rows. The new operations use assignments as the source for conflicts, occupancy and room charges. Serializable transactions coordinate app writers. Existing external writers must follow the same rules until database constraints exist.

Recommended follow-up order:

1. Run a read-only audit on a disposable copy for orphaned assignments, duplicate active room rows, overlapping active stays, missing invoice references, inconsistent status, duplicate checkout entries and stale room strings. Resolve discrepancies with the owner before adding constraints.
2. Add measured nonclustered indexes for booking paths, starting with room assignments by room/status/date and reservation/status. Consider billing by invoice/status and reservation status/validity/date. Compare actual SQL Server plans and lock contention on representative data.
3. Add non-cascading foreign keys after reconciling historical rows. Confirm whether nullable invoice references and unassigned reservations are intentional. Introduce status/check constraints and a filtered uniqueness rule for active reservation-room assignments after verifying legacy data.
4. Add stable ledger transaction kinds and unique lifecycle posting identities. Support documented reversals and idempotency keys for ordinary POS submissions. Serializing checkout protects the app transition, while ordinary repeat charge submissions still represent separate ledger entries.
5. Introduce explicit booking-time price snapshots and an auditable policy for early departure, extensions and currency conversion. Phase 2 preserves planned-night billing and captures rates at checkout.

There are no schema changes or data rewrites in this PR. The existing development migration remains the initialization path for new databases.

## Operational and feature follow-up

- Front-desk staff remain authenticated users with access to hotel operations, including guest details and billing. Define separate cashier, front desk, configuration and reporting permissions before wider rollout. Add access auditing, purpose-based guest data visibility and retention controls.
- The calendar displays assigned stay history, shortened when a completed stay has a recorded early checkout. Booked and checked-in stays block nightly inventory. Checked-in rooms remain physically occupied until checkout and prevent another check-in even if the expected checkout date has passed. An overdue workflow and configurable hotel timezone should be considered separately.
- Review account recovery and lockout recovery on Windows. Review app dependency advisories, frontend CDN dependencies, SMTP delivery, exchange-rate failure handling and EF precision warnings in a separate maintenance pass.
- Confirm browser behavior for all billing forms, PDF/email and modal interactions on the Windows development database. End-to-end HTTP authorization and concurrent write validation require that database.
