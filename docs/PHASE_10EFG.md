# Guest operations

Apply EF migration 20261223090000_AdvanceAssignments to the intended database before running this build. It adds a transfer allocation table and an effective receipt view. It does not enable accounting, send emails or rewrite historical receipts. Downgrade refuses to drop allocations after use.

## Release and refunds

Owners can configure guest settings in Property settings. All fee settings start at zero. A positive cancellation or no-show percentage applies to the remaining advance. Otherwise the fixed amount for the stay currency applies. Early cancellation can waive the fee. The recommendation is capped at the advance. Check the terms accepted by the guest before releasing a stay. An approved release snapshots the estimate for managed hotels. This is guidance only and does not recognize revenue or automatically withhold or return funds.

Open Billing and record the actual refund against the original payment. For replacement stays, register the same primary guest on both bookings before cancellation. Transfer requires an active replacement in the same hotel and currency, approval and financial adjustment rights. In standalone mode select one whole untouched original advance at a time. A reassigned advance cannot be moved again. In active accounting mode use the journal transfer amount and rate controls. No new money is collected for a transfer.

## Communications

## Optional hotel mail

Under Property settings → Email, owners can switch between Configuration and Delivery history. Guest emails use hotel branding, occasion-specific headings and stay information. In Configuration owners can enable email, set a sender, app password, signature and individual automatic triggers. Use authenticated STARTTLS (587 or 2525), Gmail, Office365 or Brevo SMTP or configure additional trusted EmailSettings:AllowedHosts (comma separated). Server EmailSettings:Enabled must explicitly be true. Leave off in test environments. Test sends go to the configured sender. Invitations require the invitation trigger. Guest copies are HTML plus plain text, invoices include a Windows Arial PDF. Staff can still print without email.

The scoped app must be running for background mail and tomorrow reminders. Keep App_Data/delivery and ASP.NET Data Protection keys private, persistent and backed up on the same Windows host. Jobs are isolated by database and property. Keep separate storage per deployment. No automatic retry after uncertain acceptance. Review the latest 100 attempts, check the SMTP provider and retry in history. Reissue invitations separately. Expired jobs older than 24 hours are skipped. Storage errors are logged separately, so check logs after disk failures. No historical event backfill.

For a finalized active stay with matching charges, open Billing → Invoice → Email invoice. Review the itemized email body and recipient before sending. The server rebuilds the invoice and checks the preview on submission. A PDF copy is attached.

Use Billing → Guest documents to preview, print or save a PDF. Open Notifications in the Orchid header for tomorrow’s arrival reminders, today’s checkout messages, late arrivals and approvals permitted for your role. The badge refreshes on page load. Queued, sending and SMTP-accepted messages for the hotel day leave the pending list. Mark as done or dismiss clears a reminder for this staff member and hotel in the current browser only. Restore it under Cleared while it is still due. This does not cancel scheduled mail. Owners can review delivery problems from the latest 100 attempts in Email delivery history. For mail, explicitly enable EmailSettings:Enabled and configure hotel SMTP with authenticated STARTTLS. Acceptance by the server does not guarantee delivery. No recipient, message body or password is written to activity details.

## Review

Run Windows verification against synthetic data. The suite covers guest settings, release calculations, document previews, staff roles, money movement and the accounting-disabled transfer lifecycle. Live SMTP and production data are outside this suite.

## Phase 10 development acceptance

Verify staff permissions, booking channels, settlement with and without accounting, manager review, and guest documents against disposable databases. A correction, reversal or transfer alone must never offer a refund receipt or trigger a refund email. Recorded refunds must remain visible with their signed amount. Guest previews must exclude staff notes. Run the Windows workflow including mobile and both Orchid themes before integrating into development. Staged imports remain on the roadmap separately. This release retains single-property access.
