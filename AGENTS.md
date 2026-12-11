# Repository engineering rules

Read [project status](docs/PROJECT_STATUS.md), the active phase in the [roadmap](docs/ROADMAP.md), and the relevant architecture decisions before changing code. Use the existing checkout and preserve local changes. The verified Phase 2 baseline is the merge of PR #2 into `codex/windows-development-setup`. Work from the approved development baseline on a focused feature branch.

- Preserve working features and backward compatibility where practical. Avoid unnecessary rewrites and keep phases separate.
- Maintain explicit acceptance criteria for each phase. Update related documentation and use focused commits and reviewable PRs.
- Do not merge into `master` or deploy without explicit owner approval.
- Protect credentials and guest information in code, telemetry, test data, screenshots, and support artifacts. Never test against production databases.
- Keep authentication and authorization enabled during tests. Derive tenant, property, prices, and permissions on the server. Treat client identifiers and monetary amounts as untrusted inputs.
- Use parameterized queries, validated inputs, safe output encoding, and explicit authorization at the operation boundary.
- Require tenant isolation tests for every tenant-owned data operation once tenancy is introduced. Include negative cases for reads, writes, relationships, jobs, and exports.
- Require idempotency and concurrency tests for critical booking and payment operations. Do not silently swallow financial or integration exceptions. Persist recoverable failures with redacted diagnostics and surface unresolved reconciliation.
- Use decimal-based financial arithmetic, explicit currency, and documented rounding rules.
- Prohibit destructive migrations without an approved migration and recovery plan. Review SQL, preserve legacy data, and rehearse recovery on a disposable copy.
- Keep external integrations optional until credentials and commercial access are verified. Keep sandbox and production identities separate.
- Run the relevant checks and report outcomes as passed, failed, skipped, or unrun. Record environment limitations.

The solution currently contains the app only. Build `RazorPagesMovie.sln` and run `dotnet test tests/HotelManagementSystem.Tests/HotelManagementSystem.Tests.csproj` separately. SQL Server integration and browser commands are in [testing strategy](docs/TESTING_STRATEGY.md). Use [Windows setup](README.md) for LocalDB.
