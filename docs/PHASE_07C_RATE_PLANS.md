# 07C · Type pricing and accommodation consolidation

Merged through #9 at c9e41cd. This runbook ends at TypePricing. Use the [separate 07D.1 runbook](PHASE_07D_IMPLEMENTATION_PLAN.md) for the next upgrade. The single-unit preview does not allocate a party across rooms.

Historical branch `codex/phase-07c-pricing` · base 826ed9b · [ADR 0009](adr/0009-type-pricing.md)

## Audit and release gate

The earlier review revision combined Room.Price or Room.PriceUSD, Seasons by RoomId and a plan supplement. The USD exchange job rewrote individual LKR values. The inventory page stored bed prices and Property settings edited room seasons. These are no longer commercial inputs. The earlier BB test is historical evidence only.

The owner database has not been audited remotely. Before any schema change stop writes, check the development target, keep a separate checksum-verified backup and run the read-only preview. Use Developer PowerShell in RazorPagesMovie. No SSMS is necessary.

```powershell
git fetch origin
git switch codex/phase-07c-pricing
git pull --ff-only
dotnet tool restore
dotnet ef dbcontext info
dotnet ef migrations list
& ../scripts/database/07c-preview.ps1
dotnet ef migrations script 20261214064034_RatePlans 20261214081500_TypePricing --output "$env:TEMP\07C-TypePricing.sql"
dotnet run --project ../tools/LocalDbAudit -- HotelBlueSkyDev --catalogue-rehearsal
```

These commands assume HotelBlueSkyDev on SQL Server LocalDB with RatePlans already applied. Stop if the target, migration prefix or checks differ. The preview reads multiple properties and writes a private XML file under the Windows profile. Keep it protected. Do not commit local reports or backups. For a fresh installation test the entire chain on a new disposable database. For earlier prefixes first follow the separate supported cutovers. Do not provision real hotels through test seeds.

Record each scoped type, legacy room prices and active date exceptions, taxable amounts, bed offers, invalid plans, missing or inconsistent mappings, unsupported assignments and approvals. Compare USD and LKR independently. Unmapped rooms require classification. When prices disagree choose an explicit documented replacement or split the type. Preserve room identity. Resolve conflicts with outstanding bookings, linked sales and holds before changing a mapping. Never import a minimum, maximum, average or arbitrary row. If a historical assignment has neither a positive contract rate nor a valid snapshot, reconcile against source documents before billing. Do not substitute today's tariff.

Inspect the generated SQL. The change creates TypeRates and UnitRecords with scoped keys and hotel FKs and replaces CK_Offer_Rates so a bed can inherit its tariff while retaining earlier positive fixed amounts. No room, season, reservation or financial data is deleted or converted. The rehearsal uses temporary copies, repeats migration, hashes retained tables and independently restores. It deletes temporary backups. Retain a separate pre-change backup and test its recovery.

Only after review and approval on the intended development database run

```powershell
dotnet ef database update 20261214081500_TypePricing
dotnet ef migrations list
& ../scripts/database/07c-preview.ps1
```

Before resuming writes compare both reports, including assignments, stays, historic rates, offers, holds, revision counts and financial controls. Control sums across currencies are checksums only. Confirm the original BB history, taxes, nightly gross and invoice totals. Verify no pending migrations. Do not open sales until rates and mappings are reconciled. To recover stop writes, preserve the affected database, restore the retained backup separately, reconcile post-backup events and switch to the matching prior build. Destructive downgrade is disabled.

## Operating the correction

1. In Accommodation review the overview and warnings. Types manages names and descriptions. Save defaults to establish the mapped identity, unique code, adults, children, bed layout, facilities and accessibility. Physical units supports search, comma-separated creation up to 100, operational edits and status. Use mapping for overrides and retirement. Mapped bed counts remain protected. Reusable amenity suggestions are property-specific. The old Rooms URL redirects for authorized staff. No room forms edit commercial amounts.
2. In Rates and pricing open Type rates. Enter explicit positive USD and LKR base amounts, included tax, optional weekend amounts and weekend days, and optional shared-bed values. Record a decision. Bulk selection copies defaults and the entered override while preserving unrelated windows. Replace the identical interval or retire it before adding an overlapping interval at the same priority. Review each affected type before bulk publication.
3. Revise each legacy plan with one or more mapped types. An old version without eligibility cannot sell. Choose the calculation, party charges, meals, restrictions and policy text. Review version history. A closed version removes the plan from new sales. Deposit and cancellation terms are recorded disclosures. No payment, refund or automatic fee is posted.
4. Preview without a room number. Compare with Availability and Create Reservation. A preview is commercial only and does not check physical availability. Room-level operational capacity can disqualify a particular unit. Confirm the current quoted version. Holds protect physical resources only. For a booked private stay use Move to transfer within its type. Generic changes to contracted plan dates require rebooking. Bed and villa offers keep their fixed membership.
5. In Accommodation open linked inventory. Publish beds only for shared types and check the whole room and villa disappear during a hold. Dated maintenance is half-open. A conflicting reservation prevents closure. Review the returned reservation IDs, resolve assignments first, then block. Release to reopen.

