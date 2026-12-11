# ADR 0001. Incremental modular monolith

**Status:** Proposed in Phase 03.

**Context.** Razor Pages, services and EF share one project and transaction boundary. Phase 2 centralized booking conflicts and lifecycle but the handlers still own several writes.

**Decision.** Keep that host and extract modules by workflow. Application commands enforce domain policies and use infrastructure adapters. Add React screen by screen. Keep inventory writes and associated events atomic. Public booking later gets an independent host with restricted persistence capabilities under ADR 0003.

**Alternatives and consequences.** Distributed services would add deployment and consistency work before measured need. A full replacement would sacrifice verified Windows workflows. Incremental extraction requires compatibility adapters, explicit ownership and tests to prevent cross-module shortcuts. Revisit physical separation after independent scaling or operating needs are demonstrated.
