# Phase 14 — Expenses and profitability

## Staff guide

Open All pages → Finance → Expenses. Enter shift drawer spending once in Finance. Expenses records separate operating bills and payments outside that drawer. No drawer or journal transaction is created by this register.

* A — Reviewers add categories and rename them prospectively. Use a slash for a subcategory, for example Utilities / Water. Past bills keep their original label.
* B — Add a dated bill with supplier, invoice reference, category and optional PDF, PNG or JPEG up to 2 MiB. Search by description, supplier, category or invoice number. A reviewer corrects an erroneous bill by reversing payments, reversing the bill with a reason and entering a replacement. History remains available.
* C — Add suppliers by name. Record partial or full payments. The supplier totals show current approved debt by currency. Reports → Profitability → Outstanding now shows days overdue.
* D — A reviewer schedules monthly bills. The staff host checks every 15 minutes and catches up missed months on restart. A January 31 start produces February month-end and March 31. The original due-date offset is preserved. Stop affects future generation. Never pay from a schedule automatically.
* E — A reviewer records external float funding in Petty cash. Pay an approved bill using Petty cash to reduce the balance. Reversing all settlements restores only the petty cash component. Transfers do not affect profit.
* F — Owners set thresholds per currency under Approvals. Off by default. A staff member's individual spending limit can still require review. Above the automatic ceiling requires independent review. At or above the owner threshold requires a different owner from the submitting user. Configure a second owner before entering such bills as owner. The existing shift approval process remains independent.
* G — Profitability shows finalized checkout sales less approved bill costs and drawer expense postings by business date. Reversals restate bill costs. Net movement uses guest receipts minus actual payments by day including corrections. CPOR divides costs by stayed room nights. GOPPAR divides operating result by available room nights. These estimates depend on complete cost entry. There is no FX conversion or statutory general ledger integration. Use the table selector for monthly, supplier, staff and category detail and CSV, Excel or PDF export.
* H — Overdue and approval alerts link to filtered lists. The Daily Manager Report and its existing scheduled summary include operational cost, profit and payment cards. Review the configured recipient before enabling automatic delivery.

## Controls and operations

Unrestricted property scope plus expense and finance.read grants access. The approve right controls master data, reversals, schedules and float. Only the owner configures rules. Reports additionally require reports and guest.view. Receipt downloads use the same property and access checks, attachment disposition and no-store. Signature checks do not scan for malware. Add scanning before accepting untrusted files.

Back up and restore-test the database. Apply migration 20261227090000_ExpenseEvents to a staging copy with the usual EF migration process before starting the staff app. The new table is initially empty. Keep public API identities away from this table. Serialized property writes, a unique scoped command ID and a revision check protect against stale and duplicate submissions. Protect backups containing receipt files. The event stream is replayed on register and report reads. Benchmark large portfolios and add projections before high-volume rollout.

For rollback stop staff writers and preserve the event table including receipts. Revert application code first. Downgrade to 20261226090000_HotelWebsites only on disposable databases or after verified export and explicit approval to drop all expense history. No data conversion is required for the existing journal.
