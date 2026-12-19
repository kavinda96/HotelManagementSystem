# Phase 09C · Orchid theme and keyboard review

This increment covers the staff screens in the [09A inventory](PHASE_09A_ORCHID.md). G09 remains open pending signed-in evidence and owner review.

## Behaviour

- Keyboard users can skip the fixed header and navigation. The mobile menu follows the surface, text and selection tokens. The current link retains a distinct treatment. Reduced motion and Windows contrast preferences get dedicated styles.
- On the room plan, check the legend and stays together. Away, holds, groups, maintenance and tentative stays have dark fills. A hover over a free night should follow the theme.
- The module request starts before blocking jQuery loads. It still executes as a deferred module. The stylesheet retains its cascade order. A slow network can still trigger the existing classic fallback.
- The server still controls granted pages, scope and all mutations. No database migration, accounting switch, route grant, or production rollout is part of this change.

## Repeatable checks

From the repository root, install the locked dependencies with `npm ci --prefix orchid`, run `npm run build --prefix orchid`, then run `python orchid/check_shell.py` with Python Playwright and Chromium installed. Set CHROMIUM_PATH if using system Chromium.

The synthetic matrix uses 320, 390, 820 and 1440 CSS pixels. Each width exercises light and dark mode across these fixtures.

| Area | Coverage |
| --- | --- |
| Planning | Homepage and CalenderView, sample queues and seven stay states |
| Reservations | Index, Create, Builder, Mixed, Blocks, Holds, Tentative, Care, Agreements, Edit, Amend, Delete, Details and Finalized/Index |
| Operations | Guests, Day, Billing/Index and Finance |
| Management | Availability, Catalogue, Inventory, RatePlans, TypeRates, Occasions, PropertySettings, six accommodation pages, index and four record pages each for food, beverages and partners |
| Separate account styles | Staff administration and signed-in registration |

The suite checks representative components and shell surfaces. Record pages share simplified markup. It does not render every real Razor form, error state, dialog or role. Public sign-in, MFA, redirects, stubs, public information and error pages remain outside the staff shell.

## Before closing G09

1. Run the full SQL-backed test suite and authenticated scoped browser journey on disposable Windows LocalDB. The authenticated Orchid check exercises the skip link and both themes before checking menu permissions. Compare permitted actions, room counts, currency totals and cross-property exclusions against classic pages using the same seed and role.
2. Inspect a cold refresh on a throttled connection, theme persistence, keyboard order, screen reader announcements, touch scrolling, 200% zoom, print invoices and the mobile Bootstrap drawer. Check real room cards, mixed booking, housekeeping and long translated labels. Capture only synthetic data.
3. Exercise Use classic menu and set Orchid:Classic:/Reserve/Index to true in development to verify route rollback. Clear the override afterwards. For full rollback disable both Orchid:Shell and Orchid:CalendarNavigation, then restart. Retain all finance restrictions.

## Visual review evidence

Set ORCHID_FIXTURE_SHOTS to a temporary folder when running check_shell.py to save paired synthetic screenshots. The four widths produce 400 PNG files. The sample markup is deliberately abbreviated.

On Windows, build Orchid and run the complete scoped journey with KEEPER_VISUAL_REVIEW=1, Orchid__Shell=true and Orchid__CalendarNavigation=true. The optional final check uses the signed-in synthetic manager on the disposable LocalDB server. It walks unique URLs from the granted property and booking menus, including filtered links. It checks document width at 1440, 820 and 390 pixels and saves full-page light and dark PNGs under tests/browser/test-results. Review these locally before the next Playwright run clears the folder. Do not commit screenshots.

This checks menu destinations. Record-specific pages such as populated folios and edit dialogs, other roles, print, screen readers and physical touch still need individual review. The screenshot check does not approve the design or enable production accounting.
