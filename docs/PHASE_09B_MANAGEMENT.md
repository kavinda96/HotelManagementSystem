# Orchid 09B.5 and 09B.6

## Scope

The existing property shell now styles availability, catalogue, accommodation, linked inventory and maintenance, pricing, food, beverages, partners and property settings. The legacy room redirect has no screen. Maintenance continues to use the existing Inventory query. Trade agreements keep their reservation workflow.

ManagementTools indexes rendered headings and uses only links supplied by the signed-in workspace. The original Razor forms, validation, permissions, server-side scoping, anti-forgery tokens, availability checks and price calculations stay in place. Directory filters still run through operations-list.js.

Staff management and signed-in registration remain outside the property shell. Their separate theme switch uses the same browser preference and is scoped to those pages when Orchid is enabled. This does not grant a role or change sign-in, MFA, access policy, accounting or the registration handler.

## Acceptance and verification

From the repository root run `npm --prefix orchid run build` then `python orchid/check_shell.py` with Python Playwright and Chromium installed. The synthetic management cases use the repository availability and directory scripts. They check both themes at 320, 390, 820 and 1440 CSS pixels, including filtering, linked offers, heading focus and draft retention. Representative markup is shared across related routes. The fixture checks do not verify real permissions, saves or database state.

Use the Windows LocalDB development setup with disposable data for final review.

1. Compare manager and desk menus with classic navigation. Verify restricted routes remain restricted. Check long names and mobile keyboard navigation.
2. Filter availability by type, currency and linked offer. Confirm date changes invalidate previous results and the selected offer reaches the correct booking workflow.
3. Add and edit a test unit, check amenities, occupancy and linked stock, then block and release a test room. Verify the affected nights in availability.
4. Review nightly pricing previews, seasonal terms and rate plans. Compare amounts against classic views.
5. Search each directory, validate a draft, review details and cancel a deletion. Switch themes mid-edit and verify the draft and selected property remain unchanged.
6. Review settings, staff list and registration as an authorized administrator. Verify roles and confirmation prompts remain unchanged. Check that no accounting opening is enabled.

To roll back presentation disable Orchid:Shell and restart. Individual routes can opt out through Orchid:Classic:<page>. No database migration is needed.
