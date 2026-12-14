# Phase 7 · Reservation inventory and pricing

> For the combined branch follow the [Phase 07A upgrade](PHASE_07A_CATALOGUE.md). The instructions below describe the earlier Phase 7 baseline.

## Development database upgrade

Use a disposable copy first. Stop writers, retain the application version and a verified backup, and confirm the selected database belongs to this development environment. Never run the following against production. From RazorPagesMovie, use the .NET 10 SDK and the existing local user secrets.

```powershell
dotnet tool restore
dotnet ef dbcontext info
dotnet ef migrations script 20261213010000_EnforcePropertyLinks 20261213091722_CommercialInventory
```

Review the SQL and verify the destination before applying the migration to a Phase 6 development copy.

```powershell
dotnet ef database update 20261213091722_CommercialInventory
```

The migration adds Holds, Seasons and Revisions, scoped keys, indexes and checks. It does not rewrite bookings. Blue Sky startup rejects pending migrations. Rehearse restoration on an independent copy and compare historical bookings, bills and room assignments. Restore the matched backup and previous release to roll back. A down migration would discard commercial history and is blocked.

## Staff workflow

1. In Property Settings, a manager selects a room and an interval from the first night up to, but excluding, departure. Set gross USD and LKR prices and the tax percentage already included. Retire the old rate before replacing overlapping dates.
2. On Create Reservation, check availability and select rooms. The estimate uses the selected currency. An optional hold reserves inventory for ten minutes. Only its creator with the matching token can release or convert it. Keep the form open. If lost, a hold stops blocking automatically at expiry. An expired row is retained. A hold does not guarantee the price.
3. Confirmation rechecks room totals, scope and conflicts under serializable isolation. A stale total requires another search. The booking stores individual nights with the rate version, gross amount, included tax and latest available USD to LKR reference. Both prices are set explicitly. Missing FX stays unknown. Standard prices have zero configured tax. No tax is added on top.
4. Changes preserve locked room and date pairs. Added nights use the active seasonal rate or the retained room's base rate. Newly selected rooms use their current base rates. The original currency stays fixed. New quotes support positive base prices, up to 100 rooms and 366 nights. A manager can approve an earlier arrival after reviewing extra nights and gross charges. The server validates inventory, occupancy and the amount again.
5. Open Billing → Reservation history to inspect successive commercial snapshots. Times are UTC. The hotel business date still uses Colombo time. The history captures creation, edits, date changes, discounts, early arrival, check-in, checkout, cancellation and finalization. Personal details are recorded only as changed field names. Staff identifiers are sensitive. Restrict and retain these records under the property's approved policy.

## Accounting and limitations

Room-night included tax is gross × percentage / (100 + percentage), rounded away from zero to two decimals. These are pre-discount figures. Checkout discounts apply once to the combined room amount. Agency rules remain in effect. Fiscal reporting and post-discount tax allocation belong to Phase 8. Earlier reservations have no reconstructed history. Preserve an existing positive legacy assignment rate and review zero-rate legacy assignments before checkout. Do not downgrade the running application after accepting new bookings.

## Acceptance

Run the Windows workflow on disposable LocalDB. Check competing holds, expiry, same-day turnover, out-of-property room IDs, rate changes after confirmation, FX and tax snapshots, invalid early arrival amounts, and duplicate checkout. Check a four-night stay crossing New Year. Confirm the nightly sum equals the posted room charge before discounts and that retired rates still appear in the booking history.

### Staff sessions

The default sliding sign-in and session timeout is 60 minutes. Set
`StaffSession__IdleMinutes` (1–1440) before startup to change it. Authenticated
requests renew the session. Typing alone does not renew the server cookie.
An unattended tab leaves the guest screen without logging out other tabs.
After expiry, opening Billing from All Reservations requires sign-in and MFA
and returns to the selected invoice. Never replay a payment or finalization
request after signing in. Check the saved invoice first.
