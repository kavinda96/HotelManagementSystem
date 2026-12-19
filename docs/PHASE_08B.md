# Phase 08B · Optional accounting at the desk

Accounting stays off for unopened hotels. A manager controls opening and pausing for each property in Finance. Pausing requires balanced accounts and a closed day. Older invoices and activity during a pause are outside the journal. Turning off permission to open books does not pause an active ledger.

## Desk routine

1. Check the business date. A manager verifies starting balances once and supplies the daily conversion rate for foreign receipts. Cashiers open a shift per currency. Use Finance for actual opening cash or Billing for a zero float.
2. Leave Advance received blank for an unpaid booking. On Quick booking, enter any actual advance and method. For other booking paths, open the saved reservation in Billing. A failed advance cancels the combined Quick booking submission. Confirm the reservation and journal before retrying after connection loss.
3. In Billing, record each additional receipt once. Use the payment processor reference if available. Never enter card or identity details. The bank and terminal operate separately. Before finalization receipts are liabilities. Night audit can recognize occupied nights, and finalization posts the remaining invoice charges and applies available credit to Room then Guest. Company folios require explicit routing.
4. Record partial payments separately by method. Use the company or named receivable option for a debtor payment. A booking partner identifies the source of the stay, which can differ from the payer. Check Journal & shifts for receipts, staff, source entries, rates and booking partner references.
5. Managers return unused advances or refund payments against the original method with a reason. A payment refund reopens debt. For applied credit review the Apply entry in Finance, reverse the allocation if appropriate, return unused credit and reapply retained credit. Do not refund a second time at the terminal. Use Finance for transferred credit, corrections, expense records and debtor setup.
6. Count actual cash, reconcile each tender, resolve differences and close through Finance. Opening plus movement gives the end balance by currency. Cash includes drawers and safe. Verify the actual statement independently. Never assume the ledger knows the physical count.

## Acceptance on isolated data

- With accounting off or paused, book, check in, check out, finalize and print without opening a shift. No settlement form or invoice journal should appear.
- On an enabled hotel, take 40 by card on a 100 stay. Finalize once, expect 60 due. Take 20 cash and 40 bank. Refund 5 against bank and expect 5 due. Repeat a request with its original key and verify a single effect.
- Test an excess advance, a changed daily exchange rate, an unauthorized refund and a second hotel. Confirm protected company amounts, unused credit, original tender limits, separate daily totals and no cross-property entries.
- Run tests/FinanceChecks, the SQL Server xUnit suite and the scoped browser run on a disposable LocalDB instance. Never run the fixtures on a working hotel.

Active accounting keeps financial validation in the checkout transaction. Missing rates or inconsistent balances can prevent finalization until resolved. No payment gateway, automatic bank import, or automatic closing based on guessed cash balances is included.
