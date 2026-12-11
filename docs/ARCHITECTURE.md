# Target architecture

The current host is `RazorPagesMovie`, a .NET 8 Razor Pages project. `Program.cs` wires Identity, EF SQL Server, development setup, and optional exchange-rate polling. Page handlers in `Pages/Reserve` and `Pages/Billing` still write persistence models directly. `ReservationBookingGuard` and `ReservationLifecycle` already centralize parts of overlap and status handling. `RazorPagesMovieContext` owns both Identity and operations, including dashboard queries. Preserve these paths while extracting application use cases.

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
