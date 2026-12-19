# Proposed release contract

Every row is a separate reviewable PR after approval. Keep the original 01–20 numbering. 10C and 10D extend the existing 07–09 services in place. Every PR includes negative scope and replay tests, safe downgrade or forward repair and owner-visible evidence. Land policy enforcement before enabling a UI. Feature flags default off during transition, but essential payments must be active for launch.

| PR order | Deliverable | Acceptance before proceeding |
|---|---|---|
| 10A review | Integrate access separately, validate owner and staff setup | Direct URL, POST, session revocation and single-property tests pass. No privilege fallback. |
| 10B preview | Validated property settings and staged import | Dry run reconciles both properties separately. Extend mapping after C and D schemas stabilise. |
| 10C.1–2 | Source directory and external identity | Concurrent duplicate creates one booking. Amendments resolve original. |
| 10C.3 | Unified partner and agreement versions | Contract, net and no-plan cases coexist without duplicate companies. |
| 10C.4–6 | Preview engine, line/night allocation and snapshots | Cent-exact preview and saved revision agree across all booking paths. No override enabled yet. |
| 10C.7 | Price authority and independent approval | Above-limit, stale, self and expired decisions fail closed. |
| 10C.8 | Manual inventory queue | Repeated stock changes supersede older tasks. Overdue tasks escalate. |
| 10C.9–10 | Protected amendments and commercial regression | Moves, new nights, early departures and cancellations preserve history. |
| 10D.1 | Operational events, command receipt and GL adapter | Shadow reconciliation passes with accounting off, active, paused and unavailable. No dual posting. |
| 10D.2–4 | Routing, prepaid coverage and confidential folios | Four OTA examples and partner-only debt pass, including document leakage tests. |
| 10D.12–13 | Currency, methods, approval and tender policy | Freeze FX and enforce independent decisions before enabling collection. |
| 10D.5–6 | Booking advance, partial receipts and history | Inject failure before commit and after response loss. Exactly one effect. |
| 10D.7–8 | Security, deductions, refunds and corrections | Custody and tender caps survive racing requests and cancellations. |
| 10D.9–10 | Partner, OTA and owner receipts | Match partial and bulk payments, fees and credit excess. No phantom drawer cash. |
| 10D.11 | Audience documents and evidence | Authorised copies reconcile. Guest output contains no confidential amounts. |
| 10D.14 | Orchid integration | Calendar through checkout uses the same balances and policy on tablet, phone and desktop. |
| 10D.15–16 | Operational reporting, final import rehearsal and regression | Trial close agrees to source records. All scenarios below green. |
| 16A–C | Production host, security, recovery and load evidence | Signed readiness checklist. Never run a development host in production. |
| 17A then 17B | Rehearse then supervise Blue Sky | Sign off a full operating cycle and resolve discrepancies. |
| 17C | Rita’s independent rollout | Repeat setup, import, training, close, rollback and isolation checks with its own signed policies. |

## Migration, compatibility and recovery

1. Inventory each source with read-only counts, hashes, unsupported currencies, duplicate partners, open stays, unmatched invoices, credits, claims and deposits. Review a restored isolated copy. Keep cross-property identities separate. Never infer payment from finalized status, partner flag or booking value.
2. Expand nullable links and new scoped tables first. Preserve legacy identifiers and original documents. Map existing handlers and agreements by reviewed IDs, unknown sources to explicit unknown. Distinguish reconstructed historical prices from actual snapshots. Quarantine ambiguous records instead of guessing.
3. Map journal tender movements and reversals once by source and ordinal. Exclude GL contra legs, technical transfers and duplicate invoice lines. Reconcile independently verified off-system balances to signed opening items. Carry unapplied advance, security and debt separately. No retrospective income or automatic historic posting.
4. Replay import twice on a copy. Compare per-property, per-currency, per-payer counts and amounts, room nights, invoices, drawer counts, refunds, outstanding balances and document hashes. Require zero unexplained differences. Old reports remain readable. Shadow calculations cannot issue receipts or send notifications.
5. Freeze writes, drain integrations, capture final delta and checkpoint, compare totals, take verified backup and switch exactly one authoritative writer. Prevent old clients submitting stale forms. Before first new write, revert routing if rehearsal fails. After a new receipt, freeze affected writes, preserve event log and paper references, reconcile and forward-repair or restore to isolation and replay deltas. Never erase real receipts by restoring an old snapshot over them. Resume only with owner and finance sign-off.

## Test oracles · G10C and G10D

Run pure domain and generated rounding cases, then SQL Server integration with independent connections, clocks and fault injection, then authenticated Playwright with fake staff and providers. Exercise two hotels under one tenant and another in a different tenant using distinct sessions. Test direct requests as well as visible controls. Require unchanged business state after denial. Retain anonymised traces, hashes, balances and approval history. Fail CI on skipped mandatory suites.