## Deterministic nightly calculation

- Property-local booking day controls advance limits. Arrival is included, departure excluded. Reject inactive types, missing tariffs, unsupported currencies and plan eligibility or capacity violations. Stay and lead bounds are inclusive. Stop-sell checks occupied nights, arrival and departure closures their own dates. Plan restrictions apply to that offer. Standard rates remain a separate choice.
- Resolve each private night by one-night exception, then longer seasonal interval, configured weekend, then default. Exception tax replaces default tax. Shared beds use the type's fixed bed tariff and default tax. Exclusive groups sum private component nights. A missing bed amount prevents bed sales.
- For eligible plans choose the seasonal plan amount inside its own window, otherwise regular. Absolute replaces the type amount. Fixed adds or subtracts the amount. Percent multiplies the type amount by (1 + signed percentage / 100), rounds to cents, then adds any entered fixed amount. Zero or negative prices are rejected.
- Add per-room nightly meals once, extra adults beyond the included allowance, and each child's age-band amount. Guests include children. At least one adult is required. Use the existing ten-guest limit. Occupancy plans cover one mapped private room. Enter ages at arrival, with older guests counted as adults.
- Currencies are independently configured. Decimal calculations round halfway away from zero to two places. Included tax equals gross × percentage / (100 + percentage). Do not add tax again. Existing reservation discounts and agency adjustments follow the accepted gross.
- Example with USD 100 per night, regular fixed 10, seasonal fixed 25, one older child at 5 and two included adults gives 115 + 130 = 245. Republishing even an equal-total policy version requires a fresh confirmation. Billing retains sold terms, nightly tax, plan change and tariff source.

## Retention

Room.Price, Room.PriceUSD, InventoryProducts.USD/LKR and Seasons remain for comparison and rollback. New room price columns receive inert zero defaults. Historical RoomReservationcs.roomPrice is an assignment contract field, never a future pricing input. Keep all original revisions and assignment rows. Retire legacy fields only through a separately reviewed migration after all properties approve reconciliation, external consumers are inventoried and immutable archives and restore testing satisfy financial retention requirements.

## Phase 07D · commercial reservations

Builder quotations reuse TypePricing.Resolve and PlanQuote.Apply separately for each line. Equipment charges are added once per line per night and included tax is recomputed on that gross. Policies never discount an approved exception.

[Review gates and operator instructions](PHASE_07D_IMPLEMENTATION_PLAN.md)

## Seasonal occasions

Open Rates and pricing → Seasonal occasions with a property manager account. Enter a name, first night and exclusive end date. Select all currently priced non-retired types or an explicit subset. Missing types are listed separately. Publish a base price first and include new types in a later publication. The scope is captured at publication.

Choose a signed percentage or signed fixed nightly changes in USD and LKR. A blank fixed amount leaves that currency alone. The adjustment is applied to each type's current base and rounded to currency cents, midpoint away from zero. A later base revision recalculates relative occasions for new offers. Included tax comes from the type. Independent bed rates remain unchanged. Single dates beat longer seasons. Two overlapping multi-night seasons or two entries for the same single date are rejected across both type overrides and occasions. No surcharge stacking. Plan pricing runs afterwards, including absolute plan replacement where configured.

Preview the per-type prices and exception counts. If a target version or input changes, preview again. Publication and retirement append immutable type versions in one property-scoped transaction. Retire the occasion and publish the replacement to change the dates. No schema update is needed. To roll back application code, first retire all occasions on the compatible build. Older calendar readers do not recognise the new JSON field.
