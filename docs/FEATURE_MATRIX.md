# Feature matrix · V2

## V2.1 pilot delta · [evidence and gaps](pilot/README.md)

| Capability | Baseline | Gate |
|---|---|---|
| One-hotel access | Separate 10A branch | G10 prerequisite |
| Sources, contract overrides, immutable room nights | Partial quotes and agreements | G10C mandatory |
| External references and manual stock queue | Proposed | G10C mandatory |
| Receipts independent of ledger, custody, split liability and private documents | Journal-dependent or incomplete | G10D mandatory |
| Owner collections, bulk settlements, channel net and operational close | Partial journal and sales reports | G10D mandatory |
| General ledger, automated connectors, extended BI | Optional ledger, later integrations and dashboards | Enabled controls only, 13/14/20C |

## [07D delivery gates](PHASE_07D_IMPLEMENTATION_PLAN.md)

D1 under review covers scoped booking identities, independently identified commercial lines, historical component assignments, nightly totals and anonymous slots. D2 occupancy, D3 quotations, D4 pooling, D5 atomic conversion, D6 desk experience and D7 verification remain delivery gates.

## Phase 07C · integrated

07C review scope covers type calendars, bulk publication, explicit plan eligibility, type-only previews, same-type moves and consolidated inventory pages. Bed prices are per type. Bundles sum constituent type nights. Pooled reservations, automated policy enforcement and payment collection remain separate capabilities.

[Decision](adr/0009-type-pricing.md) · [Pricing and upgrade runbook](PHASE_07C_RATE_PLANS.md)

Evidence at 14 December 2026. Merged means present in integration. It does not certify pilot readiness. See [evidence](PROJECT_STATUS.md), [requirements](MASTER_REQUIREMENTS.md), [dependencies](ROADMAP.md) and [release cases](ACCEPTANCE_CRITERIA.md).

| Feature | Release | Integration evidence or gap | Trace |
|---|---|---|---|
| Development environment | P | Windows setup documented | R01 → 01 → G01 |
| Core system stabilisation | P | Merged #2 | R02 → 02 → G02 |
| Product foundation and architecture | P | Merged #3, V2 under review | R03 → 03 → G03 |
| .NET 10 LTS upgrade | P | Merged #3 | R04 → 04 → G04 |
| Multi-tenancy and database foundation | P | Merged #4, scoped development | R05 → 05 → G05 |
| Security, authorisation, MFA and audit | P | Merged #5, local audit | R06 → 06 → G06 |
| Commercial accommodation, reservations, pricing, inventory, guest profiles and basic housekeeping | P | Partial on separate branch | R07 → 07 → G07 |
| Financial engine, folios, cashier management, currencies, taxes, receivables, night audit and financial reporting | P | Legacy bills only | R08 → 08 → G08 |
| Complete premium SaaS UI transformation | P | Razor and Bootstrap | R09 → 09 → G09 |
| Hotel onboarding, configuration, single-hotel staff and import | P | Partial settings | R10 → 10 → G10 |
| Secure public booking API | C | Proposed | R11 → 11 → G11 |
| Dynamic customer websites and direct booking | C | Proposed | R12 → 12 → G12 |
| Payment gateway integration | C | Proposed | R13 → 13 → G13 |
| Channel manager and OTA integration | C | Proposed | R14 → 14 → G14 |
| Guest communication, portal and digital check-in | C | SMTP capability only | R15 → 15 → G15 |
| Production security, privacy, accessibility, performance and disaster recovery | P | Proposed | R16 → 16 → G16 |
| Azure deployment and Hotel Blue Sky pilot | P | Proposed | R17 → 17 → G17 |
| Commercial SaaS administration and subscriptions | C | Proposed | R18 → 18 → G18 |
| Restaurant POS, kitchen displays, procurement, inventory and advanced operations | C | Basic food and beverage charges | R19 → 19 → G19 |
| Revenue management, analytics, CRM, loyalty, AI, events and international expansion | F | Proposed | R20 → 20 → G20 |

## Scope split within phases

| Feature | Pilot minimum | Later capability | Trace |
|---|---|---|---|
| Accommodation | Numbered rooms, configurable types, room readiness, restricted sales for unverified inventory | Bed and exclusive bundle sales after conflict tests | R07 G07 |
| Reservations | Direct, agency and company source, registration, party and block release | Negotiated allotments and advanced segmentation | R07 G07, R20 G20 |
| Money | Manual tenders, taxes, cashier, AR and close | Automated settlement and disputes | R08 G08, R13 G13 |
| [User & Access Management](USER_ACCESS_MANAGEMENT.md) | Orchid designs and existing account routes, hotel roles, staff lifecycle, scoped access and audit | Platform operators, subscriptions and temporary support grants | B13 / R09B G09, R10A G10, R18A–B G18 |
| Front desk | Timeline, arrivals, moves and dirty/ready queue | Preventive maintenance and dispatch | R09 G09, R19 G19 |
| Distribution | Manual controlled reconciliation when disconnected | Public sales, OTA and portal | R11–15 G11–15 |
| Reporting | Daily occupancy, revenue and balance exceptions | Forecasts and governed recommendations | R08 G08, R20 G20 |

## Phase 07D · commercial reservations

Staff can compare, manually allocate, protect and convert mapped rooms. Individual beds and exclusive groups retain the linked sale workflow. Mixed linked baskets and independent line operations remain open.

[Review gates and operator instructions](PHASE_07D_IMPLEMENTATION_PLAN.md)
