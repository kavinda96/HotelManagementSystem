# Guest operations

Apply EF migration 20261223090000_AdvanceAssignments to the intended database before running this build. It adds a transfer allocation table and an effective receipt view. It does not enable accounting, send emails or rewrite historical receipts. Downgrade refuses to drop allocations after use.

## Release and refunds

Owners can configure guest settings in Property settings. All fee settings start at zero. A positive cancellation or no-show percentage applies to the remaining advance. Otherwise the fixed amount for the stay currency applies. Early cancellation can waive the fee. The recommendation is capped at the advance. Check the terms accepted by the guest before releasing a stay. An approved release snapshots the estimate for managed hotels. This is guidance only and does not recognize revenue or automatically withhold or return funds.

Open Billing and record the actual refund against the original payment. For replacement stays, register the same primary guest on both bookings before cancellation. Transfer requires an active replacement in the same hotel and currency, approval and financial adjustment rights. In standalone mode select one whole untouched original advance at a time. A reassigned advance cannot be moved again. In active accounting mode use the journal transfer amount and rate controls. No new money is collected for a transfer.

## Communications

For a finalized active stay with matching charges, open Billing → Invoice → Email invoice. Review the itemized email body and recipient before sending. The server rebuilds the invoice and checks the preview on submission. Use Print / Save PDF separately for a PDF copy.

Use Billing → Guest documents to preview, print or save a PDF. The dashboard lists tomorrow’s arrivals and today's checkouts, up to 50 entries. This is a manual review list and includes previously contacted stays. Confirm the address and check the audit log before sending. No scheduled or bulk send runs. For mail, explicitly enable EmailSettings:Enabled and configure hotel SMTP with authenticated STARTTLS. Acceptance by the server does not guarantee delivery. No recipient, message body or password is written to activity details.

## Review

Run Windows verification against synthetic data. The suite covers guest settings, release calculations, document previews, staff roles, money movement and the accounting-disabled transfer lifecycle. Live SMTP and production data are outside this suite.
