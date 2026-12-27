# Phase 15 — Hotel supplies

Open Finance → Inventory & stock. The room inventory engine continues to manage accommodation only.

* 15A. Add an item with one permanent unit and minimum quantity. Add categories, locations and units in Setup.
* 15B. Maintain suppliers in Expenses. Create one purchase order per product with an agreed unit price and LKR or USD. Cancel a remaining quantity with a reason.
* 15C. Enter and approve the supplier invoice once in Expenses. Receive each delivery against its order and matching bill. Select the invoice and enter the batch reference and expiry. Each receipt has its own GRN number. A single bill can cover multiple lines. Fully return untouched receipts before reversing an incorrect bill.
* 15D. Open Lots to move goods into a department or issue them for consumption. Transfers retain origin and value.
* 15E. Count replaces the selected positive lot balance with an observed quantity. Use Waste to remove spoilage. Both require a reason.
* 15F. At or below the minimum triggers a reorder alert. Expiry alerts include the next 30 days and expired lots. Expiry is inclusive in hotel time. Expired goods cannot be transferred or issued.
* 15G. Purchase-basis reporting continues through approved Phase 14 bills. No automatic second cost on issue. No inventory asset journal or cost-of-sales accounting. Keep currencies separate. Three decimals for units and four for prices. Round cumulative receipt value to cents away from zero. Allocate movement cost proportionally and move the remaining cents on depletion.
* 15H. Movements records actor, time and source. Reports shows current balances and monthly consumption. Ledger export includes both sides of transfers.

## Access and verification

Only unrestricted property accounts with stock.view enter. Managers and owners have access by default. stock.manage controls setup, counts and waste. stock.move controls transfer and issue. stock.buy requires Expenses access and controls orders and receipts. finance.read enables valuation. Excel additionally requires reports.

Apply 20261228090000_StockLedger after backing up and testing restore. Additive SQL table, no seed or backfill. Roll back code before accepting writes. After use, preserve the ledger and linked bills and repair forward. Downgrading the schema drops history. Never downgrade a live register without an approved recovery plan.

Verify on disposable LocalDB that competing issues cannot overspend, foreign properties cannot access stock, receipts reconcile to the approved bill and a transfer leaves total value unchanged. The stock event history is replayed per property. Benchmark large histories before rollout.
