# Product backlog · V2

## V2.1 mandatory pilot work

[Ordered implementation backlog with independent PR exits](pilot/RELEASE.md). B13 access review precedes all delegated actions.

| ID | Owner | Scope | Exit |
|---|---|---|---|
| B10C | Front desk lead | 10C.1–10 sources, partners, pricing, amendments, manual channels | G10C |
| B10D | Finance and operations leads | 10D.1–16 operational payments, privacy, settlement, cashier and Orchid | G10D |
| B17C | Pilot lead | Repeat acceptance independently for Rita’s after Blue Sky | G17C |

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
| B13 | [User & Access Management](USER_ACCESS_MANAGEMENT.md) lets hotel owners delegate staff access separately from platform operators. Record permission tests and redacted audit evidence. | Product owner | R06 → R09B G09 → R10A G10. R18A–B G18 after 17 | Scope agreed 18 Dec 2026 · P hotel / C platform · evidence pending |

## Phase 07D · commercial reservations

Outstanding gates include product combinations with independently sold beds, cross-product contention at scale, and verified production latency. Keep partial amendments, guest profiles, arrivals and folios with their existing milestones.

[Review gates and operator instructions](PHASE_07D_IMPLEMENTATION_PLAN.md)
