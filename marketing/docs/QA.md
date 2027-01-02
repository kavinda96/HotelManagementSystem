# Acceptance and QA record

Baseline 6e056b9 on codex/windows-development-setup. Marketing only. No Azure, DNS, email configuration, authentication, migrations, hotel business logic or public booking contract changes.

## Application checks

- PASS .NET SDK 10.0.405, dotnet build RazorPagesMovie.sln with zero warnings and errors. The separate HotelManagementSystem.Tests run passed 306, skipped 12 and failed zero. Inspect skip gates on Windows before claiming full coverage.
- PASS Orchid npm ci and build, voucher-parser.mjs, quick-external-total.cjs with and without --scheduled-move, voucher-import.cjs, smart-calendar.cjs, stay-drawer.cjs and multi-source.cjs using Chromium and mocked responses. The external example explicitly checks Total, 13,000 original and 10,000 reviewed, including the advance limit. This verifies the UI path only.
- BLOCKED Disposable scoped SQL and signed-in captures. Linux cannot run the required Windows LocalDB provider. The isolated app returned a login redirect and logged PlatformNotSupportedException. No production data, login bypass, or switch to an unapproved database. See [capture protocol](CAPTURES.md).

- PASS Desktop and mobile component generation for twelve views. Ten staff views load the built Orchid React bundle and check that its controls mounted. Two views render the guest themes. The room plan, housekeeping queue and group form use in-memory models. The suggestion renderer uses a synthetic family. These results do not verify live PMS behaviour.
- PASS Windows harness preparation, JavaScript syntax, rejection outside the scoped environment and Playwright test discovery. There are 24 review checkpoints. Discovery listed 25 tests without the optional ownership fixture. Windows execution remains unrun.

## Marketing checks

- PASS Static build with 44 indexable routes plus a 404. Eight tests in tests/site.test.js cover both payer balances, both external totals, split price, stock issue example, duplicate review, manual allocation, linked availability, the nine family rankings over 162 input cases, assignment and inspection rules, transfer blocking, calendar rendering, bilingual guide coverage, unique titles and descriptions, canonical URLs, structured data parsing, static local links, fragment targets and image sources.
- PASS Playwright with Chromium 156. Checked document overflow at 375, 390, 768, 1024, 1440 and 1920 CSS pixels on every sitemap route. 92 screenshots covering desktop and phone on all routes plus the remaining homepage sizes. Visually reviewed route contact sheets, individual hero renders, long home layout and form. The calendar intentionally scrolls within its own region.
- PASS Tested mobile and desktop menus, Escape, week navigation, stay details, illustrated booking review, light and dark Orchid dashboard previews, all 24 gallery variants and dialog dismissal, the 22 demonstration choices, calendar, manual family comparison, occupied bed and assigned room filtering, cleaning and supervisor handoff, split transfer, duplicate voucher and pricing review, linked beds, Sinhala search, topic filter, team and API choice handoffs, invalid phone and missing bed count, draft creation, text file and unaddressed email file. A lazy thumbnail could return an empty source on a quick tap. The dialog now selects the appropriate picture source directly and checks decode in both sizes. No unexpected outbound requests. No email integration or production API test.
- PASS axe-core WCAG A/AA checks through 2.1 at 390px on all 44 initial route states. This is automated sampling. Manually verify contrast over both images, zoom, keyboard paths, screen readers and touch on real devices before launch.
- PASS tests/motion.js observed 67 frames in approximately 1.1 seconds in each mode with zero frame gaps over 50 ms. Reduced mode reported no calendar animation. Both modes exercised image controls and product navigation. The photo check waits for each selected image to decode before reading the browser’s current source. No field performance claim.

## Lighthouse

Homepage only, local static server, Lighthouse 13.9.1 mobile defaults and desktop preset, headless Chromium 156. Single final lab runs. Field scores depend on devices, hosting, compression and cache. The first mobile run scored 86 performance. The current home page includes a responsive portrait and the mobile Orchid overview. Recheck the combined payload when changing either asset.

|Mode|Performance|Accessibility|Best practices|SEO|FCP|LCP|CLS|TBT|
|---|---:|---:|---:|---:|---:|---:|---:|---:|
|Mobile|95|100|100|100|1.4 s|2.9 s|0.001|0 ms|
|Desktop|99|100|100|100|0.3 s|0.9 s|0.001|0 ms|

## Release gates

1. Reconcile claims with the approved release and review outstanding risks in the audit. Rehearse the scoped Windows suite and two isolated properties including voucher mappings, external totals, conflict handling, split transfers, finance reconciliation and direct request lifecycle. Capture and approve the missing staff screenshots.
2. Obtain product and native-language review, including Sinhala terms. Validate the synthetic image direction and commercial copy. Revisit the draft when access is available. Compare the existing public URL structure before enabling redirects.
3. Confirm commercial scope and a verified contact/delivery process before advertising a live enquiry channel. The current planner only composes local drafts. No pricing figures, tracking or live delivery.
4. Review mobile image delivery in staging. Lab LCP was 2.9 seconds, above the 2.5-second good threshold.
5. Verify Azure headers, customer host separation, certificates, previews and recovery in staging. No production deployment was attempted.
