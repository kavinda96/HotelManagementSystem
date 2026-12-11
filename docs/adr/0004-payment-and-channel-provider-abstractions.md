# ADR 0004. Provider-independent payments and channels

**Status:** Proposed for Phases 13 and 14.

**Context.** The repository currently has optional email and FX integration. PayHere and Aiosell are candidates with varying commercial and technical capabilities.

**Decision.** Model hotel payment intents, merchant references and reconciliation independently of providers. Model distribution mappings, inventory, rates and imports independently of OTAs. Use adapters, verified webhooks, durable inbox/outbox and scoped idempotency. Keep provider secrets per property and subscription billing separate.

**Alternatives and consequences.** Provider-specific fields in core models would make switching costly. Direct OTA integration requires approval and support. Abstraction adds mapping and reconciliation effort. Verify property-specific scope, provider capability, ordering and replay in approved sandboxes. See [integrations](../INTEGRATIONS.md).
