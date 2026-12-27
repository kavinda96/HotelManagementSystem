# KEEPER Master Roadmap V2.0

See [combined Phase 10B/C booking work](PHASE_10BC.md) for the owner-requested pricing and partner increment. Staged imports remain a separate backlog item.

Owner review draft · 14 December 2026 · documentation only

The 20 phase numbers are stable. Letters are delivery increments inside a phase. Dependencies govern release order. Discovery, API contracts and design work may start earlier. [Status](PROJECT_STATUS.md) distinguishes merged evidence from proposals. [Vision](PRODUCT_VISION.md) defines users and product outcomes.

**P** is the mandatory pilot baseline. **C** is commercial scope, mandatory before selling that capability. **F** is optional expansion. If the owner enables direct sales, payments, OTA or portal during the pilot, promote the corresponding C gates and prerequisites to P before 16. Disabled integrations must be unreachable. Start provider feasibility during 07A under [integration controls](INTEGRATIONS.md).

| Phase | Outcome | Priority | Requires | Independently reviewable increments in order |
|---|---|---|---|---|
| 01 | Development environment | P | — | A. Reproduce the pinned build in a clean profile. B. Provision the first administrator with setup disabled after use. |
| 02 | Core system stabilisation | P | 01 | A. Preserve reservation CRUD, availability and calendar. B. Exercise arrival, billing, checkout, finalisation and staff permissions. |
| 03 | Product foundation and architecture | P | 02 | A. Map actors, trust boundaries and data ownership. B. Review architecture decisions, debt and phase dependencies. |
| 04 | .NET 10 LTS upgrade | P | 03 | A. Pin SDK, EF, Identity and SQL tooling. B. Check upgrade compatibility and advisories. |
| 05 | Multi-tenancy and database foundation | P | 04 | A. Expand ownership keys and rehearse backfill. B. Validate relationships and independent restore. |
| 06 | Security, authorisation, MFA and audit | P | 05 | A. Enforce membership, least privilege and privileged MFA. B. Correlate operations, recovery and revocation. |
| 07 | Commercial accommodation, reservations, pricing, inventory, guest profiles and basic housekeeping | P | 05,06 | [07A–H](PHASE_07_IMPLEMENTATION_PLAN.md) |
| 08 | Financial engine, folios, cashier management, currencies, taxes, receivables, night audit and financial reporting | P | 07 | A. Post split folios, deposits, tender, reversals and receivables. B. Close shifts and business dates with reconciled reports. |
| 09 | Complete premium SaaS UI transformation | P | 07,08 | A. Ship React shell, design system and management contracts. B. Replace each staff route with accessible operational screens. Design Orchid screens for [User & Access Management](USER_ACCESS_MANAGEMENT.md) and migrate existing account routes. |
| 10 | Hotel onboarding, configuration, property switching, staff and import | P | 06,09 | A. Configure inventory, policies, users and scoped switching. B. Preview, validate and reconcile staged imports. Include hotel-level [User & Access Management](USER_ACCESS_MANAGEMENT.md) in 10A. |
| 11 | Secure public booking API | C | 07,08,10 | A. Publish constrained search, quote and hold contracts. B. Request-first approval and scoped retrieval. C. Staff queue and mail. D. Isolation and race tests. See [Phase 11](PHASE_11.md). |
| 12 | Dynamic customer websites and direct booking | C | 11 | A. Publish accessible localised templates with verified domains. B. Complete quote, checkout and confirmation. |
| 13 | Payment gateway integration | C | 08,11,12 | A. Certify hosted collection and merchant routing. B. Reconcile deposits, late events, refunds and disputes. |
| 14 | Channel manager and OTA integration | C | 07,10,11 | A. Certify category, rate and restriction mappings. B. Import changes and reconcile outbound availability. |
| 15 | Guest communication, portal and digital check-in | C | 07,10,11 | A. Manage consent, templates and delivery receipts. B. Offer expiring stay access and registration review. |
| 16 | Production security, privacy, accessibility, performance and disaster recovery | P | 06–10 and enabled 11–15 | A. Threat review, privacy review, accessibility and load verification. B. Exercise incident response, restoration and failover. |
| 17 | Azure deployment and Hotel Blue Sky pilot | P | 16 | A. Rehearse staging deployment, cutover and rollback. B. Train staff and supervise pilot close. |
| 18 | Commercial SaaS administration and subscriptions | C | 17 | A. Provision plans, entitlements, trials and metering. B. Manage dunning, suspension, export and offboarding. Separate [platform administration and support access](USER_ACCESS_MANAGEMENT.md) from hotel staff permissions. |
| 19 | Restaurant POS, kitchen displays, procurement, inventory and advanced operations | C | 08,09,10,18 | A. Route tickets, recipes, stock and room postings. B. Reconcile purchasing, waste, assets, housekeeping and maintenance. |
| 20 | Revenue management, analytics, CRM, loyalty, AI, events and international expansion | F | 18 and relevant 19 data | A. Deliver CRM, loyalty and event allocation. B. Evaluate forecasts, supervised AI and additional jurisdiction packs. C. Complete management reporting and governed BI after all other modules. |

## Delivery order · reporting last

Proceed with Phase 10A property setup, staff permissions and safe property switching, then 10B import preview and reconciliation. Follow the existing dependencies through Phase 20B, including Phase 19 POS. Preserve the current reports and defer additional management dashboards, comparisons, exports and scheduled delivery to 20C.

Each module must retain the source data needed for later reporting, including property, event time, status history, currency and reversal references where applicable. Keep operational checks, accounting controls and existing automated tests in their owning phases.

For 20C, verify that management reports work with accounting disabled. Keep accounting statements separate. Reconcile room transfers against POS tickets once per sale, separate currencies and test period boundaries, property isolation and both themes with synthetic data.

## Change control

The owner owns release scope. Architecture maintains [ADRs](adr/0006-linked-inventory.md) and the [backlog](PRODUCT_BACKLOG.md). Product triages each idea with a requirement, feature row, priority, dependency, acceptance case and decision owner. Add a milestone under the existing phase first. Renumbering or changing a release boundary requires a versioned owner decision and a migration map for previous IDs. Preserve old evidence. No implementation starts from a roadmap entry alone.

Each milestone needs a reviewable diff, tests and rollback notes. Exit requires [G01–G20](ACCEPTANCE_CRITERIA.md), operational evidence, closed blockers and explicit owner review. Phase 09 owns the complete visual replacement of existing staff surfaces. Later phases reuse its components for new workflows.

## Phase 04 implementation scope

Historical upgrade details and evidence live in [upgrade notes](DOTNET_10_UPGRADE.md).

## Owner-approved sequencing update

[Phase 13A–H operational reporting](PHASE_13_ANALYTICS.md) brings forward management analytics from 20C after Phase 12. Gateway and other future integrations retain their own prerequisites.

## Revised Phase 14

[Expenses and profitability](PHASE_14.md) follows Phase 13 analytics. Channel integration remains deferred.

## Phase 15 revision · owner decision after Phase 14

[15A–H Inventory and stock management](PHASE_15.md) supersedes the original Phase 15 slot. Original R15 guest portal scope moves to proposed Phase 17 after restaurant POS. Historical identifiers above remain for traceability.

## Phase 16 · staff pilot

[16A–H production readiness](PHASE_16.md) follows 15.2. The next deployment milestone is the Phase 17 Azure staff pilot, subject to owner approval and cloud rehearsal. Public sites, the public API, restaurant POS and the historical R15 portal remain separate. The earlier proposal to assign the portal to 17 is superseded. No deployment is part of Phase 16.
