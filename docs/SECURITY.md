# Security architecture

See [Phase 6 controls and acceptance checks](PHASE_06_SECURITY.md) for the current implementation. The assessment below describes the original baseline and target architecture.

The current application is single-property. `Program.cs` registers Identity and cookie auth; administration requires `Admin`, beverage maintenance and ordinary front-desk paths require authentication, and billing uses server prices and note attribution. The broad authenticated operations surface, six-character password baseline, scaffolded account pages with inconsistent Identity types, and lack of scoped auditing remain production risks. Historical SMTP and exchange-rate credentials require owner review and rotation where genuine. The authoritative live configuration path is user secrets for development and managed secret storage in hosted environments.

## Authorization and trust

- Resolve the authenticated user, then resolve the requested tenant/property from a verified host or selector and active memberships. A requested scope is a lookup hint. Apply deny-by-default operation policies to both handlers and application use cases; verify ownership before reads and commits. Missing or revoked memberships must fail closed.
- Separate front desk, cashier, finance, manager, distribution, and platform support permissions. Require MFA for privileged accounts and design revocation, lockout recovery, and auditable limited-duration support access. Platform roles confer no implicit guest data access.
- Keep cookie auth and antiforgery for management writes. Public booking uses its own trust boundary and no privileged staff cookies. Authorize guest access to resources with narrow, expiring capabilities where needed. Enforce request and body limits and rate-limit by property and abusive client signals. Avoid disclosing guest records or internal prices.
- Apply scoped caching and storage policy as documented in the [database design](DATABASE_DESIGN.md). Do not trust client-provided fields for scope, pricing, permissions, or payment status. Redact guest identity, tokens, PAN and credentials from logs, test artifacts, PDFs and support exports.
- Enforce TLS and managed HSTS at the appropriate edge, with reviewed forwarding headers, secrets rotation and separation by environment. Apply CSP and review third-party scripts. Use parameterized queries and safe encoding. Contain user uploads with size, content, and authorization checks before opening or emailing them.
- Record append-oriented audit events for permission, scope, cash, refund, price and configuration changes. Include actor, action, scoped resource and correlation ID with minimized before/after data. Protect against modification and define retention, export, and deletion policies with jurisdictional review.

## Release evidence

Security gates include dependency and secret scanning, authorization matrix coverage, cross-tenant CRUD and relationship tests, scoped report and blob access tests, and threat modeling for holds, provider events and privileged administration. Phase 16 adds penetration testing through approved processes, alert drills, rollback validation, and evidence of credential rotation and access review. See [public API boundary](adr/0003-public-api-security-boundary.md) and [integrations](INTEGRATIONS.md).
