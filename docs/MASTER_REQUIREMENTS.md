# Master requirements · V2

## V2.1 pilot requirements · [normative proposal](pilot/DESIGN.md)

- R10C.1–10 · Configure sources, unique channel references and a single partner directory. Enforce authorised price methods, exact line-night allocations, protected revisions, manual stock tasks and acceptance checks across all reservation flows.
- R10D.1–16 · Core money works through every accounting state. Separate responsibility, coverage, custody and hotel cash. Require controlled adjustments, confidential documents, FX evidence, operational statements and reconciled shifts.
- R17C · Rita’s requires its own policies and release approval after Blue Sky. Pilot single-hotel scope supersedes older switching examples.

## [07D delivery gates](PHASE_07D_IMPLEMENTATION_PLAN.md)

R07D requires optional recommendations, first-class manual type and exact inventory selection, independent allocations and plans, audited commercial exceptions, continuity across shared resources and atomic confirmation. D1 supplies commercial identity and evidence only.

## Phase 07C · integrated

R07 requires a single Accommodation module and a single commercial pricing authority. Equivalent units inherit the same applicable price. Separate enduring price classes into distinct types. Forbid sales without published pricing. Preserve physical identifiers and accepted prices on same-type transfers.

[Decision](adr/0009-type-pricing.md) · [Pricing and upgrade runbook](PHASE_07C_RATE_PLANS.md)

Proposed obligations. Each R number owns the matching roadmap phase, feature matrix row and G gate. The suffixes A and B are independently demonstrable slices. For R07 the [detailed plan](PHASE_07_IMPLEMENTATION_PLAN.md) controls A–H. Carry security, accessibility and isolation forward with every increment.

| ID | Required capability | Operational safeguard |
|---|---|---|
| R01 | Reproduce the pinned build in a clean profile. Provision the first administrator with setup disabled after use. | Local secrets and disposable databases only. |
| R02 | Preserve reservation CRUD, availability and calendar. Exercise arrival, billing, checkout, finalisation and staff permissions. | Keep staff identity and invoice history through retries. |
| R03 | Map actors, trust boundaries and data ownership. Review architecture decisions, debt and phase dependencies. | Record rejected alternatives and migration cost. |
| R04 | Pin SDK, EF, Identity and SQL tooling. Check upgrade compatibility and advisories. | Retain compatible data and repeatable rollback. |
| R05 | Expand ownership keys and rehearse backfill. Validate relationships and independent restore. | Require scope in jobs, reports, caches and foreign keys. |
| R06 | Enforce membership, least privilege and privileged MFA. Correlate operations, recovery and revocation. | Default deny sensitive operations and isolate support grants. |
| R07 | Catalogue, capacity, pricing and holds. Reservations, parties, registration and room readiness. | Support units, beds, exclusive bundles, groups, companies and agents with immutable offer snapshots. |
| R08 | Post split folios, deposits, tender, reversals and receivables. Close shifts and business dates with reconciled reports. | Balance each currency, preserve tax basis and require supervised corrections after close. |
| R09 | Ship React shell, design system and management contracts. Replace each staff route with accessible operational screens. | Keep server authority, include dark mode, mobile and assistive technology. |
| R10 | Configure inventory, policies, users and single-hotel membership. Preview, validate and reconcile staged imports. | Version hotel policies and membership changes, isolate staged files and reject stale scope. |
| R11 | Publish constrained search, quote and hold contracts. Confirm and retrieve via scoped capabilities. | Minimise guest fields, throttle abuse and bind idempotency keys to request hashes. |
| R12 | Publish accessible localised templates with verified domains. Complete quote, checkout and confirmation. | Isolate property domains, content approval, SEO and locale fallbacks. |
| R13 | Certify hosted collection and merchant routing. Reconcile deposits, late events, refunds and disputes. | Never receive raw card data, separate hotel settlement from platform subscriptions. |
| R14 | Certify category, rate and restriction mappings. Import changes and reconcile outbound availability. | Define inventory authority and route mapping conflicts to staff. |
| R15 | Manage consent, templates and delivery receipts. Offer expiring stay access and registration review. | Separate transactional notices from consent-based campaigns and expire capabilities. |
| R16 | Threat review, privacy review, accessibility and load verification. Exercise incident response, restoration and failover. | Define retention, lawful exceptions, portability and tested recovery ownership. |
| R17 | Rehearse staging deployment, cutover and rollback. Train staff and supervise pilot close. | Cap spend, require release approval and preserve recovery evidence. |
| R18 | Provision plans, entitlements, trials and metering. Manage dunning, suspension, export and offboarding. | Protect in-house guest operations during billing disputes and retain required records. |
| R19 | Route tickets, recipes, stock and room postings. Reconcile purchasing, waste, assets, housekeeping and maintenance. | Authenticate terminals, separate purchasing approvals and audit stock adjustments. |
| R20 | Deliver governed BI, CRM, loyalty and event allocation. Evaluate forecasts, supervised AI and additional jurisdiction packs. | Require consent, human approval, data lineage and jurisdiction-specific validation. |

