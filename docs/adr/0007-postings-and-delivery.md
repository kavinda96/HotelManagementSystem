# ADR 0007 · Financial postings and reliable delivery

Proposed · R08, R13–15, G08 · extends [ADR 0004](0004-payment-and-channel-provider-abstractions.md)

A timeout can occur after settlement or commit. Reject mutable balance-only accounting and synchronous retries of ambiguous remote operations. Use balanced append-only journals and scoped unique source references. Commit the command receipt, state and outbox in one SQL transaction. Reverse by reference with author, reason and approval.

Workers lease due messages, use stable remote keys, renew or expire leases and retry with bounded backoff and jitter. Persist verified inbound receipts before acknowledgement. Deduplicate processing in the same transaction as local effects. On unknown outcome inquire first. Quarantine exhausted or contradictory events for authorised reconciliation. Record replay decisions. Transport is at least once. Never promise exactly-once network delivery.

This adds queue monitoring, reconciliation work and retention costs. Test crashes before acknowledgement and after remote success. Reopen this choice if measured throughput exceeds SQL capacity.
