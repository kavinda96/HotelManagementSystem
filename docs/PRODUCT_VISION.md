# Product vision

Build a configurable hospitality SaaS for independent hotels, guesthouses, resorts, and multi-property groups. Hotel Blue Sky Hikkaduwa is the first pilot property. Its branding, `Asia/Colombo` timezone, supported currencies, tax configuration, contact details, and house rules are onboarding data. The existing demo fixtures remain synthetic.

## Users and workflows

| User | Jobs |
| --- | --- |
| Property owner and group operator | Configure properties, staff access, inventory, rates, policies, and reporting scope. |
| Front desk, reservations, and finance | Manage arrivals, occupancy, guest profiles, reservations, folios, invoices, adjustments, payment reconciliation, and night audit. |
| Guest | Browse a localized property site, obtain a quote, book directly, receive confirmations, and pay through the property's merchant account. |
| Restaurant and property operations | Run POS, kitchens, stock, procurement, room cleaning, and maintenance. |
| Platform operations | Onboard tenants, manage subscriptions and entitlements, diagnose incidents, and audit exceptional access. |

## Room inventory

Hotels configure room types and add numbered rooms within each type. Guests book by type. Staff can reserve a specific number or assign one before check-in. All sales channels share the same availability and booked prices survive assignment. See [Phase 7B](PHASE_07B_ROOM_TYPES.md).

## Delivery shape

Begin with an accurate PMS and reservation engine. Establish isolation, permissions, price snapshots, and financial traceability before external sales. Add a secure booking API and reusable, SEO-friendly hotel websites with configurable content and themes. Integrate payments and channels through approved adapters. Add guest communications and prove reliability in the pilot before scaling SaaS administration, POS and inventory, housekeeping and maintenance, analytics, CRM, and AI-assisted operations. AI access must use the same scoped permissions and require human confirmation for consequential actions.

Property configuration covers locale, timezone, business-day cutoff, currencies, accepted payment methods, languages, date formats, taxes and service charges, branding, registration requirements, room and rate types, and versioned cancellation terms. Keep historical documents reproducible after settings change. Merchant funds flow directly to the property. Platform subscription billing has separate accounts, reporting, and records.

Pilot acceptance requires rehearsed reservation-to-invoice and direct booking workflows, reliable reconciliations, tested restore and tenant isolation, and property staff sign-off. Track booking conflicts, reconciliation exceptions, task completion, and incident response before widening rollout. The [roadmap](ROADMAP.md) defines phase gates.

## V2 operating model and outcomes

A receptionist should find a guest, quote the right accommodation and complete arrival without reconciling multiple calendars. A manager should configure a second property without a developer. A cashier should explain every balance from recorded postings. Track median arrival time, unassigned arrivals, unresolved inventory conflicts, unexplained close differences and repeat onboarding effort. Establish baselines during rehearsal. Target zero system-induced double sales and duplicate financial postings.

| Property pattern | Configurable sales model | Operational consequence |
|---|---|---|
| Hotels and resorts | Categories, buildings, connecting rooms and packages | Allocate a continuous stay and coordinate readiness across zones. |
| Guesthouses and villas | Private units or exclusive buyout | Block all linked units on exclusive sale and reject the reverse conflict. |
| Hostels | Individual beds or private dorm | Track occupancy and cleaning at bed level and shared facilities separately. |
| Serviced apartments | Long stays, negotiated billing periods and service schedules | Preserve rate periods and reconcile interim folios without repeated check-ins. |

Hotel Blue Sky is a pilot configuration. No property name, room taxonomy, tax rate, currency pair or channel agreement is a platform default. Prioritise reliable front desk and finance before advanced optimisation. See [V2](ROADMAP.md) and [scope split](FEATURE_MATRIX.md).
