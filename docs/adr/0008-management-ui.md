# ADR 0008 · Incremental management UI replacement

Proposed · R07–10, G09 · extends [ADR 0001](0001-incremental-modular-monolith.md)

Razor handlers mix presentation, data access and operational policy. A simultaneous backend rewrite would duplicate verified behaviour. Extract shared authorised use cases first and place versioned same-origin management APIs over them. Replace staff routes in cohorts during 09. Keep public booking on its separate trust boundary. Avoid permanent mixed navigation and duplicate client-side pricing rules.

React, TypeScript, Tailwind CSS and shadcn/ui are the target stack subject to [dependency review](../UI_UX_STRATEGY.md). No package decision or installation is implied. The temporary cost is maintaining two presenters and compatibility tests. Retire each legacy route only after parity and owner sign-off. Keep a route rollback until the next stable release.
