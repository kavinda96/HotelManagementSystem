# Feature matrix · V2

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
| Hotel onboarding, configuration, property switching, staff and import | P | Partial settings | R10 → 10 → G10 |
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
| Front desk | Timeline, arrivals, moves and dirty/ready queue | Preventive maintenance and dispatch | R09 G09, R19 G19 |
| Distribution | Manual controlled reconciliation when disconnected | Public sales, OTA and portal | R11–15 G11–15 |
| Reporting | Daily occupancy, revenue and balance exceptions | Forecasts and governed recommendations | R08 G08, R20 G20 |

## Phase 07D · commercial reservations

Staff can compare, manually allocate, protect and convert mapped rooms. Individual beds and exclusive groups retain the linked sale workflow. Mixed linked baskets and independent line operations remain open.

[Review gates and operator instructions](PHASE_07D_IMPLEMENTATION_PLAN.md)

## Competitive enhancements

[Benchmark and design constraints](COMPETITIVE_ANALYSIS.md) · [Delivery sequence](COMPETITIVE_PHASE_PLAN.md)

Coverage compares written scope at f4ab669 against the brief, independent of delivery status. New means no explicit workflow found. Extend preserves an existing capability. Covered adds verification only. See [outcomes](MASTER_REQUIREMENTS.md#competitive-enhancements) and [gate cases](ACCEPTANCE_CRITERIA.md#competitive-enhancements).

| ID | Capability | Coverage | Baseline or gap | Trace | Release |
|---|---|---|---|---|---|
| CE-01 | Day-use rooms | Extend | Shared resource guard covers nights only | R07 → 07D → G07 | C |
| CE-02 | Postponed reservations | Extend | Amendments lack deferred credit linkage | R07 → 07E → G07 | C |
| CE-03 | Per-person and per-room rates | Extend | Occupancy supplements lack explicit unit basis | R07 → 07C → G07 | C |
| CE-04 | Day visitors and pool packages | New | No visitor pass allocation | R07 → 07D → G07 | F |
| CE-05 | Driver accommodation and meals | New | No driver-specific bundle | R07 → 07D → G07 | F |
| CE-06 | Connecting and nearby rooms | Extend | Manual selection lacks proximity ranking | R07 → 07D → G07 | C |
| CE-07 | Hourly accommodation | New | No duration tariff | R07 → 07D → G07 | F |
| CE-08 | Additional services and packages | Extend | Inclusions lack configurable service lines | R07 → 07C → G07 | C |
| CE-09 | Restaurant clearance at checkout | New | Room posting lacks a departure interlock | R19 → 19A → G19 | C |
| CE-10 | Postponement deposit transfer | Extend | Advance application lacks postponed credit tracking | R08 → 08A → G08 | C |
| CE-11 | Complimentary services | New | No complimentary approval flow | R08 → 08A → G08 | C |
| CE-12 | Configurable service charges | Extend | Tax configuration lacks service charge rules | R08 → 08A → G08 | C |
| CE-13 | Meal entitlement tracking | Extend | Meal terms lack redemption balances | R08 → 08A → G08 | C |
| CE-14 | Quotations and proformas | Extend | Quotes lack non-fiscal output rules | R08 → 08A → G08 | C |
| CE-15 | Invoice and receipt templates | Extend | Branding lacks controlled receipt layouts | R08 → 08A → G08 | C |
| CE-16 | Daily income and expenses | Extend | Revenue and paid-outs need classified expense reconciliation | R08 → 08B → G08 | C |
| CE-17 | Interactive type pricing matrix | Extend | Calendar publication needs matrix interaction | R09 → 09B → G09 | C |
| CE-18 | Reception quick actions | Extend | Command palette needs desk shortcuts | R09 → 09B → G09 | C |
| CE-19 | Custom dashboards and saved views | Extend | Saved table views exist in UX scope, widget choice is additional | R09 → 09B → G09 | F |
| CE-20 | Sinhala and Tamil localisation | Extend | Translated resources lack named language packs | R09 → 09B → G09 | C |
| CE-21 | Mobile and tablet operations | Covered | Responsive journeys specified in UI strategy | R09 → 09B → G09 | P |
| CE-22 | Staff onboarding and help centre | Extend | Training lacks embedded guidance | R10 → 10A → G10 | F |
| CE-23 | WhatsApp quotation sharing | New | No WhatsApp quote workflow | R15 → 15A → G15 | C |
| CE-24 | WhatsApp confirmations | New | No WhatsApp confirmation workflow | R15 → 15A → G15 | C |
| CE-25 | Pre-arrival and post-departure messages | Extend | Delivery receipts lack stay-trigger scheduling | R15 → 15A → G15 | C |
| CE-26 | QR guest service requests | New | No QR task intake | R15 → 15B → G15 | C |
| CE-27 | Digital hotel and service directory | Extend | Portal lacks service publishing rules | R15 → 15B → G15 | F |
| CE-28 | Feedback and review requests | Extend | Consent controls lack review invitations | R15 → 15A → G15 | F |
| CE-29 | Offline POS and secure sync | Extend | G19 retry lacks device replay protocol | R19 → 19A → G19 | C |
| CE-30 | QR guest ordering | New | No self-order session | R19 → 19A → G19 | F |
| CE-31 | Mobile waiter ordering | Extend | Touch POS needs waiter attribution | R19 → 19A → G19 | C |
| CE-32 | Table, room and poolside orders | Extend | Room posts lack destination separation | R19 → 19A → G19 | C |
| CE-33 | Graphical floor plan | New | No outlet layout editor | R19 → 19A → G19 | F |
| CE-34 | Takeaway and delivery | New | No off-premise workflow | R19 → 19A → G19 | F |
| CE-35 | Recipe ingredient consumption | Covered | R19A already requires yield and unit reconciliation | R19 → 19A → G19 | C |
| CE-36 | Meal entitlement verification | Extend | Room checks lack meal redemption | R19 → 19A → G19 | C |
| CE-37 | Kitchen and bar routing | Extend | Kitchen routing needs bar separation | R19 → 19A → G19 | C |
| CE-38 | Split and merge checks | Extend | Split checks lack merge lineage | R19 → 19A → G19 | C |
| CE-39 | Thermal and kitchen printing | New | No printer job lifecycle | R19 → 19A → G19 | C |
| CE-40 | Expiry, waste and low-stock alerts | Extend | Lot tracking lacks alert lifecycle | R19 → 19B → G19 | C |
