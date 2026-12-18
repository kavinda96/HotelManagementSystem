# Phase 09A • Orchid application shell

[Approved Orchid V3](https://chatgpt.com/space/page_ba5c92cac1408191aceab7fffb76aae6) · R09A · React, strict TypeScript and Razor. This increment owns the frame. G09 remains open until 09B replaces and verifies the individual screens. No accounting, data migration, role, or production configuration changes.

## Local preview

Use a development property already configured for verified property scope. From the repository root in PowerShell with Node 22, npm 11 and the pinned .NET SDK, build assets before the host starts.

```powershell
npm.cmd --prefix orchid ci
npm.cmd --prefix orchid run build
$env:Orchid__Shell = 'true'
dotnet run --project .\RazorPagesMovie
```

Sign in, open Calendar, and use Find a page to inspect every authorised destination. Check the property name, My holds where applicable and Logout. Compare the filtered arrivals link to classic navigation. Escape returns focus. New reservation opens the existing choices. The desk operator's calendar remains available without adding a dashboard grant. The Rooms shortcut opens housekeeping. Accommodation configuration remains in All pages.

- Both switches default off. `Orchid__CalendarNavigation=true` selects Calendar alone when Shell is off. Disable both and restart for global rollback. For per-route rollback set `Orchid:Classic:/Finance` to true in development configuration, substituting the canonical Razor page name as required. Use classic menu restores both viewport layouts for the active document without reloading an in-progress form.
- Build the locked bundle before dotnet build or publish. Generated files under wwwroot/orchid are ignored. Keep esbuild licence notices. The build uses no external runtime scripts. If styling, script, dialog support or the capability contract is unavailable, the server menu stays usable.
- The shell uses a 104 px desktop rail and a searchable mobile drawer. Dark mode applies to the shell only. Legacy operational surfaces retain their contrast and status semantics. Only the theme boolean is stored. Never persist property, permissions, guests or balances in browser storage.
- G08, G09, financial policy sign-off, and enabling production accounting are independent decisions. This pilot grants none of them.

## Management interface v1

The only shell read is the initial authenticated Razor document. No second request or client-supplied scope. The `data-orchid-shell="1"` marker carries the canonical page. The desktop menu supplies the links for both layouts. `orchid/management.ts` validates the version, titles and same-origin destinations. It preserves route filters, booking choices, current location and server-generated URLs including the application path base. A missing section grants no action. Server policies still run for every GET and POST. No new JSON endpoints or mutations. Session timeout, login, antiforgery, holds and logout stay under existing server control. Later data clients must follow the versioned management API in ARCHITECTURE.md. Reuse accepted prices, revision and idempotency tokens and scoped Problem Details. Never post to two renderers.

## Verification

Run `python orchid/check_shell.py` with Python Playwright and Chromium after building. CHROMIUM_PATH optionally selects a local executable. Synthetic fixtures check 320, 390, 820 and 1440 px, query and shortcut parity, missing permissions, blocked styles, unsafe URLs, focus return, persistence, logout form and rollback. Run the existing scoped browser suite on disposable Windows LocalDB with only the Calendar flag enabled to exercise tests/browser/orchid.mjs inside the authenticated booking journey. Retain its audit and property isolation assertions.

```powershell
Remove-Item Env:Orchid__Shell -ErrorAction SilentlyContinue
$env:Orchid__CalendarNavigation = 'true'
node .\tests\browser\run-localdb.mjs --scoped
Remove-Item Env:Orchid__CalendarNavigation
```

Before rollout check desk, cashier, finance and manager across two properties with grants revoked, stale sessions and direct denied URLs. Check hold release and expiry, long hotel names, print, 200% zoom and screen readers. Reconcile each workflow against classic behaviour, including exact folio totals and single posting on replay. Keep the pilot off for unverified properties.

## Route inventory

Snapshot of the Phase 08 test tree and StaffPolicy. Manager inherits all allowed destinations. Classic means the shell makes no decision to expose that page. Identity area, sign-in, MFA, account management, errors and independent print layouts retain their own flow. All existing handler methods, notifications, forms and return URLs stay owned by Razor. Link visibility is decided afresh by the server. This inventory is documentation only.

| Razor page | Required grant or fallback | Navigation |
|---|---|---|
| `/Accommodation/Create` | Manager | Context or booking action |
| `/Accommodation/Edit` | Manager | Context or booking action |
| `/Accommodation/Facilities` | Manager | Amenities and facilities |
| `/Accommodation/Legacy` | Manager | Context or booking action |
| `/Accommodation/Occupancy` | Manager | Occupancy policies |
| `/Accommodation/Types` | Manager | Accommodation types |
| `/Accommodation/Units` | Manager | Rooms and units |
| `/Availability/Index` | Desk | Availability |
| `/BeverageData/Create` | Manager | Context or booking action |
| `/BeverageData/Delete` | Manager | Context or booking action |
| `/BeverageData/Details` | Manager | Context or booking action |
| `/BeverageData/Edit` | Manager | Context or booking action |
| `/BeverageData/Index` | Manager | Beverages |
| `/Billing/Create` | Classic | Existing route only |
| `/Billing/Index` | Cashier | Context or booking action |
| `/Calender/CalenderView` | Desk | Calendar |
| `/Catalogue` | Desk | Overview |
| `/Error` | Classic | Existing route only |
| `/Finalized/Index` | Finance | Finalized reservations |
| `/Finance` | Cashier or Finance | Cashier and accounts |
| `/FoodData/Create` | Manager | Context or booking action |
| `/FoodData/Delete` | Manager | Context or booking action |
| `/FoodData/Details` | Manager | Context or booking action |
| `/FoodData/Edit` | Manager | Context or booking action |
| `/FoodData/Index` | Manager | Foods |
| `/Homepage/Index` | Finance | Dashboard |
| `/Index` | Classic | Existing route only |
| `/Inventory` | Manager | Beds and linked inventory, Maintenance blocks (maintenance) |
| `/Occasions` | Manager | Seasonal occasions |
| `/Privacy` | Classic | Existing route only |
| `/PropertySettings` | Manager | Property settings |
| `/RatePlans` | Manager | Rate plans |
| `/Reserve/Agreements` | Manager | Trade agreements |
| `/Reserve/Amend` | Manager | Context or booking action |
| `/Reserve/Blocks` | Manager | Group blocks |
| `/Reserve/Builder` | Desk | Context or booking action |
| `/Reserve/Care` | Desk | Room status and inspections |
| `/Reserve/Create` | Desk | Context or booking action |
| `/Reserve/Day` | Manager | Daily reconciliation |
| `/Reserve/Delete` | Desk | Context or booking action |
| `/Reserve/Details` | Desk or Cashier | Context or booking action |
| `/Reserve/Edit` | Desk | Context or booking action |
| `/Reserve/Guests` | Desk | Guest directory |
| `/Reserve/Holds` | Desk | Holds & Tentative |
| `/Reserve/Index` | Desk or Cashier | Arrivals (arrivals), Departures (departures), In-house guests (inHouse), All Reservations, Upcoming reservations (showUpcoming), Partner bookings (showTPB) |
| `/Reserve/Mixed` | Desk | Context or booking action |
| `/Reserve/Tentative` | Desk | Context or booking action |
| `/Test/Req` | Classic | Existing route only |
| `/ThirdParty/Create` | Manager | Context or booking action |
| `/ThirdParty/Delete` | Manager | Context or booking action |
| `/ThirdParty/Details` | Manager | Context or booking action |
| `/ThirdParty/Edit` | Manager | Context or booking action |
| `/ThirdParty/Index` | Manager | Partner directory |
| `/TypeRates` | Manager | Pricing calendar |
| `/UserManagement/Index` | Classic | Existing route only |
