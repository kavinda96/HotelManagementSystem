# Hotel activity

Open Users & access → Audit log as the owner. Select the hotel's calendar date. Search by staff login using the user selector, by action text, or by reservation number (for example #40). Use Confirmed changes to hide page visits and submissions. Inspect opens technical details. Trace request finds related records for that hotel and date.

The viewer reads this server's App_Data/audit JSONL files. Preserve these outside the public web root and restrict host access. It resolves logins from current hotel membership and looks up receipt and journal numbers for displayed payments. The role is captured at request time when available. Older records and unknown accounts can lack these details.

Confirmed events cover EF saves and explicitly instrumented guest, housekeeping, staff and financial writes after an application transaction commits. A submission or HTTP redirect alone is never evidence of a completed change. Uninstrumented SQL, browser-only actions, external database changes and events without hotel scope are outside confirmed coverage. This is an operational log, not a tamper-proof ledger. A server failure between commit and file append may leave a gap. No historical successes are inferred from pending changes.
