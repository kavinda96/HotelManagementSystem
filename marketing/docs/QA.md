# Acceptance and QA record

Baseline 6e056b9 on codex/windows-development-setup. Marketing only. No Azure, DNS, email configuration, authentication, migrations, hotel business logic or public booking contract changes.

## Application checks

- PASS .NET SDK 10.0.405, dotnet build RazorPagesMovie.sln with zero warnings and errors. The separate HotelManagementSystem.Tests run passed 306, skipped 12 and failed zero. Inspect skip gates on Windows before claiming full coverage.
- PASS Orchid npm ci and build, voucher-parser.mjs, quick-external-total.cjs with and without --scheduled-move, voucher-import.cjs, smart-calendar.cjs, stay-drawer.cjs and multi-source.cjs using Chromium and mocked responses. The external example explicitly checks Total, 13,000 original and 10,000 reviewed, including the advance limit. This verifies the UI path only.
- BLOCKED Disposable scoped SQL and signed-in captures. Linux cannot run the required Windows LocalDB provider. The isolated app returned a login redirect and logged PlatformNotSupportedException. No production data, login bypass, or switch to an unapproved database. See [capture protocol](CAPTURES.md).

## Marketing checks

- PASS Static build with 31 indexable routes plus a 404. Tests in tests/site.test.js cover both payer balances, both external totals, split price, stock issue example, duplicate review, manual allocation, linked availability, calendar rendering, unique titles and descriptions, canonical URLs, structured data parsing, static local links, fragment targets and image sources.
- PASS Playwright with Chromium 156. Checked document overflow at 375, 390, 768, 1024, 1440 and 1920 CSS pixels on every sitemap route. Desktop and phone screenshots for all routes plus the remaining homepage sizes. Visually reviewed route contact sheets, individual hero renders, long home layout and form. The calendar intentionally scrolls within its own region.
- PASS Tested mobile and desktop menus, Escape, week navigation, stay details, illustrated booking review, screenshot dialog, all demo selectors and step flows, Sinhala text search, API choice handoff, invalid phone and missing bed count, draft and local download. No unexpected outbound requests. No email integration or production API test.
- PASS axe-core WCAG A/AA checks through 2.1 at 390px on the 31 initial route states. This is automated sampling. Manually verify contrast over both images, zoom, keyboard paths, screen readers and touch on real devices before launch.
- PASS tests/motion.js observed 67 animation frames over approximately 1.1 seconds, zero frame gaps over 50ms on this machine. Reduced mode reported no calendar animation. Both modes exercised image controls and product navigation. No field performance claim.

## Lighthouse

Homepage only, local static server, Lighthouse 13.9.1 mobile defaults and desktop preset, headless Chromium 156. Single final lab runs. Field scores depend on devices, hosting, compression and cache. The first mobile run scored 86 performance. Responsive portrait imagery reduced initial mobile image payload from about 340 to 90 KiB.

|Mode|Performance|Accessibility|Best practices|SEO|FCP|LCP|CLS|TBT|
|---|---:|---:|---:|---:|---:|---:|---:|---:|
|Mobile|98|100|100|100|1.1 s|2.3 s|0.001|20 ms|
|Desktop|100|100|100|100|0.3 s|0.8 s|0.001|0 ms|

## Release gates

1. Reconcile claims with the approved release and review outstanding risks in the audit. Rehearse the scoped Windows suite and two isolated properties including voucher mappings, external totals, conflict handling, split transfers, finance reconciliation and direct request lifecycle. Capture and approve the missing staff screenshots.
2. Obtain product and native-language review, including Sinhala terms. Validate the synthetic image direction and commercial copy. Revisit the draft when access is available. Compare the existing public URL structure before enabling redirects.
3. Confirm commercial scope and a verified contact/delivery process before advertising a live enquiry channel. The current planner only composes local drafts. No pricing figures, tracking or live delivery.
4. Verify Azure headers, customer host separation, certificates, previews and recovery in staging. No production deployment was attempted.
