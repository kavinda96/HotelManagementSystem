# Stability review and release checks

These changes use the existing database schema. No migration, automated purge or new hosting service is required. Retain a known-good app package and confirm database recovery before release. Do not test writes on production.

## Inventory and search

Daily inventory and room/type occupancy count physical nights up to actual checkout for checked-out and finalized stays. A same-day checkout uses zero overnight nights. Invalid or missing checkout dates fall back to the assignment end. Scheduled dates, contract totals, payments and historical invoices remain unchanged. Check an early departure followed by a new booking on the released night. The report should show the new booking as reserved, not stayed. Check the same case across a planned split.

Desk recommendations reuse eligible plans within one request. Smart allocation retains ten continuous and ten split options with stable ordering. Pair evaluation still grows quadratically. Validate the search benchmark on an idle machine and review the actual timings before release.

## Email recovery

Live automatic notifications use the existing unique hotel event key. If enqueue throws, the existing protected job importer can replay an encrypted job from App_Data/delivery when the mail worker runs. Keep that folder writable, private, persistent across deployments and backed up alongside the separate data protection key ring. Monitor deferred mail warnings, enqueue errors and old .job files. Check the delivery history before any manual resend. Rollback must preserve the folder and key ring. Manual messages and direct API mail retain their existing paths.

This covers failed SQL insertion after commit. A process crash between commit and enqueue, unavailable keys, or simultaneous SQL and filesystem failure can still lose a notice. A transactional outbox would require a separate review of booking transaction and failure semantics. Never repeat a payment or booking to retry mail.

## Audit retention

Keep originals indefinitely pending an approved retention schedule. The standalone operator tool reads dbo.AuditEvents for one tenant and hotel. Give the operator only authorized database read access. It is separate from hotel staff permissions. It does not include unscoped events, audit fallback files, journals or recovery tables. Preserve those separately.

Supply KEEPER_AUDIT_READONLY from a secret store and KEEPER_ARCHIVE_KEY as a separately backed-up, random 32-byte base64 key. Never pass secrets as arguments. Use a restricted backup directory outside the app and repository. Example PowerShell with verified IDs and a chosen alert threshold in MiB:

```powershell
$day = [DateTime]::UtcNow.AddDays(-1).ToString('yyyy-MM-dd')
$file = Join-Path $backupDirectory "$tenant-$hotel-$day.keeper"
dotnet run --project tools/AuditArchive -- $tenant $hotel $day 256 $file
$archiveStatus = $LASTEXITCODE
if ($archiveStatus -eq 1) { throw "Archive failed" }
dotnet run --project tools/AuditArchive -- verify $file
if ($LASTEXITCODE) { throw "Archive verification failed" }
if ($archiveStatus -eq 2) { Write-Warning "Review audit storage growth" }
```

Omit the file for monitoring only. The threshold measures all SQL document bytes for the hotel, excluding indexes and database overhead. The encrypted archive contains a single completed UTC day, capped at 64 MiB serialized. Existing files are never overwritten. Use a new filename for late events. Verify backup readability and reconcile counts separately. The tool cannot shrink SQL storage. Scheduling and alert routing are operator tasks and are not activated automatically.

## Release gate

Run scripts/Test-KeeperStability.ps1 from a dedicated Windows test checkout. It starts LocalDB, checks the full test count and runs booking races, property isolation, finance, browser workloads and archive self-test. Also rehearse a mail outage on a disposable instance with a test mailbox. Confirm the protected job imports once on recovery and another hotel's history stays empty. Check a two-hotel archive with synthetic audit events, wrong key rejection, threshold exit codes and originals unchanged. Do not release if these checks fail.

## Review evidence

- Quick Booking checks conflicts inside a serializable transaction in Pages/Reserve/Create.cshtml.cs. The overlap query uses active booked and in-house allocations. The report projection is separate from that guard.
- Operational payments in Services/StayPayments.cs look up a prior request and validate its fingerprint, reservation, currency and refund source. No payment amounts or journal posting rules were changed.
- Data/RazorPagesMovieContext.cs filters scoped rows by both tenant and hotel and validates ownership on writes. These checks depend on scoped mode. The archive utility bypasses EF and must run with a restricted operator identity. Do not give its credentials to staff.
- LocalDB tests cover competing room creates, concurrent checkout, membership checks and split saves. A skipped test is not evidence that these invariants hold on the target server.
- Removed a detached middleware builder instantiated in a Razor view. It was never run as a request pipeline. Razor Pages antiforgery validation remains in place. Required EF properties remain required and are populated by materialization or model binding.
