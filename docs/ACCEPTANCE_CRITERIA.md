# Acceptance criteria · V2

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
| G09 | Reconcile totals and permissions against Razor fixtures, pass keyboard and touch journeys and prove route rollback. |
| G10 | Onboard two properties without code, switch during a stale edit and reject it, replay import without duplicates. |
| G11 | Prove least-privilege SQL denies staff data, forged scope fails and retry confirms once. |
| G12 | Two hostnames isolate branding and caches, stale quote prompts consent, unpublished content stays private. |
| G13 | Replay signed sandbox events out of order, reject wrong merchant, balance settlement and quarantine late success. |
| G14 | Replay booking, modification and cancellation during outage, converge without double sales or silent loss. |
| G15 | Reject expired and wrong-stay links, honour opt-out, prove staff review before key release. |
| G16 | Meet approved SLOs under load, reconcile restored bookings and money, close critical findings. |
| G17 | Owner signs reconciled opening balances, first business-day close, restore drill and support rota. |
| G18 | Replay lifecycle events once, deny expired features server-side and complete lawful export without tenant leakage. |
| G19 | Retry offline ticket once, reconcile portions to stock and folio, block unsafe accommodation until inspection. |
| G20 | Reproduce metrics, reverse points and release event blocks, deny unauthorised AI actions and obtain local compliance review. |

## Cross-cutting exit evidence

X1 requires two properties in one tenant and a third in another. Attempt identical business keys and foreign IDs. X2 requires concurrent commands, stale revisions and crash recovery. X3 requires two differing policies with an existing booking unchanged. X4 requires human assistive-technology and responsive checks. X5 requires redaction, monitored failure and recovery evidence. Apply applicable cases to every gate and record exclusions. See [test strategy](TESTING_STRATEGY.md). G07 requires all mandatory [subcases](PHASE_07_IMPLEMENTATION_PLAN.md). Disabled commercial subcases stay open and block their own launch.

## Phase 07D · commercial reservations

For G07D reproduce four adults in two doubles, exact and pooled selection, duplicate rejection, independent plan versions, policy changes, late expiry and simultaneous last-room holds. Reconcile accepted night totals and guest slots before release.

[Review gates and operator instructions](PHASE_07D_IMPLEMENTATION_PLAN.md)

## Competitive enhancements

[Benchmark and design constraints](COMPETITIVE_ANALYSIS.md) · [Delivery sequence](COMPETITIVE_PHASE_PLAN.md)

Proposed cases, no execution claimed. For each enabled item attach a scoped fixture, expected and actual results, actor, version, retry evidence and reconciliation where money or stock moves. Repeat against another property and with revoked permissions. Apply the existing cross-cutting exit cases. Record disabled capabilities as excluded with evidence they cannot be invoked.