## Cross-cutting requirements

- X1 · R05–20. Derive tenant, property, role and entitlement from server state on every access. Require negative evidence across HTTP, persistence, background work, files and exports.
- X2 · R07–20. Repeated commands return the recorded outcome or a conflict. Never silently duplicate inventory, a charge or an external operation. Persist immutable effective terms and auditable corrections.
- X3 · R07–20. Property-owned timezone, business date, currency precision, taxes, policies, language, numbering and branding require validation, version, author and effective date. Explicit property choice overrides approved tenant defaults. Reject incomplete settings before sale. Enforce law and security centrally.
- X4 · R09–20. WCAG 2.2 AA, keyboard parity, touch, RTL, translated resources and local date, number and currency formats apply to staff and guest surfaces.
- X5 · R06–20. Minimise collected data, classify retention and recovery obligations, monitor failures and test recovery before enabling each module.

## Independently testable work inside large increments

| Parent | Ordered milestone and proof |
|---|---|
| R08A | 1. Route room, guest and company charges to separate folio windows and transfer with history. 2. Split tender and apply an advance once. 3. Approve a partial refund and reconcile the remaining debt by debtor and due date. |
| R08B | 1. Reconcile float, paid-outs, blind count and supervised variance. 2. Restart night audit without reposting. 3. Reconcile trial balance, tax, aged receivables and daily revenue reports to journals. Define occupancy as occupied eligible unit nights divided by sellable unit nights, ADR as room revenue per sold room night and RevPAR as room revenue per available room night. Keep bed and room denominators separate and show unavailable for zero denominator. |
| R09B | Verify shell, dashboard, timeline, stay, finance and administration cohorts separately using the journey gates in the UI strategy. Review [Orchid staff access designs](USER_ACCESS_MANAGEMENT.md) before implementation. |
| R10A | 1. Validate property calendar, tax, language, branding and document numbering. 2. Invite and revoke a single-hotel employee. 3. Reject ambiguous memberships and stale commands. 4. Manage [roles, employee exceptions, approval limits, sessions and audit history](USER_ACCESS_MANAGEMENT.md) per property. |
| R18A–B | 1. Trial and plan limits enforced by server. 2. Replayed billing events do not double provision. 3. Dispute grace protects guest departures. 4. Terminate access and validate export, retention and deletion record. 5. Separate [operator, hotel owner and temporary support access](USER_ACCESS_MANAGEMENT.md). |
| R19A | 1. Route modifiers and allergens to the right kitchen station. 2. Bump, recall and void with audit. 3. Post a split check to an authorised room once. 4. Reconcile recipes, yield, substitutions, unit conversions and waste. |
| R19B | 1. Match purchase order, partial receipt and invoice. 2. Trace lot expiry, transfers and count adjustments. 3. Assign housekeeping by zone, inspect and reopen. 4. Track asset service, parts, downtime and preventive work orders. |
| R20A–B | 1. Reproduce pickup, pace and segment reports at an as-of date. 2. Consent-gate CRM campaigns and reconcile points expiry. 3. Reserve event spaces, catering and room blocks together. 4. Backtest forecasts against seasonal baselines and require human approval for AI suggestions. 5. Verify translation, fiscal and legal packs per new market. |

## Phase 07D · commercial reservations

R07D requires complete nightly allocation in the builder. Each line can have a separate published plan. Manager approval may change only an enabled commercial constraint and cannot change money, identity or physical limits.

[Review gates and operator instructions](PHASE_07D_IMPLEMENTATION_PLAN.md)
