# Phase 7 · Reservation pricing and arrival review

## First increment

Check availability, select rooms and review the estimated gross total in USD or LKR. Confirmation compares each displayed rate with the server rate inside the serializable booking transaction. A stale preview requires a fresh availability search. A preview does not reserve inventory.

Each active room assignment stores one positive nightly rate in roomPrice. All nights use the same rate, including extensions. The checkout date is excluded. Edits retain the original currency and the rate of each retained room. Newly selected rooms use the current property rate. Edits retire previous assignments. Discounts apply to the combined room charge at checkout, rounded to two decimals away from zero. Existing agency billing rules still apply.

There is no schema migration. Older zero-rate assignments have no historical quote. Checkout retains the previous catalog fallback for them. Review and save valid rates before early arrival. New zero-rate bookings are rejected. Review complimentary stays separately before rollout.

## Acceptance checks

- Change a room price after booking. Edit guest details, check out and confirm that the quoted rate survives. Verify a stale preview is rejected.
- Book 30 December through 3 January and confirm four nights. A following reservation can arrive on departure day. A room still occupied blocks physical check-in.
- Attempt normal check-in before arrival. The message shows the arrival date. Only a manager can approve the earlier date. Review the number of added nights and gross amount before confirming. The server rechecks the amount, booking conflicts, physical occupancy and hotel scope. Check the bill history and correlated handler audit.
- Run the Windows workflow for disposable SQL Server concurrency, scoped access and browser coverage. Keep existing data backups. Avoid using a previous app version to check out new bookings because it ignores the locked rate.

## Remaining roadmap

Expiring inventory holds, independently versioned nightly prices, tax and FX snapshots and a complete amendment history remain open. The first increment uses the existing Colombo business date. Do not onboard properties in other time zones until the booking clock is property-specific.
