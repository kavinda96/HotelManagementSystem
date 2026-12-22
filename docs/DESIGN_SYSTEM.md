# KEEPER design system · proposed R09 and X4

Design operational screens for fast scanning and confident decisions. A reservation row prioritises guest display name, arrival and departure, type and number, readiness, balance with currency, and next permitted action. Keep full identity details behind authorised disclosure.

| Token | Starting specification | Verification |
|---|---|---|
| Type | System sans with locale fallbacks. 16 px body, 14 px dense tables, 20/28 px headings. Tabular figures for money. | 200% text zoom and translated strings without clipping. |
| Rhythm | 4 px base, 8/12/16 px control spacing, 24/32 px sections, 8 px radius | 44 px touch targets for POS and mobile, comfortable and compact desktop densities. |
| Light | Surface #FFFFFF, ink #172B3A, accent #006456 | Confirm every interactive pair including focus and disabled distinctions. |
| Dark | Surface #10212B, ink #F1F5F9, accent #5EEAD4 | Test system preference, manual override and high contrast. |
| Icons and motion | Consistent 20 px line icons with text labels or accessible names, reduced-motion alternative | No status by colour, position or motion alone. |

Use semantic tokens for surface, raised surface, text, muted text, border, focus, success, caution and danger. Separate booking status, payment status and readiness. A paid reservation can still be awaiting inspection. Theme overrides must pass contrast checks before publication.

Desktop uses persistent collapsible rail and toolbar. At tablet widths collapse secondary panels into drawers. On narrow screens prioritise action cards, sticky safe-area controls and list alternatives to timelines. Test 320, 768 and 1440 CSS pixels, landscape touch and RTL. Scope responsive exceptions to truly two-dimensional data.

Document each primitive with anatomy, variants, states, translations and keyboard contract. Forms use persistent labels, logical groups, inline errors linked to fields and a focusable error summary. Dialogs name the action, contain focus, allow safe cancellation and restore focus. Drawers distinguish modal and nonmodal behaviour. Loading announces progress without shifting focus. Provide empty, filtered-empty, denied, offline, stale and retry states. Test WCAG 2.2 AA including 4.5:1 normal text and 3:1 large text and essential controls. Review visual snapshots in both themes plus manual keyboard and screen reader flows before promoting a component.

### Staff feedback and navigation

Place Property settings section shortcuts below the heading. Use Orchid accent and surface colours for email navigation. Use data-keeper-confirm on a form or its submit button for conditional submission. Escape and Cancel must send no request. For scripted actions await keeperConfirm before sending. Use keeperNotice for informational messages. Browser error pages must preserve the status, hide internal details and include a support reference. Keep API responses independent of HTML navigation.

On narrow screens the All pages button opens the same permission-filtered drawer as desktop search. New reservation precedes the utility buttons. Staff supply a full name at activation or registration. Use the keeper:display-name claim for greetings and a neutral greeting for older accounts. Keep sign-in and access checks independent of this label.
