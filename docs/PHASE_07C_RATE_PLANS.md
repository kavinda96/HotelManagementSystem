# Phase 07C · Rate plans

Base 826ed9b includes 07A and 07B. Each manager publication appends a property-scoped RatePlans row with a unique code/version, actor, UTC time, closure flag and JSON terms. A concurrent revision with the same version fails. Close a plan by publishing a closed version. Earlier reservations retain the accepted version, supplements, meals, deposit and cancellation terms in the nightly revision history.

## Pricing and acceptance

- Select an optional plan on Availability or Create Reservation. A plan covers one active mapped private room. Unit limits override type limits. Total guests include children and at least one adult, with the existing ten-person form limit. Enter ages at arrival. Count older guests above the plan's upper age as adults.
- Each night uses the existing room or season rate plus a plan amount, extra adults and the two configured child bands. The optional seasonal amount replaces the regular plan amount during one half-open interval. USD and LKR amounts are independent, nonnegative and limited to two decimals. Included tax applies to the gross and rounds halfway away from zero per night.
- Example for two included adults and a child aged eight on two USD 100 nights with USD 10 and 25 supplements and USD 5 per child per night gives USD 115 + 130 = 245.
- Stay length and lead bounds are inclusive. Lead uses the hotel's local calendar. Stop-sell rejects overlapping nights. Arrival and departure closures test their respective dates. End dates are excluded. Restrictions apply to the selected plan only. Standard, bed and villa bookings remain independent.
- Holds reserve physical space only. The booking transaction checks the current version, eligible room, party, nightly breakdown and currency total again. Republish the plan with only a changed deposit term before submission to verify rejection. Refresh and explicitly select the current plan again. Confirm the accepted terms in Billing history after publishing another revision.
- Meal and policy terms are disclosures. There is no automatic deposit collection or cancellation fee. Date changes and generic edits to a plan stay require rebooking. Ordinary check-in within dates, checkout and cancellation remain available.

## Windows development upgrade

Stop the application. From RazorPagesMovie check the branch, database and sole pending migration. Inspect the generated SQL and rehearse on a disposable restore.

```powershell
dotnet tool restore
dotnet ef dbcontext info
dotnet ef migrations list
dotnet ef migrations script 20261214054354_LinkedInventory 20261214064034_RatePlans --output "$env:TEMP\RatePlans.sql"
dotnet run --project ../tools/LocalDbAudit -- HotelBlueSkyDev --catalogue-rehearsal
```

Expect verification of LinkedInventory, repeat application and independent restore. Keep a separate checksum-verified backup of HotelBlueSkyDev including the linked offers before updating. Stop on any mismatch.

```powershell
dotnet ef database update 20261214064034_RatePlans
dotnet ef migrations list
```

Check existing mapped rooms, linked offers and bills before publishing plans. For recovery pause writes, preserve the affected database and restore the retained backup into a separate database. Reconcile any subsequent business activity before switching to 07B. No destructive down migration.
