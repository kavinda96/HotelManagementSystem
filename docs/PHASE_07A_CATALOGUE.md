# Phase 07A · Development review and upgrade

## Baselines

This branch reconciles integration 6625e8c with the nine commits ending at 50008fa. Use the [V2 milestones](PHASE_07_IMPLEMENTATION_PLAN.md) for phase names. The old 07B document is historical. The inventory migration is unchanged. No production migration or rollout is authorised here.

| Matched source | Last applied migration | Expected pending on this branch |
|---|---|---|
| 6625e8c | 20261213010000_EnforcePropertyLinks | CommercialInventory, AccommodationCatalogue |
| 50008fa | 20261213091722_CommercialInventory | AccommodationCatalogue |
| Current 07A | 20261214045638_AccommodationCatalogue | None |

Do not mix builds or apply a down migration. Preserve the old build, configuration and independent checksum-verified backup. In particular, an older backup made before Phase 7 will not contain subsequent test stays.

## Windows development only

Stop the app, writers and jobs. Use Developer PowerShell at the repository root. Review the diff and ensure the correct development branch is selected. Use only the existing development secrets. Do not share credentials or a database export.

```powershell
git fetch origin
git switch codex/phase-07a-catalogue
git pull --ff-only
Set-Location RazorPagesMovie
dotnet tool restore
dotnet ef dbcontext info
dotnet ef migrations list
```

Confirm the server is (localdb)\MSSQLLocalDB and the database is HotelBlueSkyDev. Stop for any other destination or unexpected history. If already current, skip the rehearsal and upgrade. Otherwise run the following. This rehearsal backs up the source with COPY_ONLY and CHECKSUM and uses randomly named disposable databases. It does not update the source. Its temporary backup is removed afterwards.

```powershell
dotnet run --project ../tools/LocalDbAudit -- HotelBlueSkyDev --catalogue-rehearsal
if ($LASTEXITCODE -ne 0) { throw "Rehearsal failed. Stop." }
```

The tool checks the exact migration prefix, fingerprints rooms, assignments, settings, reservations, bills, holds, seasons and revisions, upgrades the first restore twice, and verifies a second independent restore. Capture the verification result privately. It compares the stored history, including tax and price snapshots. It does not approve a catalogue mapping or replace a retained backup.

Generate SQL using only the matching starting point. For a Phase 6 copy replace the first ID below with 20261213010000_EnforcePropertyLinks.

```powershell
dotnet ef migrations script 20261213091722_CommercialInventory 20261214045638_AccommodationCatalogue
```

Review the additive SQL and backup first. Only after the rehearsal succeeds and the destination is rechecked, update the development copy.

```powershell
dotnet ef database update 20261214045638_AccommodationCatalogue
if ($LASTEXITCODE -ne 0) { throw "Upgrade failed. Stop." }
dotnet ef migrations list
```

Expect no pending migration. Start in Development with scoped membership and MFA. On any mismatch freeze writes and reconcile before continuing. To suspend mapping and scoped batch creation set Catalogue__WritesEnabled=false and restart. This does not bypass sale checks or disable legacy settings. For rollback stop all writers, preserve subsequent changes, restore the retained backup under a separate name, reconcile against the cutover checkpoint and use its matching build. Never reconnect an older writer to the upgraded database. No destructive Down is provided.

## Mapping report and staff acceptance

1. Use Rooms → Manage room types to define a name. Add two synthetic numbers such as 007 and 008. Preserve leading zeros. Each distinct unit needs a verified bed count. Existing rates stay on the rooms.
2. Open Accommodation. Review pending counts, unit numbers, unclassified rows, conflicting source keys, rate differences and seasonal flags. Reads never create data. Fix ambiguous room records before mapping. Legacy cases that cannot be resolved safely require a separate reviewed correction. Save a redacted report of totals before and after by property.
3. Enter a unique code, adult and child limits, bed layout, amenities and accessibility. Sale dates are optional and apply to the whole type. Departure on the final boundary is allowed. Check that a date range excluding a live hold or stay is rejected.
4. Save defaults to map all pending numbers in that type atomically. A repeated request returns its receipt. A fresh preview should show zero pending. New rooms remain on the numbered path until mapped. Confirm individual overrides, clear one field to inherit, and attempt to save a stale second tab.
5. Try to retire a booked unit. It must remain active. On an unused disposable unit only, confirm permanent retirement removes it from availability. Retire the type only once all its units have retired. Verify desk read-only search and no foreign hotel results.
6. Create a test reservation, rename its type and compare the saved night label, gross, tax and invoice history. Pre-existing snapshots without a sold label show “Not recorded”. Verify the old exact-number flow, early arrival, seasonal pricing, MFA return and invoice recovery.

## Data dictionary and command contract

| Record | Meaning and constraints |
|---|---|
| AccommodationTypes | Scoped GUID and unique code, immutable legacy token resolving the existing display label, capacity defaults, optional first night and last departure, layout, amenities, accessibility, retirement and optimistic version. |
| AccommodationUnits | Optional mapping by original Room ID. Unique scoped number, GUID, type link and nullable overrides. A missing mapping leaves the original room unchanged. |
| PhysicalBeds | Scoped immutable identity by unit and position, generated from the verified count. No bed sales in 07A. |
| CatalogueChanges | Scoped request ID, command digest, author, UTC time, target and mapped count. Batch creation uses the request ID as batch reference. |
| Revisions | New night JSON includes SoldType. Locked older nights remain unchanged. |

GET /Catalogue?Search=007 returns the scoped HTML preview. POST /Catalogue uses the authenticated form, antiforgery token, opaque preview, generated requestId, key and fields such as code=COURT, adults=2, children=1 and layout=Twin. Include roomId for an override. A redirect shows the outcome. Reusing a request ID with different content is rejected. Only managers write. This is an internal Razor workflow, not a public endpoint.

The mapping is separate from pricing and allocation. Limits describe the physical configuration. Per-party validation awaits the occupancy and stay-unit work. Linked resources, moving provisional allocations and deferred assignment remain outside this increment. Large-property preview currently materialises the scoped catalogue. Profile and paginate before production scale.
