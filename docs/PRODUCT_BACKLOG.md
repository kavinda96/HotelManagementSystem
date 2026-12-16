# Product backlog · V2

## [07D delivery gates](PHASE_07D_IMPLEMENTATION_PLAN.md)

Mandatory before pooled sales — reconcile ambiguous legacy assignments, unify capacity validation, replace fixed hotel offsets, protect all inventory writers and prove expiry/confirmation races. Benchmark ranking at D7. Keep advanced channel and optimisation work separate.

Ordered by risk within each release. Proposed items require owner prioritisation. For each new idea record user outcome, scope, priority, dependency, requirement, gate, evidence and decision date here and in the [matrix](FEATURE_MATRIX.md). Promote by approved milestone. Record rejected alternatives in an ADR when boundaries change.

| ID | Decision or user outcome | Owner | Dependency and gate | State |
|---|---|---|---|---|
| B01 | Reconcile the Phase 7 head and two database histories with a reversible mapping | Engineering | R05,R07 / G07A | P blocker |
| B02 | Decide which properties sell beds, buyouts, shared rooms and guaranteed numbers. Default to no overbooking | Rooms lead | B01 / R07 G07B | P decision |
| B03 | Approve age bands, inclusions, restrictions, amendment, cancellation and no-show rules | Revenue | B01 / R07 G07C–E | P decision |
| B04 | Approve guest registration fields, lawful retention, privacy requests and property sharing | Privacy lead | R06,R07 / G07F,G16 | P blocker |
| B05 | Define dirty-room release, outage overrides and shift handover | Front desk | R07 / G07G | P decision |
| B06 | Approve functional currency, FX source, fiscal numbering, tax rounding, AR ageing and close cutoff | Accountant | G07H / R08 G08 | P blocker |
| B07 | Validate timeline and grid keyboard support, redistribution rights and bundle costs | UX | R09 / G09 | P evaluation |
| B08 | Decide pilot channels, merchant of record, onboarding lead times and manual fallback | Owner | R11–15 / G13,G14,G17 | Discovery now |
| B09 | Set hosting ceiling, support hours, recovery objectives and escalation contacts | Operations | R16 / G16,G17 | P decision |
| B10 | Define subscription grace, suspension limits and export guarantees | Commercial | R18 / G18 | C proposed |
| B11 | Reconcile kitchen waste, supplier returns, preventive maintenance and asset history | Operations | R19 / G19 | C proposed |
| B12 | Test demand forecasts, opt-in loyalty and explainable recommendations against manual baselines | Product | R20 / G20 | F parked |

## Phase 07D · commercial reservations

Outstanding gates include product combinations with independently sold beds, cross-product contention at scale, and verified production latency. Keep partial amendments, guest profiles, arrivals and folios with their existing milestones.

[Review gates and operator instructions](PHASE_07D_IMPLEMENTATION_PLAN.md)

## Competitive enhancements

[Benchmark and design constraints](COMPETITIVE_ANALYSIS.md) · [Delivery sequence](COMPETITIVE_PHASE_PLAN.md)

Owner decision pending. Record approval date, evidence and exclusions at review. P retains the pilot minimum. C is essential before offering the named capability. F is optional future scope. Priority 1 protects correctness or a core journey, 2 improves commercial workflows, 3 is discretionary. Within each class respect dependencies before rank. Roadmap prerequisites and X1–X5 always apply. A later dependency delays activation, never earlier phase closure.

| ID | Outcome | Lead | Release | Priority | Milestone | Additional dependencies |
|---|---|---|---|---|---|---|
| CE-01 | Day-use rooms | Rooms | C | 1 | 07D | 07B, B02 |
| CE-02 | Postponed reservations | Rooms | C | 1 | 07E | CE-10, B03 |
| CE-03 | Per-person and per-room rates | Rooms | C | 1 | 07C | B03 |
| CE-08 | Additional services and packages | Rooms | C | 1 | 07C | B03, R08A contract |
| CE-09 | Restaurant clearance at checkout | F&B | C | 1 | 19A | R08A, R07, CE-29 |
| CE-10 | Postponement deposit transfer | Finance | C | 1 | 08A | B06, R07 |
| CE-11 | Complimentary services | Finance | C | 1 | 08A | B06, R06 |
| CE-12 | Configurable service charges | Finance | C | 1 | 08A | B06, X3 |
| CE-13 | Meal entitlement tracking | Finance | C | 1 | 08A | R07, B03 |
| CE-16 | Daily income and expenses | Finance | C | 1 | 08B | R08A, B06 |
| CE-21 | Mobile and tablet operations | UX | P | 1 | 09B | R09, X4, B07 |
| CE-29 | Offline POS and secure sync | F&B | C | 1 | 19A | G19, X2, R08A |
| CE-32 | Table, room and poolside orders | F&B | C | 1 | 19A | R07, R08A |
| CE-35 | Recipe ingredient consumption | F&B | C | 1 | 19A | R19A, B11 |
| CE-36 | Meal entitlement verification | F&B | C | 1 | 19A | CE-13, CE-32 |
| CE-37 | Kitchen and bar routing | F&B | C | 1 | 19A | R19A, CE-32 |
| CE-38 | Split and merge checks | F&B | C | 1 | 19A | R08A, CE-12 |
| CE-06 | Connecting and nearby rooms | Rooms | C | 2 | 07D | 07B, B02 |
| CE-14 | Quotations and proformas | Finance | C | 2 | 08A | R07, B06 |
| CE-15 | Invoice and receipt templates | Finance | C | 2 | 08A | B06, X3 |
| CE-17 | Interactive type pricing matrix | UX | C | 2 | 09B | R07, B07 |
| CE-18 | Reception quick actions | UX | C | 2 | 09B | R07, R08, B07 |
| CE-20 | Sinhala and Tamil localisation | UX | C | 2 | 09B | X4, X3 |
| CE-23 | WhatsApp quotation sharing | Privacy | C | 2 | 15A | CE-14, R11 |
| CE-24 | WhatsApp confirmations | Privacy | C | 2 | 15A | R07, R11 |
| CE-25 | Pre-arrival and post-departure messages | Privacy | C | 2 | 15A | R07, X3 |
| CE-26 | QR guest service requests | Privacy | C | 2 | 15B | R11, R15 |
| CE-31 | Mobile waiter ordering | F&B | C | 2 | 19A | R09, CE-29 |
| CE-39 | Thermal and kitchen printing | F&B | C | 2 | 19A | CE-37, CE-15 |
| CE-40 | Expiry, waste and low-stock alerts | F&B | C | 2 | 19B | R19B, CE-35, B11 |
| CE-04 | Day visitors and pool packages | Rooms | F | 3 | 07D | CE-08, 07B |
| CE-05 | Driver accommodation and meals | Rooms | F | 3 | 07D | CE-08, CE-13 |
| CE-07 | Hourly accommodation | Rooms | F | 3 | 07D | CE-01, 07C |
| CE-19 | Custom dashboards and saved views | UX | F | 3 | 09B | R09, UI strategy |
| CE-22 | Staff onboarding and help centre | Operations | F | 3 | 10A | R09, R06 |
| CE-27 | Digital hotel and service directory | Privacy | F | 3 | 15B | R10, R12 |
| CE-28 | Feedback and review requests | Privacy | F | 3 | 15A | CE-25, X5 |
| CE-30 | QR guest ordering | F&B | F | 3 | 19A | R11, R19 |
| CE-33 | Graphical floor plan | F&B | F | 3 | 19A | CE-32, R09 |
| CE-34 | Takeaway and delivery | F&B | F | 3 | 19A | CE-32, X5 |
