# Phase 7 operations review

## Deployment and recovery

Review PRs 10, 11 and 12 together, in order. PropertyOperations adds SQL-owned tables and a scoped unique index after CommercialDesk. No guest records are inferred from booking contacts. No room is deemed inspected by migration. Stop older writers, verify the server and database selected by EF, make a checksum backup outside the repo and test an independent restore. Keep all private reports and backups outside source control.

From RazorPagesMovie in Windows Developer PowerShell, run the following with the development database at CommercialDesk. Use the actual project path and a private directory for the review script.

```powershell
dotnet build
dotnet ef migrations list
dotnet run --project ../tools/LocalDbAudit -- HotelBlueSkyDev --catalogue-rehearsal
dotnet ef migrations script 20261215120000_CommercialDesk 20261216090000_PropertyOperations --output "$env:TEMP\keeper-operations.sql"
```

Review the SQL, expected database, backup and restore results. The rehearsal upgrades a disposable copy twice and compares fingerprints with a second restore. For a separately approved upgrade only, use `dotnet ef database update 20261216090000_PropertyOperations` against the verified target. Do not mix builds or apply intermediate versions of the draft migration. Check the migration list again. Compare reservation, assignment and invoice controls by property and currency. Retain the pre-upgrade backup. For failure, stop writes, preserve the failed copy, restore and reconcile in isolation before switching applications. Replay and reconcile any intervening sales. Down intentionally refuses to discard operational evidence.

## Staff review under All reservations

- **Guest directory**. Search by name or contact. Verify identity independently before linking a guest by reservation and guest number. Use synthetic details during testing. The lead guest remains the original booking contact. Names and shared phone numbers alone do not prove identity. A manager can unlink an incorrect open registration or merge matching cards. Merging retains the destination details and historical links, disables the source and resets optional contact permission. Changing contact details also resets permission. Review retention and privacy obligations before collecting real data.
- **Housekeeping**. For each vacant room, mark clean after actual service. A manager approves the inspection. Both normal and early arrival require inspection. Checkout writes dirty status inside the same transaction. Occupied rooms cannot be serviced through this queue. Shared bedrooms use room-wide clearance, so a departing bed can prevent further arrivals until the room is vacant and inspected. Existing maintenance closures still apply.
- **Mixed booking**. Select two to ten exact rooms, beds or exclusive groups for the same dates. Direct, adult-only Standard stays use one currency. Review the nightly breakdown within ten minutes. Confirmation saves separate reservations with a shared receipt, or rolls the transaction back. Each reservation has its own subsequent billing and cancellation. Do not assume a combined folio. A bed cannot share inventory with a whole-room or villa sale.
- **Group blocks**. The creating manager picks up Standard rooms individually using the original occupancy, currency and rate evidence. Enter a UTC cutoff before arrival. Unused holds cease blocking at expiry. If prices change, release and review again. Pickup counts measure original confirmations. Other staff cannot take over these holds.
- **Trade agreements**. Publish a handler and plan version, code, first night, last departure and gross commission percentage. In the builder choose the source, agreement and reference. Use the agreed plan throughout. The quote captures the terms and the report shows commission rounded once on the total. No financial posting occurs. A plan remains independently available according to its ordinary eligibility. Avoid publishing a confidential negotiated price as a generally available plan.
- **Move**. An authorized manager can optimize a provisional room to improve back-to-back placement without moving other reservations. Check your existing room commitments before use. A direct Standard multi-room allocation can release one room before arrival if there are no active bill lines or affected registrations. Verify guest numbers and the reduction first. The operation preserves remaining nightly prices and posts no penalty. Use Review departure change for whole-stay direct Standard amendments. Added nights must meet current occupancy and price rules. Review the new total before accepting. A changed nightly contract invalidates the review. Contracted amendments and split stay changes require separate review.
- **Daily reconciliation**. Select a property date. Compare sold room assignments, gross, supplements and included tax with accepted history. Exclude mismatches from totals. Review overdue arrivals and bill lines before recording a whole-stay no-show. This action has no automatic undo or fee. The report is a current schedule view and does not reconcile payments.

## Release gates

Run the full Windows workflow, rehearse the actual upgrade on a copy and verify the manager and restricted staff paths. Test concurrent claims, stale writes, expired cutoff, post-publication rate changes and alternate currencies. Pilot only after measuring SQL waits and end-to-end search latency at representative inventory sizes. Production load measurements, unrestricted line amendments and upgrades, guest moves during a stay, a shared folio, independent bed cleaning, and final operator acceptance remain outside this verification. Keep Phase 8 posting changes separate.
