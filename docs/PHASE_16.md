# Phase 16 · staff pilot readiness

Scope is a single staff instance. No site, booking API, direct dispatcher, cloud provisioning or production data is included. Phase 17 owns live rehearsals. Keep the Windows Development profiles and local secrets for local use only.

## 16A–C · Identity, configuration and access

Use a dedicated Azure SQL database and system-assigned managed identity for the staff host. A separate migration identity applies reviewed changes. Limit runtime grants to required tables, procedures and metadata (including migration history). Deny schema changes. Verify the deployed user cannot alter schema, change roles or modify posted journal rows. Validate application locks under this identity. Never grant db_owner. A host with database access is a trusted boundary across properties. Keep public API identities separate. No automatic retries of financial writes after ambiguous commits. Reconcile by request ID.

Set the following through host configuration only. No deployment values or keys belong in source control.

| Setting | Pilot value |
|---|---|
| DOTNET_ENVIRONMENT and ASPNETCORE_ENVIRONMENT | Production |
| Production__StaffEnabled and PropertyScope__ReservationsEnabled | true |
| AllowedHosts | One exact HTTPS staff DNS name |
| Production__SqlServer and Production__Database | Server label only and dedicated database name |
| Production__KeyDirectory | Private persistent writable directory outside web root |
| Production__CertificatePath | Absolute private path to a mounted RSA PFX outside web root |
| Production__CertificatePassword | Secret reference for the PFX if encrypted |
| Production__ProxyIp | Exact trusted ingress peer when TLS is terminated upstream |
| Production__WorkersEnabled | false for rehearsal, true after cutover |
| Finance__NightAudit | true when automatic close is intended |
| Production__AllowFinanceOpening | false except a supervised owner opening or resume |
| EmailSettings__Enabled | Explicit false until sender, recipient and outbox review |
| Orchid__Shell | true after building Orchid |

Require HTTPS-only at ingress, including probes. The staff host rejects HTTP with status 400 after processing trusted proxy headers. Leave ASPNETCORE_FORWARDEDHEADERS_ENABLED off. Block direct origin access, overwrite forwarded headers, disable automatic trust of arbitrary proxies and verify the precise peer and client IP after a restart. Test secure cookies, login limits (20 identity writes per client IP per minute), lockout, MFA, recovery codes, role denials and property isolation. For a new property, use the [Phase 17 first-owner utility](PHASE_17_OWNER.md). Each hotel requires an active owner with MFA and each active account must resolve to one hotel. Check owners can sign in before cutover. Leave local setup, simulator, dispatcher, demo seeding and local finance flags off.

Protect the key ring and PFX separately with restrictive file permissions. Preserve both across restarts and back them up separately from data. Test decrypting an existing protected value after restart. Keep previous certificate material until a rotation rehearsal verifies old keys. Re-enter local SMTP secrets through Settings on the new installation. Never copy development key rings. Restrict access to database backups, audit logs and attachments. Set retention with the hotel before import. Do not collect raw request bodies, credential values or guest details in incident reports.

## 16D · Migration, recovery and incident drill

1. Build the tested commit. In an isolated Development tools environment with a disposable LocalDB target, run dotnet tool restore and dotnet ef migrations script --idempotent --output review.sql from RazorPagesMovie. Review every batch, schema history and Azure compatibility. The script is schema work only. It does not transfer Blue Sky data. Never run demo setup in a deployment.
2. Freeze writes and workers at source. Secure a verified backup and preserve a release manifest, prior binaries, settings and protected keys. Use a separately tested Azure-compatible logical import into an isolated database. A LocalDB .bak cannot be restored directly into Azure SQL Database. Remove synthetic guests, development accounts and pending test emails from the import plan. Validate all hotel memberships, currencies, reservations, room allocations, inventory, receipts, pending jobs, supplier balances, journal totals per currency and next business date against source totals.
3. Restore to a separate target first. CI rehearses a checksummed backup, verification, restore, DBCC CHECKDB, hotel, membership and migration checks on a generated LocalDB fixture. In Azure verify actual point-in-time retention and restore into a different database before authorizing launch. Record recovery time and last recovered transaction against agreed targets. Disable workers and outbound mail throughout recovery.
4. For an incident, close ingress, stop writers, preserve evidence and identify the last consistent write. Revoke compromised access. Restore in isolation, reconcile outstanding payments and mail claims, smoke test and obtain owner approval before switching the database and reopening ingress. Roll back binaries only with a compatible schema. If writes occurred after cutover, reconcile them before switching back. Never operate two writers or silently discard new transactions. Rehearse regional outage recovery separately.

## 16E–H · Verification and go-live gates

* Windows verification builds and publishes staff, verifies startup rejection with missing settings, checks certificate-protected data across two local host builds, runs xUnit, LocalDB, finance checks, Chromium, Orchid widths and keyboard login. The workload measures 20, 100 and 500 rooms, concurrent availability and last-room contention. Recheck tail latency and memory on the actual plan under a realistic shift. Complete manual screen-reader, keyboard, contrast and zoom review before launch.
* Persist the automatic-shift preference per property. The local database name default does not travel. Confirm missed-day catch-up, unresolved close warnings, no duplicated recurring costs and one worker instance after restart. Do not enable customer delivery during testing. Review queued work before enabling it. Use Always On for the live pilot.
* Monitor /health/live for the process and /health/ready for hotel reads and enabled job sweeps. A new instance needs one sweep before readiness. A five-minute gap in mail or audit sweeps or 35 minutes for expenses fails readiness. A heartbeat does not prove individual jobs succeeded. Monitor property failures, stuck shifts, outbox retries, 429s and 5xx trace IDs. Keep probes on the allowed host and restrict probe frequency upstream. Investigate failures before restarting. Avoid paid monitoring until costs are reviewed.
* No automatic deployment. Record release SHA, approved monthly cost, tested restore, validated proxy, least privilege, owner sign-in, certificate continuity, worker restart, migration reconciliation, accessibility and load evidence before a go decision. Local Windows results do not verify Azure identity, TLS, Azure SQL execution, Linux rendering or disaster recovery.
