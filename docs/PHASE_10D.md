# Phase 10D · reservation payments

Use Billing to record money already exchanged. Before finalization choose Record advance. After finalization choose Receive payment. Use one receipt per method. Expand a specific receipt's refund action to return money using the original method, with a reason and the configured staff approval. No card processing or storage of card details. Do not put sensitive information in references.

The folio and invoice show each receipt and refund in hotel time. R identifies a standalone receipt and J a journal transaction. Charges stay unchanged. The current settlement section on reprints can change as guests pay. Net paid counts tender movements once, excludes internal application of advances and displays credit transfers separately. Only the invoice currency offsets charges. Draft bills contain posted items only. Company and receivable actions remain separate from guest payments.

When books are inactive or paused the property writes immutable StayReceipts with no journal, shift or FX requirement. Opening or resuming requires resolving outstanding standalone advances first. Existing invoices outside active books require opening reconciliation. Opening does not import old transactions. When active, existing shift, conversion, approval, reversal and day controls continue to apply.

## Verification and rollout

- Apply 20261221090000_StayReceipts to a disposable migrated copy first. Verify existing invoices and row counts. Down refuses to remove recorded receipts. Preserve data and roll forward if receipts exist.
- Validate a 10,500 LKR invoice after a 4,500 advance, a mixed room and extras payment, partial refund and excessive refund rejection.
- With accounting off verify an advance, retry, checkout, final bill, payment, refund, both statement views and private note exclusion. Verify normal Finance activation remains restricted.
- Keep the same permissions and property scope. Never enable accounting or migrate a live hotel as part of CI.

## Multi-room and partner confirmation

Under Guest & confirm, check Advance payment received only for money already collected. Select the method and enter an optional non-sensitive reference. The held quote sets the maximum. The remaining room balance is an estimate until checkout. For partner-paid rooms the receipt is guest credit for extras only. The hold, reservation and advance commit together, and a changed replay cannot charge the guest again.

If accounting is active, use the displayed accounting day. An authorised cashier can explicitly start a zero-cash shift with collection. A manager with permission can enter the missing daily exchange rate there. To start with cash, use Finance first. No rate is assumed and no automatic day close occurs. When books are inactive or paused neither setup step is required.

Acceptance includes resuming a held two-room quote, collecting and refunding a card advance while books are inactive, and taking USD with a new daily rate and shift under LKR books. The synthetic rate in tests is never a production default.

## Shared Quick Booking advance

Quick Booking and the multi-room builder share the optional payment fields and balance calculation. The Quick Booking amount is checked against the server quote before booking and receipt commit. A currency change resets payment details. Direct reservations show an estimated balance and third-party stays show a guest-credit explanation. Leaving the checkbox clear submits no advance. Verify the receipt in Billing, including privacy of the reference on guest copies.
