# Billing refinement

Use Charge to room by default. Paid now records money already received, never processes a card. Pay item settles a previously posted in-house extra. Each item payment uses the existing scoped transaction, receipt version, request ID, server-validated price and cashier controls. The immutable reserved reference KEEPER/extra/v1/{bill line id} associates a receipt with its charge within a stay. Refund before voiding a paid line. Keep both original transactions. When accounting is active, collected money uses the existing credit allocation at invoice issue.

Acceptance requires intact charge totals, one deduction per receipt, rollback on price mismatch, replay rejection, visible item and payment history, original-method refunds, and a zero guest balance at close. No migration.

## Automatic night audit

When an authorised closer opens Billing or Finance with an overdue active ledger, the page posts the scoped, antiforgery-protected close request. Each successful close refreshes the page for the next day. This runs on page visits, not on a background clock. An edited page asks for a refresh. A discrepancy stops catch-up and displays the normal close reason. Resolve open shifts with actual counts, resolve outstanding stays and differences in Finance, then revisit the page. No auto-opening, rate inference, approval or historical date changes. A closed day is a permanent journal entry. Future, inactive and paused books do not auto-close.
