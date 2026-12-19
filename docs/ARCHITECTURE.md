# Target architecture

## [07D delivery gates](PHASE_07D_IMPLEMENTATION_PLAN.md)

Keep the booking customer on Reservations. SaveRecord couples a scoped desk revision and the commercial version in one transaction. Current physical workflows remain the inventory authority. See decisions 0010–0013 for the approved transition.

## Phase 07C · integrated

Accommodation owns physical inventory and mapping. Rates and pricing owns immutable calendar and plan versions. TypePricing resolves commercial nights without an allocation. StayBook adds room identity, locks accepted nights and records financial history. UnitTransfer moves eligible pre-arrival allocations transactionally.

[Decision](adr/0009-type-pricing.md) · [Pricing and upgrade runbook](PHASE_07C_RATE_PLANS.md)

The current host is `RazorPagesMovie`, a .NET 10 Razor Pages project. `Program.cs` wires Identity, EF SQL Server, development setup, and optional exchange-rate polling. Page handlers in `Pages/Reserve` and `Pages/Billing` still write persistence models directly. `ReservationBookingGuard` and `ReservationLifecycle` already centralize parts of overlap and status handling. `RazorPagesMovieContext` owns both Identity and operations, including dashboard queries. Preserve these paths while extracting application use cases.

```mermaid
flowchart LR
  Staff[Staff and operators] --> PMS[Razor Pages PMS host]
  Staff --> React[Gradual React management screens]
  React --> PMS
  Guest[Guests and search engines] --> Site[SEO hotel websites]
  Site --> Public[Public booking API host]
  PMS --> Core[Application modules and domain policies]
  Public --> Booking[Restricted booking contracts]
  Booking --> Core
  Core --> Infra[EF SQL Server infrastructure]
  Infra --> SQL[(Shared Azure SQL)]
  Core --> Outbox[Transactional inbox and outbox]
  Outbox --> Worker[Durable worker]
  Worker --> Providers[Payment and channel adapters]
  Providers --> Hooks[Restricted webhook ingress]
  Hooks --> Outbox
  Core -. scoped storage .-> Blob[(Azure Blob when needed)]
```

## Module ownership

| Module | Starting point and boundary |
| --- | --- |
| Identity and access | `ApplicationUser` and Identity own accounts. Add memberships and permission checks before introducing tenant-facing routes. |
| Properties and configuration | Replace global `SysPara`, property time assumptions, and global rate/config reads with versioned property settings. |
| Reservations and inventory | Own availability, holds, allocations, check-in, cancellations, and amendments. Extract page logic into transactional use cases with a single booking invariant. |
| Guests and CRM | Own guest identity data, retention, consent, and permitted access. Expose only necessary guest references elsewhere. |
| Finance | Own booking snapshots, folios, immutable posting and reversal, invoices, reconciliation, and night audit. Separate guest payments from subscriptions. |
| Catalog and operations | Move room and rate configuration, menu, POS, stock, kitchens, maintenance, and housekeeping incrementally into explicit owners. |
| Distribution and communications | Use provider-neutral contracts for public bookings, payments, channels, and notification outboxes. |
| Reporting and platform | Read scoped projections rather than writing operational data. Platform subscriptions, entitlements and support access have separate policies. |

Organize new modules around domain policies, application commands and queries, and infrastructure adapters. UI hosts compose them and call application contracts. Keep EF, Razor, provider DTOs, and secrets out of domain types. Extract one verified workflow at a time, with compatibility adapters for legacy pages. Use one SQL transaction for booking, held inventory, and outbox rows when they must commit together. External network calls happen after commit.

The public booking host ships independently. Its credential can read published availability projections and invoke narrowly scoped booking operations. It may not access general PMS tables. Both hosts must enforce the same booking transaction; there is no second inventory writer. A possible Phase 11 implementation is a constrained database command surface for the canonical booking transaction, with execute grants only. Prove grants and the shared invariant before public release. Keep management React screens gradual and property sites independently SEO-friendly.

UTC events use explicit timestamps; check-in/out nights are property-local dates. Resolve a business clock from the authorized property and persist relevant historical policy versions. Jobs carry scope and stable operation IDs, use bounded retries with jitter, lease recovery, dead-letter handling, and audited replay. Telemetry goes through OpenTelemetry with redaction and low-cardinality dimensions. See the [database design](DATABASE_DESIGN.md), [security](SECURITY.md), and [deployment plan](DEPLOYMENT.md).

## V2 application contracts · proposed

Keep .NET 10 LTS, EF Core and SQL Server. Start as one deployable modular monolith. Extract a command at a time from Razor with characterization tests around the current handler. Razor and the future management API invoke the same application service. Keep domain rules free of HTTP and EF. Infrastructure implements repositories, clocks and provider ports. Enforce module references in architecture tests. A public host is a separate trust boundary when R11 begins. No broker or distributed transaction is needed initially.

| Boundary | Sole writer | Published output and consumer |
|---|---|---|
| Identity and property | Membership, staff grants, settings versions | Verified context for every operation |
| Accommodation and inventory | Resources, conflicts, holds, locks, allocations and outages | Availability projection for desk and distribution |
| Pricing and stays | Offers, restrictions, reservation state, sold terms and group pickup | Stay revision for operations and folios |
| Guest and operations | Profile, registration, room inspections and work orders | Minimal party reference and readiness decisions |
| Finance | Journal, receivable, payment allocation and close | Balanced postings for reporting and reconciliation |
| Distribution | Mapping, inbox, outbound attempts and provider receipts | Commands through public application contracts |
| Platform | Subscription, entitlement and tenant lifecycle | Feature grants with independent staff permissions |

Synchronous invariants may span cooperating modules in one SQL transaction. A booking handler verifies scope, obtains the offer, locks resources, rechecks terms, commits allocations, revision, idempotency result and outbox together. No external calls inside the transaction. Read models may lag and must never authorise final sale. Carry scoped correlation IDs through jobs. Partition work fairly by property. Introduce separate services only after measured contention, deployment independence or legal isolation warrants the operational cost.

### Management boundary

Version under /management/v1. A property selector is a hint checked against membership and current grants on every request. Bind unsafe writes to antiforgery and current scope. Example POST /management/v1/reservations carries quote ID, requested units, guest refs, If-Match on amendment and Idempotency-Key. Return committed ID, revision, typed money and correlation ID. For a repeated identical key return the saved result. Changed payload yields 409. Expired version yields 412. Use Problem Details with stable codes, field errors and no guest details. Return 401 for expiry, 403 for denied operations and scoped 404 for unrelated resources. Paginate deterministically by sort key and ID. Publish OpenAPI and test old clients before retiring contracts.

Decisions for review include [inventory](adr/0006-linked-inventory.md), [financial integrity](adr/0007-postings-and-delivery.md) and [staff UI](adr/0008-management-ui.md).

## Phase 07D · commercial reservations

DeskSearch builds a priced set of continuous mapped rooms. DeskBooking protects and converts it. Both quick and multi-room sales use SaleWriter, StayBook and CommercialHistory. The existing inventory guard still arbitrates overlapping beds, villas, holds and maintenance.

[Review gates and operator instructions](PHASE_07D_IMPLEMENTATION_PLAN.md)