| Case | Gate | Observable result |
|---|---|---|
| CE-01 | G07 | Race a day hold against an overlapping overnight arrival on a linked bed. Only one commits. Adjacent intervals pass after turnaround. |
| CE-02 | G07 | Postpone one of two lines twice. Only its dates reopen, the second line and accepted prices survive and one credit remains. |
| CE-03 | G07 | For two eligible adults at 40 compare 80 per-person total with 40 room total. Add each explicit supplement once and preserve the accepted result after revision. |
| CE-04 | G07 | Race for the last pool place. Reject oversell and release a cancelled place once without changing room occupancy. |
| CE-05 | G07 | Reject a blocked bed. Confirm a free bed with one meal allowance and no duplicate guest charge. |
| CE-06 | G07 | Offer adjacent rooms first when requested. Flag an unmet preference when one is blocked and preserve exact guarantees. |
| CE-07 | G07 | Reject an invalid increment and a cross-midnight overlap. Allow a valid adjacent slot and show the agreed rounding. |
| CE-08 | G07 | Book a package with breakfast and optional transport. Reprice the catalogue and verify the original components still sum to the accepted total. |
| CE-09 | G19 | Race checkout with a room post. Block unresolved checks or unsynced exposure until cleared, then allow one departure. |
| CE-10 | G08 | Retain 100, transfer 60 twice with the same request and reconcile 40 remaining. Reject cross-property transfer and overdraw. |
| CE-11 | G08 | Reject self-approval. Approve once and reconcile the gross, allowance and applicable tax after retry. |
| CE-12 | G08 | Apply 10% to 100 eligible plus 20 exempt. Record 10 once and reverse against the original rule after a change. |
| CE-13 | G08 | Amend tomorrow's party after today's breakfast. Preserve consumption and adjust only future eligible portions. |
| CE-14 | G08 | Regenerate after a rate change. Match the quote, mark expiry and issue neither a journal entry nor a fiscal number. |
| CE-15 | G08 | Reject a missing mandatory tax field and unsafe markup. Reprint a prior receipt with original numbering, totals and layout. |
| CE-16 | G08 | Balance revenue, a paid-out, refund and advance to journals by currency. Exclude deposits from income and prevent silent closed-day edits. |
| CE-17 | G09 | Preview a seasonal range with an override, reject a stale publish and match the resulting quote without a room price. |
| CE-18 | G09 | Complete arrival by keyboard, recover a stale assignment and deny an unauthorised adjustment at the server. |
| CE-19 | G09 | Restore a view after login. Switch property or revoke a role and show no prior results or forbidden widgets. |
| CE-20 | G09 | Run booking and checkout in both languages. Verify glyphs, fallback, local dates and unchanged currency totals. |
| CE-21 | G09 | Complete arrival on a tablet and room inspection on a phone with touch and keyboard. A stale inspection cannot clear a block. |
| CE-22 | G10 | Resume a dismissed guide on the correct property. Hide restricted steps after role change and never post live demo charges. |
| CE-23 | G15 | Retry the same send once without duplicate delivery intent. Reject expired access and suppress an opted-out recipient. |
| CE-24 | G15 | Replay confirmation and duplicate provider receipts. Show one message record and no send after rollback. |
| CE-25 | G15 | Move arrival and cancel the old trigger. Send once at the revised time and suppress follow-up after withdrawal. |
| CE-26 | G15 | Scan twice with the same request key and see one task. Reject another stay's token and access after checkout. |
| CE-27 | G15 | Show correct local hours and language fallback. Public guests cannot read private instructions or unpublished edits. |
| CE-28 | G15 | Suppress opted-out prompts, accept one response per invite and offer the same review path regardless of rating. |
| CE-29 | G19 | Drop the acknowledgement after commit, restart and replay concurrently. Observe one check, stock movement and folio effect. Reject changed payload and revoked terminal. |
| CE-30 | G19 | Reject a copied expired code and forged room charge. Repeated submission creates one ticket at the server price. |
| CE-31 | G19 | Submit modifiers during disconnect and reconnect. Produce one attributed ticket and deny access outside the assigned outlet. |
| CE-32 | G19 | Route all three destinations correctly. Reject charges to a departed room and reconcile one approved room transfer. |
| CE-33 | G19 | Move a table without changing its check, reject concurrent stale edits and offer equivalent list controls. |
| CE-34 | G19 | Fulfil a pickup without an address. Restrict delivery details to authorised staff and reverse a cancellation once. |
| CE-35 | G19 | Sell two portions using 125 g each. Deduct 0.25 kg once, then reconcile a void or waste event to actual usage. |
| CE-36 | G19 | Race two terminals for the final meal. Allow one redemption, require approval of any paid extra and restore a void once. |
| CE-37 | G19 | Send a mixed order to kitchen and bar, retry a failed station and deliver a void only to affected stations. |
| CE-38 | G19 | Split unevenly, merge open portions and reconcile every minor unit. Reject reuse of a settled item. |
| CE-39 | G19 | Disconnect a printer, recover its job and label a requested reprint without another charge or ticket. |
| CE-40 | G19 | Cross each threshold, rerun evaluation and see one alert per incident. Resolve on replenishment or disposal with audit. |
