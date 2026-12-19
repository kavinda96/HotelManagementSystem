# ADR 0011 · Pooled inventory and physical commitments

Approved design · D4–D5 · extends [0006](0006-linked-inventory.md)

Use immutable product versions expanded to canonical leaves per local night. Reject cycles, duplicate membership and unsafe remapping. Whole dorm claims all its beds, separate beds coexist. Villas, rooms, apartments, connected groups and maintenance use the same leaves. Test whole vs component in both directions. Pin exact, guaranteed, locked and occupied assignments. Pooled sales have continuous internal provisional allocations. Rearrange only compatible provisional units under transaction. Never infer continuity from nightly counts or silently split a stay.

Every writer locks in stable scope, leaf and service-date order. Under SQL Server serializable transactions, re-read eligibility, expiry and commitments after waiting. Require unique active scoped leaf/night, one terminal hold transition and one scoped command receipt per idempotency key bound to request hash. Reject a changed payload on retry. Convert existing claims in place, commit revision, claims and receipt together. Retry the complete command only on safe transient conflicts. Test opposing sales, maintenance, late expiry and multi-unit rollback. D1 historical assignments provide no claims.
