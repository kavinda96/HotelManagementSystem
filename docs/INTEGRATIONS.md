# Integrations

The current app has hotel-info/SMTP configuration and an optional exchange-rate timer. It has no payment or channel integration. Development keeps outbound SMTP and rate refresh disabled by default. Replace the process-local timer and in-place rate changes only in their approved phases. Provider access and field mappings remain unverified until sandbox tests and commercial review.

## Payments

Expose provider-neutral commands for sessions, payment links, inquiry, capture if supported, refunds, and reconciliation. Model deposits and full payments as allocations to a scoped folio. Each hotel references its own merchant credential and settlement account. No raw card data or CVV is accepted or stored. The browser uses a provider-hosted payment flow. PayHere is the initial candidate, subject to sandbox validation of capabilities, settlement currencies, refunds, notifications, regional eligibility, and commercial terms.

Create an expiring inventory hold and server-computed quote. Persist payment intent, merchant, amount, currency, accepted quote version and correlation ID before provider calls. Treat redirects as presentation only. Validate callback signature with the provider adapter and expected merchant secret, then verify tenant/property, merchant, reference, amount and currency against the stored intent. Verify raw-message semantics per the provider contract. Use a constant-time signature comparison where applicable. Durably store a minimized event receipt under a provider/merchant/event uniqueness key before processing. When a provider lacks a stable event ID, derive a documented deduplication key and reconcile against provider state. Replays return the recorded result without duplicating ledger postings. Handle reordered callbacks through allowed state transitions and inquiry.

A payment that clears after a hold expired must not silently recreate availability or confirm a conflicting room. Route it to exception handling, controlled rebooking when safe, or an auditable refund. Model partial refunds, chargebacks, currencies and settlement exceptions as distinct records; reconcile provider statements against the ledger and assign follow-up ownership. Keep SaaS subscription merchants, webhooks, records and ledger flows separate.

## Channel connectivity

Aiosell is a proposed intermediary. Verify partnership approval, supported OTAs, property-by-property capabilities, mappings, rate limits, test feeds, fees and operational support before development. Do not assume direct API access to Booking.com, Agoda, Expedia or Airbnb.

A provider-neutral mapping ties provider, tenant, property, remote listing, room category and rate plan to verified local inventory. Import reservation creates, modifications and cancellations through the same inventory rules. Persist an inbox keyed by provider/property/event or a stable reservation/revision identity. Track booking restrictions, allotments, rate and inventory changes in the outbox with scoped mappings and versioned payloads. Handle ordering, echo suppression, duplicate detection and conflict quarantine. Conflicting imports create an alert and reconciliation case rather than forcing a second booking.

Use backoff with jitter, provider rate limits, idempotent retry, stale-message detection, dead-letter review, reconciliation against provider state, and a permissioned manual resynchronization with preview and audit. Track stale inventory and unresolved overbooking risk; fail closed when configuration or inventory ownership is uncertain. An acknowledged push does not establish current OTA inventory.

## Shared job protocol

Persist state changes and scoped outbox events atomically with application writes. Dispatch after commit using leased claims, at-least-once delivery and deduplication. Acknowledge verified inbound events only after durable acceptance. Store redacted error metadata, surface retries and dead letters, and test crash recovery, signature failures, late events, duplicate events, tenant mismatch, and provider timeouts.
