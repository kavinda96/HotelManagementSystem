# KEEPER UI and UX strategy · R09

## [07D delivery gates](PHASE_07D_IMPLEMENTATION_PLAN.md)

D1 has no new desk controls. D6 must offer quick single-room, editable recommendations, manual type and authorised exact selection through one reservation builder. Show unallocated party, line-level diagnostics, approval impact and totals without losing input. Preserve Phase 09 for the complete frontend replacement.

## Phase 07C · integrated

Accommodation is the single inventory entry on both navigation surfaces. Expose type, physical unit, amenities, linked inventory and maintenance workflows there. Show read-only rates with direct links to Rates and pricing. Managers publish prices and inspect previews. Keep Razor Pages until the scheduled Phase 09 transformation.

[Decision](adr/0009-type-pricing.md) · [Pricing and upgrade runbook](PHASE_07C_RATE_PLANS.md)

Proposed. During 07–08 define [management contracts](ARCHITECTURE.md), journey fixtures and [tokens](DESIGN_SYSTEM.md). During 09 replace the complete existing Razor and Bootstrap visual surface with React and strict TypeScript. Keep Identity, server validation and verified business services. Use a same-origin shell with route ownership flags, generated typed clients after review, a scoped query cache, route-level loading boundaries and local draft state. No dependency is installed or approved by this plan.

## Migration and operating journeys

1. Inventory every route including login, MFA recovery, print, email preview, access denied, error and empty states. Capture permissions, visible fields, totals and task completion baselines. Extract application use cases before cutting over writes.
2. Deliver a shell with role-filtered collapsible navigation, visible hotel and business date, property switcher, command palette, permission-filtered global search and a notification centre with ownership and read state. On switch warn about drafts, cancel requests, clear scoped caches, reauthorise and reject stale writes. Never replay a sensitive POST after sign-in.
3. Dashboard tiles drill into filtered source rows. Show refresh time and definitions. Tables use server sorting, filters, column visibility, saved user/property views, accessible pagination and permission-checked exports.
4. Timeline lanes group types, assigned units and unassigned stays. Drag move or resize previews price and conflict changes. Offer equivalent keyboard actions and a simple list. Confirm after server validation. On conflict retain the original stay, reload availability and offer alternatives. Announce results to assistive technology.
5. Move guest, registration, arrival, folio, cashier, reporting, settings and administration routes in cohorts. Use drawers for quick context and dedicated pages for long tasks. Keep irreversible amounts, currency and property visible at confirmation. Refresh after uncertain results using the receipt.
6. Test mobile housekeeping queues by floor with dirty, cleaning, inspected and blocked states. Show offline and pending actions explicitly. A stale inspection cannot release a blocked room. Design POS for touch modifiers, split checks, kitchen acknowledgement and duplicate-safe retries. Guest templates use constrained branding tokens, localised content and accessible booking forms.

Run old and new views against the same fixtures without dual writes. Roll back route flags on permission, amount, performance or accessibility regression. Retire old routes only after equivalent signed-in journeys, printed outputs, staff review and a rehearsed rollback. Later modules inherit the same patterns.

## Dependency assessment before selection

| Candidate | Fit and trade-off | Evidence needed |
|---|---|---|
| React and TypeScript | Typed composition and ecosystem. Build and upgrade burden. | Review exact React MIT and TypeScript Apache-2.0 distributions, transitive notices, support and bundle budgets. |
| Tailwind CSS | Token-driven styling. Unrestricted utilities can fragment design. | Verify MIT package, build-time scanning, CSP compatibility and theme consistency. |
| shadcn/ui and accessible primitives | Editable components with team-owned updates. Copied code can drift. | Check MIT source and each primitive, provenance, keyboard, focus, screen reader and patch ownership. |
| Timeline, grids, charts, icons and fonts | Compare native tables and small primitives with licensed virtualisation. Premium scheduling may require commercial terms. | Verify SaaS redistribution, seats, RTL, touch, virtual focus and accessible nonvisual alternatives. Reject unclear rights. |

These license families are candidates for verification. Record exact versions, SBOM, advisories, maintenance activity, lockfile integrity, upgrade owner, replacement cost and benchmark before approval. Avoid unreviewed CDNs and dynamic HTML.

## Phase 07D · commercial reservations

The builder sits alongside quick creation. Suggest, edit or manually select a room. Show unallocated and repeated guests, price-only status, exact versus provisional allocation, decision history and a separate hold and confirmation step. Use the existing accessible HTML controls until Phase 09.

[Review gates and operator instructions](PHASE_07D_IMPLEMENTATION_PLAN.md)
