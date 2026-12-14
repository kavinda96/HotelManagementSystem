# Phase 07B · Linked inventory

Review on top of 07A Accommodation Catalogue. Existing rooms stay private until a manager explicitly publishes an alternative in **Linked inventory**. Publishing an individual bed enables shared sales while keeping the private option available when the whole room is free.

## How inventory is shared

- InventoryProducts stores the property's named offer, its publication status and any fixed bed prices. A bed is for one guest at a positive USD or LKR nightly price with zero included tax. Private room seasons do not price individual beds.
- ProductUnits links offers to mapped physical units. A group contains 2–100 distinct rooms and charges the sum of their nightly rates, including applicable seasons. Only physical members are allowed, so groups cannot form cycles. Adding another room later leaves existing membership unchanged.
- LinkedClaims identifies the product and any specific bed associated with a hold or reservation. Two distinct beds can be sold concurrently. A whole room or group needs every bed in each member room. Closing an offer stops new sales and preserves reservations.
- InventoryBlocks records a whole-room closure with a reason. The first night is included and departure is excluded. An overlapping active hold or booking prevents a block. A block affects every offer containing the room.

Choose one linked offer per stay or select ordinary rooms. The server rechecks the offer, price and availability on submission. Linked stays use billing and cancellation controls. Generic room editing is disabled to prevent accidental conversion. Pooled room-type sales, automatic assignment and general occupancy pricing remain separate work.

## LocalDB upgrade from 07A

Stop the app and use Developer PowerShell in RazorPagesMovie. These steps are for HotelBlueSkyDev only.

```powershell
dotnet tool restore
dotnet ef dbcontext info
dotnet ef migrations list
dotnet ef migrations script 20261214045638_AccommodationCatalogue 20261214054354_LinkedInventory --output "$env:TEMP\LinkedInventory.sql"
dotnet run --project ../tools/LocalDbAudit -- HotelBlueSkyDev --catalogue-rehearsal
```

Confirm LocalDB, the intended database, and only LinkedInventory pending. Inspect the script. Expect the rehearsal to report the AccommodationCatalogue upgrade, repeat application and independent restore. Temporary copies are discarded. Keep a separate fresh checksum-verified backup containing the saved mappings before updating. Stop if any check fails.

```powershell
dotnet ef database update 20261214054354_LinkedInventory
dotnet ef migrations list
```

Expect no pending migration. Confirm the same room counts, mappings, prices and existing stays before publishing. For recovery stop writes, preserve the affected database, restore the retained backup into a separate LocalDB database and reconcile the mappings and reservations with the 07A build before switching back. Review any intervening sales separately.

## Acceptance checks on test data

1. Publish two distinct beds in one shared room and a villa containing that room and another free room. Compare Availability with Create Reservation over the same dates and currency.
2. Hold one bed. The other remains available while the private room and villa are unavailable. Release the hold and check all options return.
3. Book the villa. Verify neither member nor its beds can be sold for the same night. Check availability beginning on departure.
4. Try blocking a booked night. Expect rejection. Block a free night, check the calendar and all linked options, then release the block.
5. Close a sold offer. Check the original stay and billing history remain accessible. Confirm another property's staff cannot manage the offer.