| Case | Required result |
|---|---|
| C01 external below and above | 300 → 240 and 300 → 330 retain both values, verified evidence and unchanged next standard quote. |
| C02 partner and walk-in | Contract 70, exception 60, next 70. Uncontracted partner needs authority. Walk-in 100 → 85 exceeds example reception cap. |
| C03 line allocation | 540 example, indivisible cents, pinned nights, positive surcharge, missing weights and zero-price controls reconcile or reject. |
| C04 protected revisions | Tariff edit, equivalent move, upgrade, extension, shortening and channel amendment never rewrite posted amounts. |
| C05 duplicates and contention | Same external account/reference racing two requests creates one record. Different hotels do not expose each other. Last bed, linked room and maintenance conflicts still reject. |
| C06 manual channel | Create, assign, supersede, complete, escalate, cancel and reconcile. No automatic-sync badge. |
| C07 permissions | Test boundaries, cumulative split discounts, manager limit, missing entitlement, self-approval, stale policy and revoked staff. |
| D01 Booking.com | Full, partial 100, pay here and prepaid without extras give guest dues 50, 250, 350 and 0. Payout never collected twice. |
| D02 confidential partner | Guest pays 40 + 10, departs with approved 300 debt. Reject absent credit. Scan response bodies, files, email, print and restricted search for canary rates. |
| D03 multiple receipts | Confirm with 150, add 50, apply 200 once against 500, collect 300 in parts. Lost response replays one receipt. Failed booking leaves no orphan payment. |
| D04 security | Hold 100, approve damage 25, return 75. No room offset, no second return. Uncaptured authorisation releases without cash. |
| D05 refund cases | Full, partial, unused, cancellation after advance, fee 40, early departure, partner, overpayment and mistaken receipt preserve source caps. Refund without credit note reopens debt. |
| D06 settlement | Owner bank 400 allocates 120 + 250 + 30 credit. Multiple receipts clear one invoice. Reject duplicated bank reference, wrong debtor and excessive credit. |
| D07 OTA and FX | 255 less 38.25 commission leaves 216.75. Short receipt remains open. Retain original USD and applied LKR rate, reject stale rate and reconcile residual. |
| D08 race and retry | Concurrent collection and refund cannot overapply or overrefund. Reject changed replay, wrong currency, forged stay, expired approval, wrong hotel or tenant. |
| D09 accounting independence | Complete creation through payment, invoice, return and close with GL off. Enable, pause, resume and crash consumer after commit. One posting per eligible effect, no lost history. |
| D10 regression | Preserve earlier booking, audit and housekeeping suites. Test both themes, keyboard and screen reader, focus, long names and loading/errors at 320/390/820/1440. Repeat 20/100/500-room workload and compare p95 to signed budget. |

## Pilot reporting and sign-off

Operational reports derive sales from posted charges net of credits by service date. Compare standard versus sold by source, partner and employee with reasons, increases, discounts and complimentary nights. Report partner and OTA fees, net proceeds and disputed balances separately. From events show daily and monthly cash by method, cashier, owner receipts, advances taken and outstanding, security held, refunds, guest due, partner ageing and OTA payouts. Each total drills to permitted records and ties by currency to close. Separate forecasts, sales and cash. Restrict exports. Keep broader management analytics, scheduled reports and POS comparisons in 20C.

### Go-live checklist · all items require evidence per hotel

- [ ] Owner approves property identity, Asia/Colombo day rules, language, LKR/USD policy, numbering, tax, legal documents, rates, deposits, checkout, credit, staff limits and escalation contacts.
- [ ] Engineering proves a separately configured production host with managed SQL, TLS, secure cookies, vault, durable key ring, least-privilege identities, network restrictions, antiforgery, MFA, audit retention, log redaction, dependency checks and zero cross-hotel leakage. Review guest privacy, evidence scanning, access and deletion policy.
- [ ] Operations signs measured recovery time and recovery point targets. Demonstrate encrypted backup restore, point-in-time recovery, queue replay, offline numbered receipts, channel outage plan, alerts, support rota, incident communications and rollback drill.
- [ ] QA signs all previous mandatory gates and new cases with no unexplained differences, no critical security or accessibility failures and acceptable peak latency. Test real printer and receipt layouts on staging using synthetic data.
- [ ] Finance and front desk sign opening balances, active reservations, room mapping, deposits and partner statements. Staff rehearse all shifts, exceptions and handover. Record external channel inventory immediately before and after cutover.
- [ ] Pilot lead supervises Blue Sky. Require seven consecutive reconciled daily closes and at least one reconciled partner or OTA payout cycle as proposed exit criteria. Any leakage, duplicate collection, inventory divergence or unexplained money stops expansion. Resume after root-cause correction and repeated evidence.
- [ ] Obtain separate approval for Rita’s. Repeat every applicable check. No copied credentials, partner terms, open balances or automatic feature activation.
