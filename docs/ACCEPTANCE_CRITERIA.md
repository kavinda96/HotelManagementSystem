# Acceptance criteria · V2

## V2.1 pilot gate additions

[Executable scenario specifications and cutover checklist](pilot/RELEASE.md) supplement existing gates. G10C requires C01–07. G10D requires D01–10 with accounting disabled as the minimum configuration. G08 journal checks remain required for the accounting-enabled path. G17C repeats the site acceptance after Blue Sky approval. No switching in the pilot.

## [07D delivery gates](PHASE_07D_IMPLEMENTATION_PLAN.md)

G07D1 requires distinct private lines vs one buyout, no invented historical assignments, unchanged scope and financial controls, stable line identity on Move, duplicate guest-night and cross-property rejection, SQL restore and repeat application. G07D2–7 remain open.

## Phase 07C · integrated

G07C requires identical nightly prices across two units, mixed periods, explicit eligibility, missing-rate rejection, stale publication rejection, equal-price agreement checks, tenant isolation, preserved charged nights after a move and a successful upgrade and independent restore. Check standalone Rooms navigation is absent on desktop and mobile. Test a conflict in the preflight report and confirm that migration creates no rates.

[Decision](adr/0009-type-pricing.md) · [Pricing and upgrade runbook](PHASE_07C_RATE_PLANS.md)

For each increment demonstrate its [roadmap](ROADMAP.md) action against a synthetic fixture, record before and after state, and show a rejected action leaves state unchanged. In addition, run the phase gate below. Attach commit, environment, fixture version, commands, results including skips, unresolved risks, reviewer and dated owner decision. A skipped critical case blocks release. Existing merges are historical evidence only.

| Gate | Required observable evidence |
|---|---|
| G01 | Record SDK and build output, prove a second start adds no administrator and no secret enters Git. |
| G02 | One overlapping stay fails, a consecutive stay succeeds and finalising twice produces one invoice. |
| G03 | Trace one booking and payment failure through named owners and obtain decision log sign-off. |
| G04 | Build on clean Windows, compare schema and signed-in parity, document every high advisory disposition. |
| G05 | Two tenants reuse room labels without foreign reads, writes or links and restored counts and balances match. |
| G06 | Reject stale and password-only privileged sessions, verify redacted audit and recovery-code single use. |
| G07 | Pass all 07A–H cases including mixed inventory races and preservation of sold terms. |
| G08 | Replay close and refund after a crash with identical journals, zero unexplained variance and no duplicate invoice. |
| G09 | Reconcile totals and permissions against Razor fixtures, pass keyboard and touch journeys and prove route rollback. Review Orchid user management journeys in both themes, including denied access. Run the corresponding [B13 cases](USER_ACCESS_MANAGEMENT.md). |
| G10 | Onboard two properties without code, use independent sessions and reject stale edits and multiple active memberships, replay import without duplicates. Verify staff invitations, role and exception limits, approval thresholds, session revocation and property isolation. Run the corresponding [B13 cases](USER_ACCESS_MANAGEMENT.md). |
| G11 | Prove least-privilege SQL denies staff data, forged scope fails and retry confirms once. |
| G12 | Two hostnames isolate branding and caches, stale quote prompts consent, unpublished content stays private. |
| G13 | Replay signed sandbox events out of order, reject wrong merchant, balance settlement and quarantine late success. |
| G14 | Replay booking, modification and cancellation during outage, converge without double sales or silent loss. |
| G15 | Reject expired and wrong-stay links, honour opt-out, prove staff review before key release. |
| G16 | Meet approved SLOs under load, reconcile restored bookings and money, close critical findings. |
| G17 | Owner signs reconciled opening balances, first business-day close, restore drill and support rota. |
| G18 | Replay lifecycle events once, deny expired features server-side and complete lawful export without tenant leakage. Prove tenant provisioning grants no hotel access and temporary support expires. Run the corresponding [B13 cases](USER_ACCESS_MANAGEMENT.md). |
| G19 | Retry offline ticket once, reconcile portions to stock and folio, block unsafe accommodation until inspection. |
| G20 | Reproduce metrics, reverse points and release event blocks, deny unauthorised AI actions and obtain local compliance review. |

## Cross-cutting exit evidence

X1 requires two properties in one tenant and a third in another. Attempt identical business keys and foreign IDs. X2 requires concurrent commands, stale revisions and crash recovery. X3 requires two differing policies with an existing booking unchanged. X4 requires human assistive-technology and responsive checks. X5 requires redaction, monitored failure and recovery evidence. Apply applicable cases to every gate and record exclusions. See [test strategy](TESTING_STRATEGY.md). G07 requires all mandatory [subcases](PHASE_07_IMPLEMENTATION_PLAN.md). Disabled commercial subcases stay open and block their own launch.

## Phase 07D · commercial reservations

For G07D reproduce four adults in two doubles, exact and pooled selection, duplicate rejection, independent plan versions, policy changes, late expiry and simultaneous last-room holds. Reconcile accepted night totals and guest slots before release.

[Review gates and operator instructions](PHASE_07D_IMPLEMENTATION_PLAN.md)
