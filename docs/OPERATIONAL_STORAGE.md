# Operational storage upgrade

Verify on a disposable SQL Server copy before rollout. Stop all old app instances and workers before upgrading. Back up the database, App_Data and ASP.NET Data Protection key ring together. Retain the same SQL server and database identity used to protect mail. Apply migration 20261224090000_OperationalStorage and start only the matching build.

- StaffControl keeps staff roles, invitations and the concurrency revision. HotelEmailSettings and CancellationPolicies hold the original nested Mail and Terms documents. Terms includes guest wording. All three change in a single transaction.
- EmailDeliveries holds protected mail jobs with a unique event key per hotel. On first queue access the application imports existing .job files and archives them as .job.imported. Check import warnings, compare delivery counts and inspect unconfirmed sends before retrying. SMTP acceptance does not guarantee delivery. Do not restore old queued files into an empty queue after sending.
- AuditEvents stores new events. The owner activity page also reads historical and fallback JSONL records. Keep these files in backups. Unscoped authentication events are excluded from hotel views. Monitor SQL fallback warnings and retain restricted file permissions.
- RoomReservations exposes corrected names for SQL readers. Always scope by TenantId and HotelId. Keep RoomReservationcs for existing EF writes and inventory scripts. RoomChargeResults has a legacy mapping with no active consumer identified. Keep it pending a check for external report dependencies.
- Verify the hotel/date audit range, pending delivery scan and latest 100 history reads with actual execution plans on a representative copy. Indexes cover these access paths. No production performance measurements were taken.

Accept only after migration rehearsal, isolation checks, concurrent claim checks and browser audit verification pass. For recovery stop workers, reconcile any sends since the backup with the provider, and restore the matching database, files, keys and application together. No destructive downgrade is provided.
