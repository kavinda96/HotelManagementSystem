# ADR 0003. Restricted public booking boundary

**Status:** Proposed for Phase 11.

**Context.** The PMS uses staff cookie sessions and an unrestricted application DbContext. Public websites need quotes and booking capabilities with a smaller blast radius.

**Decision.** Deploy a separate booking API. Resolve property from a verified host/config mapping, compute quotes on the server, and grant only published availability access and execution of constrained booking operations. Use the same booking invariants and transactional writer as staff flows. Apply request budgets, rate limits and narrowly scoped guest capabilities.

**Alternatives and consequences.** Direct PMS database or staff endpoint reuse would expose too much authority. A second autonomous inventory store introduces reconciliation and double-booking risk. Prove SQL permissions, scope and consistency on real SQL Server; verify compromise containment and recovery before public release.
