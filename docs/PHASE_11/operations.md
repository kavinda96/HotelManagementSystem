# Direct requests · operator guide

## Trust boundaries and permissions

| Action | Required in addition to active property membership and MFA |
|---|---|
| Read inbox, inspect history, record notes, email or resend | direct.review |
| Confirm without advance | direct.review, direct.approve, create |
| Offer alternative dates, published types or updated prices | direct.review, direct.revise |
| Decline or cancel unconfirmed request | direct.review, direct.decline |
| Request payment | direct.review, direct.deposit and manual verification enabled |
| Verify receipt and confirm | direct.review, direct.verify, direct.approve, create, payment deposit rights and financial checks |
| Change policy | direct.review, direct.policy |

Owners have all actions. Managers get review and operational actions by default. Other staff require explicit grants. Use Users & access to restrict grants. Review the staff inbox from All pages → Booking requests. Set the reservations email, cancellation terms, deadline and maximum hold count. Use the same currency as the advertised rate. With both blocking switches off a pending stay leaves the calendar open. A guest revisiting an offer must accept its exact version and staff must still confirm. An offer is priced from the current website source and the published standard rate. Private partner plans and manual price overrides are excluded.

## Security and verification

| Threat | Boundary | Remaining validation |
|---|---|---|
| Cross-hotel disclosure | Exact HTTPS host binding, USER_NAME mapping, tenant and hotel predicates, composite keys, one dedicated identity per deployment | Test real ingress, SQL principal grants, audit access and key recovery |
| Customer tampering | Explicit JSON types reject unknown fields. Status, price, tax and allocations come from the private engine | Fuzz malformed and oversized input before opening |
| Duplicate bookings | Random secret per journey, unique digest and scoped reference, revision checks, transaction-owned inventory lock, unique stay link | Rehearse lost responses and failover under traffic |
| Stolen reference | Require a 256-bit secret in a header. Reference and email cannot retrieve anything | Never log the header, guest codes or raw payloads. Rotate credentials and enforce TLS |
| Resource abuse | Kestrel size cap, IP window, concurrency cap, SQL minute budget, quote, guest and active limits, hold deadline and room cap | Adaptive Turnstile by default on mutating intake. Verify hostname, credentials, reverse proxy behavior, external quotas and alerts |
| Email abuse | Separate guest and hotel templates, protected SQL queue, worker compare-and-swap, no synchronous SMTP, manual retry | Check consent, provider acceptance and delivery failure reconciliation. Never retry an ambiguous SMTP outcome blindly |
| Reporting | Separate request and offer documents. Only conversion calls SaleWriter. Only verified money calls BookingAdvance | Reconcile cancellation, refunds, FX and business date at pilot |
| Emergency | Disable DirectSites.Enabled, Public:Enabled or set Direct:Suspended. Deadlines continue to expire | Test worker outage and recovery with operations staff |

## Schema and recovery

Stop writers and workers. Back up SQL, App_Data and the ASP.NET protection key ring together. Restore a disposable copy first. From RazorPagesMovie run dotnet tool restore then dotnet ef database update 20261225090000_DirectRequests with the explicit test connection. Check the migration history and apply twice on the copy. The migration creates DirectPolicies, BookingRequests, DirectEvents, DirectSites, DirectCommands, the PublicBooking procedure and KeeperBookingApi role. No hotel or API principal is enabled. No change to recognized revenue or historical reservations.

Use a separate SQL user with no base table grants and only KeeperBookingApi membership for the API. A DBA provisions exactly one DirectSites row mapping database USER_NAME(), domain, tenant and hotel. Keep disabled until the environment has passed acceptance. Use the existing staff database principal for the private worker. Never share the staff connection string or ASP.NET key ring with the public process. The public connection setting is ConnectionStrings__BookingApi. The domain is Public__Domain, without a scheme or port. Public__Enabled and staff Direct__Dispatcher both default off. Use HTTPS. Public__Challenge defaults on and requires Public__TurnstileSecret. Only disable challenges in isolated synthetic tests. Use disposable test data and a local mail sink with outbound networking blocked. The staff worker requires scoped mode. Phase 12 should call the API from the website backend, keeping the session key out of query strings, analytics and browser storage.

Disable ingress first on recovery. Drain or quarantine the mailbox and reconcile confirmed stays, verified funds, holds and accepted SMTP jobs before restoring. Never drop these tables to roll back. Restore the matched pre-upgrade backup with the previous build, preserve intervening business transactions and reconcile before reopening.

## Readiness gates

- Validate each hotel domain, TLS, SQL login and least privilege in staging. Exercise cross-site denial, outage and restore.
- Approve published types, rates, minimum notice, maximum occupancy, deposit rules, currency, guest disclosures and consent. Complete missing identity and address at reception.
- Verify anti-bot service, edge limits, queue latency, denial telemetry, SQL capacity, retention and guest data deletion policy. Mailbox payloads briefly contain personal information. Require encryption at rest and restricted backup access.
- Test protected mail migration and mail provider failover, manual verification including closed shifts, late payments and refunds. Online payments, OTA and website rollout remain separate phases.
- Monitor stopped workers, rejected commands and unresolved email jobs. A timeout is ambiguous. Retrieve using the same capability before any retry.
