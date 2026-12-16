# Competitive benchmarking for KEEPER

Planning baseline [Master Roadmap V2.0](ROADMAP.md) at f4ab669. The owner's brief is the source of the candidate workflows. These references are research starting points. No claim of vendor parity, certification or observed vendor behaviour follows from a link.

## Findings

Of 40 candidates, 12 propose new workflows, 26 extend existing scope and two already have an explicit requirement. CE-21 reuses R09 and X4. CE-35 reuses R19A. The [matrix](FEATURE_MATRIX.md#competitive-enhancements) explains every classification. The [backlog](PRODUCT_BACKLOG.md#competitive-enhancements) retains one pilot obligation, proposes 29 conditional commercial items and parks ten optional items. No existing release gate changes.

## Workflow review register

| Reference | Review question | Practical KEEPER experiment |
|---|---|---|
| [KOMO.lk](https://komo.lk/) | How does a local desk quote day visits, drivers and extras? | CE-01–08 and CE-20. Time a bilingual package quote and check that unused rooms stay sellable. |
| [Oracle OPERA Cloud](https://docs.oracle.com/en/industries/hospitality/opera-cloud/) | How can staff explain retained deposits and close outstanding charges? | CE-02 and CE-09–16. Trace an original receipt through rebooking and departure from one history. |
| [Mews](https://help.mews.com/) | How many steps separate a room request from a valid assignment? | CE-06–07 and CE-17–19. Compare keyboard completion time and conflict recovery. |
| [Cloudbeds](https://myfrontdesk.cloudbeds.com/hc/en-us) | How do operators review prices and learn mobile tasks? | CE-17–22. Measure stale edits, training time and touch errors. |
| [SiteMinder](https://help.siteminder.com/) | What happens when a direct offer changes before acceptance? | CE-14 and CE-23–25. Revalidate an expired link without creating another booking. |
| [Little Hotelier](https://helpcentre.littlehotelier.com/) | How can small teams handle requests and follow-up? | CE-23–28. Measure duplicate contacts and unresolved requests per stay. |
| [Toast](https://central.toasttab.com/) | How do staff recover interrupted service, split checks and reconcile stock? | CE-09, CE-13 and CE-29–40. Simulate a lost acknowledgement during a meal redemption. |

Before each major module, Product and its delivery lead must review relevant workflows using current official material or authorised trials. Log review date, source URL, market and edition, observed steps, unknowns, exception path, baseline measure, proposed improvement and decision against the CE and R IDs. Compare a normal journey and a failure case with hotel operators. Require owner review before implementation. Design original interfaces and contracts. Do not reproduce competitor assets, text or layouts. Payroll and HR management remain excluded.

## Design constraints by milestone

Apply the profile for each [milestone](COMPETITIVE_PHASE_PLAN.md) together with [architecture](ARCHITECTURE.md) and [database conventions](DATABASE_DESIGN.md). Reuse application services within the existing host. Every persisted relationship, cache, file and worker is tenant and property scoped. Enforce permissions on the server, audit actor and reason, check versions and bind retry keys to payload hashes. Deny ambiguous historical mappings. Reports and UI never create independent prices or postings.

### 07C and 07D

Store effective tariff units, eligible types, service versions and accepted quantities on commercial lines. Pricing resolves all bases including hourly increments. Prevent a per-person base from also billing the same included adult as an extra. Keep room adjacency as scoped resource relationships, with soft requests distinct from guarantees.

Use one allocation guard for overnight, day and hourly products. Resolve local boundaries using the property zone and explicit ambiguous-time policy. Preserve sold dates and original nightly protections. Project every protected night into a blocking interval using agreed arrival, departure and cleaning rules. Reserve conservatively where boundaries are unknown. Compare half-open UTC intervals including buffers under the same transaction and resource locking order for holds, blocks, moves and confirmations. A conflict exists when each start precedes the other end. Check parent, child and pooled capacity across the entire interval. No override bypasses a physical conflict. Keep visitor quotas distinct from rooms and exclude non-night products from overnight metrics. Suppress unsupported offers on public and channel paths.

### 07E and 08A–B

Reservations records a postponement revision referencing original lines and retained credit. Commit release of only affected future allocations with the liability link and audit in one transaction. Roll back all on failure. Finance keeps the deposit as a liability until authorised application, refund or lawful disposition. Lock remaining credit by debtor, property and currency. Rebook against fresh availability with explicit price acceptance. Append balanced transfer or reversal entries without editing historical receipts. Enforce separation of duties and closed-period controls.

Finance owns service charge rules, comp approvals, document versions and daily journal projections. Keep quotations outside fiscal sequences. Restrict template publishing and redact exports. Store meal grants against accepted plan version, stay line, beneficiary, date, service and quantity. Record unique redemption and reversal references. Restaurant checks consume this balance, never the current rate description. Post only approved uncovered amounts. Deny offline redemption without an authoritative reservation of that allowance.

### 09B and 10A

Use the premium React and strict TypeScript design system, scoped preferences, versioned locale resources and role-specific guide progress. Reauthorise saved filters and clear cached data on property switch. Do not persist guest results in preferences. Management contracts return authoritative totals and conflicts. Training examples cannot reach live posting commands.

### 15A–B

Keep purpose, lawful basis, channel permission, consent evidence, withdrawal and provider message IDs with retention limits. Recheck eligibility at send time including applicable [WhatsApp policy](https://business.whatsapp.com/policy), approved templates, messaging windows and opt-outs. Separate service notices from marketing. Minimise message content, sign and expire scoped links, verify callbacks and deduplicate outbox deliveries. Reconcile uncertain provider outcomes before retry. Revoke stay access at departure. Rate-limit QR actions and require proof of stay for private data or charges. Publishing content or sending a message grants no payment authority.

### 19A–B

Store device identity, outlet, check version, item lineage, destination, recipe version, lot movements and print job IDs. Encrypt bounded local queues, expire offline grants, prohibit raw card storage and quarantine stale or revoked operations. For each device operation enforce a scoped unique inbox key and payload digest. Atomically persist the outcome and local effects with an outbox. Require unique source references at every downstream folio, stock and kitchen consumer. Replay returns the recorded result. Flag conflicting edits for reconciliation. A printer retry cannot replay a sale.

Serialise departure clearance with room posting. Require online authorisation for room exposure or block checkout until outstanding exposure is reconciled. Keep paid items immutable. Allocate rounding residuals deterministically and audit voids, waste and reprints. Restrict delivery addresses and discard them under the retention policy. Alerts read stock movements without adjusting balances.
