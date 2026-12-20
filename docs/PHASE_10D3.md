# Billing refinement

Use Charge to room by default. Paid now records money already received, never processes a card. Pay item settles a previously posted in-house extra. Each item payment uses the existing scoped transaction, receipt version, request ID, server-validated price and cashier controls. The immutable reserved reference KEEPER/extra/v1/{bill line id} associates a receipt with its charge within a stay. Refund before voiding a paid line. Keep both original transactions. When accounting is active, collected money uses the existing credit allocation at invoice issue.

Acceptance requires intact charge totals, one deduction per receipt, rollback on price mismatch, replay rejection, visible item and payment history, original-method refunds, and a zero guest balance at close. No migration.
