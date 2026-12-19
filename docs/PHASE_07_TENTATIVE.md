# Tentative reservations

Back up the property database and verify restore before applying 20261216160000_TentativeStays. Stop the application, review the generated SQL and test on a restored copy. From RazorPagesMovie use:

```powershell
dotnet ef migrations script 20261216120000_BedCare 20261216160000_TentativeStays --output tentative.sql
dotnet ef database update 20261216160000_TentativeStays
```

Verify that TentativeEvents starts empty and existing bookings, hold expiries and invoice totals are unchanged. Roll back an empty installation with dotnet ef database update 20261216120000_BedCare and the matching old application. Down refuses to drop recorded events. After use, prefer a forward fix or restore a verified backup with reconciliation of subsequent transactions.

## Desk workflow

In a property-scoped hotel, review a private-room quote in Reservation builder. Choose Save as tentative before Hold all rooms. Quick booking can carry direct room selections into the builder. Confirm the party split, plan and price there. Linked beds and exclusive products retain their short hold workflow.

Enter guest name, phone or email, reason and a hotel-local deadline. Keep identity documents out of free text. Only the creating staff account can manage its requests in Reservations → Tentative reservations. Managers set a property limit of 1–720 hours, initially 48. Extensions count from original creation and cannot go beyond arrival day. Existing deadlines are unchanged by a policy edit.

Held inventory stops blocking at the stored UTC instant without a scheduled task. Expired status is derived immediately and persisted on subsequent desk operations. Confirm rechecks current inventory, pricing and restrictions within the existing serializable transaction. If terms changed, release and re-quote. No deposit or payment is recorded. The audit table contains personal information and must be protected with the property database and backups.
