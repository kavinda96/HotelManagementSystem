# Phase 13A–H • Management reporting

This branch brings forward operational analytics from roadmap 20C by owner request. Gateway work remains deferred. No schema migration. Turn off scheduled reports before downgrading. Existing report, reconciliation, journal, audit and finance routes remain available.

## Runbook

Open Reports → Reports & analytics. Existing reports access plus section-specific rights are required, including on direct download URLs. Owners configure the daily email in Exports & schedules. Confirm that the recipient is authorized before enabling. The protected hotel outbox and live mail worker must be configured. No delivery is enabled by default. The scheduler queues at or after the selected local hour once per local day. A missed full day is not backfilled. The email is an aggregate summary. Use the daily PDF for the detailed register. The browser remembers a favourite per hotel and section, omitting search text and staff filters.

## Data contract

* Operational periods are inclusive local dates up to 366 days. Compare with the preceding equal number of days. Financial shifts use the accounting date instead.
* Sales are finalized invoice totals at checkout, not accounting accruals. Tender totals use receipt recording time. Refunds and reversals are signed. Internal transfers do not increase cash. Journal and standalone receipts follow Billing. Current balances include on-account debt separately from credit. A cancellation fee proposal is not a realized collection.
* Current sellable inventory and unreleased maintenance are projected onto past dates. Occupancy counts distinct physical rooms, not bed capacity. Future bars include confirmed bookings, not request holds. Gross rate KPIs use available nightly snapshots. TRevPAR is a checkout-based proxy. Different currencies are never summed. Only linked guest profiles contribute preferences. Finalized spend attributes each stay once to its first registered guest when available. Country refers to the booking field, not verified nationality. Repeat guests require explicit registration links. Partner commission requires saved pricing evidence.
* Filters for source, status, partner and room select reservation cohorts. Whole invoices remain intact. Nightly rates follow the room and room type filters. Occupancy and free rooms include all active stays for the selected rooms, even when sales filters exclude bookings. Tender and cashier affect payment rows. Cashier also filters shift events. Website conversion follows the currency filter across all channels and rooms. A 15,000 stay guard prevents partial aggregate outputs. Detailed PDF export is limited to 2,000 rows.
* Confirmation dates, missing guest links, detailed child ages, partner statements and historical inventory not present in source data must not be inferred. The forecast is on books, not a statistical prediction.

## Acceptance

Exercise owner and denied direct paths, export types, retained advance corrections, zero capacity, mobile widths and existing Windows SQL and browser suites with synthetic data. Before production verify scheduled delivery with a sandbox inbox and property-specific permissions. Reconcile daily sample results to Billing. Validate large property query plans, PDF fonts and local data retention policies.
