# ADR 0002. Shared tenant database with enforced scope

**Status:** Proposed for Phase 05.

**Context.** The current `RazorPagesMovieContext` has shared Identity and unscoped hotel tables. Existing rows must survive transition.

**Decision.** Start with shared Azure SQL and explicit tenant/property ownership, composite relationship keys, scoped uniqueness, membership authorization, and scope-aware repositories, jobs and storage. EF filters add defense in depth. Add scope via reviewed expansion and backfill before requiring it. Keep routing capable of dedicated tenant databases later.

**Alternatives and consequences.** Database per property up front simplifies some isolation concerns but adds deployment, restore and reporting complexity. Shared hosting introduces noisy-neighbor and cross-scope risk. Require direct cross-tenant constraint and application tests before opening tenant access. Consider RLS after validating pooling and operational access. See [database design](../DATABASE_DESIGN.md).
