# ADR 0006 · One inventory authority for linked accommodation

Proposed · R07, G07B–E · extends [ADR 0002](0002-multi-tenant-database-strategy.md)

A villa may be sold exclusively or by room. A dorm can be private or sold by bed. Independent channel counters can sell the same night twice. Per-night free counts can also conceal a mid-stay move.

Choose one physical leaf per indivisible resource. Expand a sale into its required leaf set for each local night in the half-open stay. An exclusive sale locks every descendant. A type booking reserves continuous feasible resources internally while leaving the guest-facing number unassigned. Allow replanning of provisional allocations under the same locks. Preserve fixed commitments and require agreement for moves. If feasibility cannot be proved within a bounded search, fail closed and offer alternatives.

Reject separate pools for each channel and fixed assignments as the only sales model. The cost is more slot rows and contention for buyouts. Measure long stays and deadlocks. Test opposite-direction races, fragmented nights, expiry, moves and atomic rollback before release. Keep exact-number sales available during transition.
