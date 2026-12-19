# Recovering temporary holds

Under property scope, Reservations → Holds & Tentative → Temporary holds lists the current staff member's short holds. Managers see all short holds in the active hotel. My holds counts orders, including multi-room orders once. The count refreshes on navigation, returning to a tab and booking actions. The list shows the recorded owner, rooms and deadline in hotel time. Reload to reconcile changes made by another staff member.

Quick booking restores inventory, dates, party, selected plan, currency and original pricing evidence. Review booking source, discounts and personal details again. Unsaved identity documents and guest fields are deliberately excluded. Builder and mixed bookings reopen the original quote/order for confirmation. Existing server checks still apply. Resume never extends the deadline.

The default is 10 minutes. The manager limit (1–60 minutes) applies to new short holds only. A manager releasing another user's hold must supply a reason. The release transaction records the actor, time and reason in ShortHolds, and releases all parts together. Staff cannot resume another user's order. Tentative and group workflows retain their own policies.

## Upgrade

Stop new holds and let existing temporary holds expire before deployment. Older holds lack recovery metadata. Back up and verify the database and test the upgrade on a restored copy. From RazorPagesMovie review the generated SQL before applying.

```powershell
dotnet ef migrations script 20261216160000_TentativeStays 20261217090000_ShortHolds --output short-holds.sql
dotnet ef database update 20261217090000_ShortHolds
dotnet ef migrations list
```

No existing stay or price rows change. Verify both new tables are initially empty. Down refuses to drop recorded history. For an unused install roll back to TentativeStays with the corresponding previous app. After activity prefer a forward repair or verified restore with reconciliation of later writes. Restrict database and backup access to authorised operators.
