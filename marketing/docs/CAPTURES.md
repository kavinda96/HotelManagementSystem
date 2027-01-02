# Image library and refresh

Source revision 6e056b9. The Linux host launched with an isolated development LocalDB name. Kestrel returned a login redirect, then the provider reported PlatformNotSupportedException. RazorPagesMovie/Program.cs requires Windows LocalDB for scoped development. No authentication, scope, tenant, SQL or seed changes were made. All staff images are component previews. No logged-in PMS screen has been captured on this host.

## Included in public/previews

The earlier staff images in 5111dff used current Razor sections with Orchid CSS and preset theme attributes. That omitted the actual React interface. The original green homepage calendar was a separate marketing illustration.

The updated library contains ten staff views and two hotel themes, each with desktop and -mobile.webp versions. Staff previews use full-page capture at 1280 px wide and at 390 px wide. Minimum heights are 800 px on desktop and 844 px on mobile. Guest themes use 1280 × 800 and 390 × 800 viewports.

For staff previews, tests/orchid-fixture.js assembles a minimal test document using the structure of Pages/Shared/_Layout.cshtml, selected links from _PropertyNavigation and _NewReservation, and local application styles and scripts. It loads the built orchid/navigation.tsx entry point. The React components supply navigation, theme switching, booking tools and dashboard widgets. Each capture checks for mounted controls, the expected route, a visible rail or mobile menu, a hidden classic menu and no page errors or header overlap. The overview also checks its room board, queue and plan. The menus, permissions and room states are sample inputs. Each view is a separate example, with no live session or shared reservation history.

|Basename|Source and interpretation|
|---|---|
|overview, evening|Pages/Homepage/Index.cshtml overview and shared plan with Orchid operations widgets. Twelve synthetic rooms, fourteen example stays, two arrivals and one departure. The actual Orchid theme control switches to dark mode.|
|calendar|Pages/Shared/_RoomPlan.cshtml rendered with the same synthetic records, one hold and one maintenance block, in the calendar layout. No live availability query or move.|
|ocean, garden|Actual output of RazorPagesMovie/Direct/HotelSite.cs using real guest/site.css, fabricated property copy and original sample imagery. No external navigation.|
|builder|Temporary English form fragment from Pages/Reserve/Builder.cshtml through the booking source section. Fixture dates and options.|
|suggestions|Pages/Reserve/Builder.cshtml choices container and real wwwroot/js/desk.js party and quote display helpers. Synthetic family with two preselected comparison quotes. No live availability calculation.|
|care|Razor-rendered Pages/Reserve/Care.cshtml queue, original housekeeping.js, eight synthetic room and bed rows with inspection rights. The scheduled move partial and form handlers are excluded.|
|blocks|Razor-rendered group form from Pages/Reserve/Blocks.cshtml with three rooms checked. No pickup history or submission.|
|search|Temporary Find smart combinations form from Pages/Availability/_Combinations.cshtml. No server results.|
|import, voucher|Temporary Pages/Reserve/_VoucherImport.cshtml fragment before and after the repository browser test PDF, actual browser parser, mocked mapping and review response.|

The homepage opens on the light dashboard. Dark shows the second render. Try calendar opens a separate interactive illustration. Marketing charts, prices and decision widgets also use sample data. The following commands regenerate component assets from trusted local repo sources using .NET 10, ImageMagick convert, Chromium and Node. The optional capture project compiles the guest renderer and three selected Razor fragments against in-memory view models. The helper extracts only the presentation sections, substitutes English labels and a synthetic property clock, and omits staff request handlers. For the shared room plan it replaces the database preamble with in-memory inputs in tests/capture/Plan.cs and keeps the application’s layout logic. It starts no HTTP listener. The generated Views folder stays ignored. The browser intercepts fixture requests locally. No staff process or SQL is required. Review test fixture changes for safety before running.

```sh
# From marketing after npm ci
npm --prefix ../orchid ci
npm --prefix ../orchid run build
node tests/prepare-views.mjs
dotnet run --project tests/capture
CHROMIUM_PATH=/usr/bin/chromium node tests/capture.js
npm run build
```

## Optional Windows capture run

The following commands run the unchanged repository LocalDB runner against an instrumented copy of its scoped browser tests. Use a disposable Windows development environment with the prerequisites in ../tests/browser/README.md. Never supply an existing browser URL, data source, mail settings, identity or session. The normal test runner creates and cleans up its own hotel database. This is a test run on synthetic data, including normal login and synthetic writes. No output is published.

Run in PowerShell from marketing after installing the application prerequisites.

```powershell
npm.cmd ci
npm.cmd --prefix ../orchid ci
npm.cmd --prefix ../tests/browser ci
node ../tests/browser/node_modules/@playwright/test/cli.js install chromium
npm.cmd run capture:windows
```

- tests/windows/prepare.mjs checks 24 specific insertion points in scoped.spec.mjs and writes an ignored copy under results/scoped. Stop and review any changed fixture lines. The repository test source is never edited.
- The capture config uses the browser suite version of Playwright and its application startup settings. The guard checks the scoped synthetic LocalDB name, Development mode, simulator, loopback host and disabled emails and exchange rates. Traces, videos and automatic screenshots on failure are off. The guard also requires Orchid__Shell enabled and checks for mounted Orchid navigation before saving each staff view. The printable checkout document has no navigation. The helper masks selected form fields and restores viewport size.
- After a successful run, inspect results/review-* locally. Up to 24 views in two sizes are candidates for manual privacy, language, framing and product review. A failed or incomplete run is not a release artifact. Masking alone cannot certify a screenshot. The guest voucher and optional split workflows still need separate authenticated rehearsal.
- This Linux run checked preparation, syntax and Playwright discovery only. It did not execute this Windows path.

## Logged-in library still required

Use the repository Windows instructions and disposable scoped suite in ../tests/browser/README.md relative to the project root marketing. Use a separate, clean synthetic hotel, local-only profiles, no outbound mail and no live services. Keep normal authentication and grants. Sign in outside screenshot recording. Use 1440 × 960 and 390 × 844, default zoom, light theme, wait for fonts and loading to settle. Capture the app viewport only. Review every file at full size before adding a curated image. Never commit profiles, traces, HAR, database copies, email settings, connection details, real guests, staff identifiers or live money. Update gallery captions and help articles only after product review.

|Capture group|Where and what to verify|
|---|---|
|dashboard, calendar, availability, suggestions|Homepage, Calender/CalenderView, Availability and Reserve/Builder. Occupied, tentative and open slots, family comparison and warnings.|
|quick, builder, split, voucher-import, voucher-review, external|Reserve/Create and Builder. Sample dates, checked payer, 13,000 → 10,000 total, PDF review and 5 + 3 split on disposable enabled property only.|
|billing, collection, checkout|Billing and invoice. Guest extras, advance, payer switch, approved receipts and finalisation.|
|care, rooms, occupancy, pricing|Reserve/Care, Accommodation types and occupancy, RatePlans and TypeRates. Include inspection and the combined occupancy ceiling.|
|requests, website, settings|BookingRequests and PropertySettings. Show synthetic published fields only, no host verification values or message history.|
|finance, expenses, stock, reports, analytics|Finance, Expenses, Stock and Reports. Tie every comparison and currency to the synthetic source.|
|permissions|Staff. Example role grants without account identifiers or authentication setup materials.|

Name future approved assets by group and width, record revision and scenario here, convert to compressed WebP and retain original captures outside the public build. Re-run gallery checks and review mobile crops.
