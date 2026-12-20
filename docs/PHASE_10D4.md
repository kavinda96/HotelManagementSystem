# 10D.4 acceptance and operation

Blue Sky runs the audit while the app is running, on startup and at minute boundaries. Finance:NightAudit=false disables the worker. Other approved scoped rehearsals require explicit opt-in. The worker never opens or resumes books. Stop the app overnight and it catches up one completed hotel-local day per minute on restart. An always-on process is necessary for midnight execution.

Each hotel has a separate context. The finance transaction lock and rechecked day prevent duplicate closes. system:night-audit can only initiate Close. Outstanding stays, uncounted shifts, variance approvals and treasury checks still gate closure. Review overdue days in Finance. Correct the underlying issue and the next sweep retries.

For quick and multi-room bookings use Record advance before checkout for money received. With positive net receipts open Receipt and print or save PDF. Direct bookings show the remaining estimate including posted extras. Partner rates stay private. Checkout restores guest bill and final invoice behavior. No new payment or change to invoice numbering occurs on print. Shared field names align. Quick booking counts children in the total, while multi-room uses adults plus child ages and infants.
