# Orchid 09B.3 and 09B.4

The signed-in Orchid shell scopes screen styles to guest profiles, billing, finance and daily reconciliation. The index reads rendered headings on guest and finance pages. Its buttons move focus without submitting forms or changing URLs. Billing keeps the existing hash navigation, server actions, validation, confirmation and invoice outputs. No accounting switches, grants or database changes are required.

## Verification

Build with `npm --prefix orchid run build`. Run `python orchid/check_shell.py` with Playwright and Chromium available. The suite uses synthetic markup, repository styles and the existing folio script. It covers both themes, navigation, cancelling confirmation through the native fallback, and omitting shortcuts for missing sections. It does not prove server authorization or transaction correctness.

## Development review

Use a disposable test property. Do not open production accounting.

- Check guest search and duplicates, profile editing, confirmation for merge and unlink, registration and stay history. Confirm staff cannot see manager actions.
- Check arrivals, cancellation of check-in and checkout, and completed transitions on separate test stays. Verify charges and balances against the classic view.
- Inspect food autocomplete, extra charges, notes, history, draft and finalized invoices, print preview and PDF. Verify unavailable actions remain unavailable.
- Check daily reconciliation, report dates, read-only views and the disabled accounting state. Compare property-specific data across two test properties.
- Repeat in both themes at phone and desktop widths. Check keyboard focus, long names and large currency amounts. Use the classic menu to compare or disable the Orchid shell to roll back presentation.
