# Phase 6 security review

This change targets the development branch after PR #4. It does not run a database migration, enable production tenancy or change hotel ownership. Keep the Phase 5 database and recovery gates.

## Permission matrix

In scoped mode there must be exactly one active membership. Each Identity user claim below must have that hotel's GUID as its value in lowercase D format. The server reads grants again on each request. Membership alone and the global Admin role grant no property access. Multiple grants combine, with MFA required across the session if any grant is privileged.

| Grant | Allowed operations | MFA |
| --- | --- | --- |
| hotel:desk | List, view, create, edit and cancel reservations, calendar and availability | Optional |
| hotel:cashier | Reservation list and detail, bills, charges, notes, check-in, checkout and finalization | Required |
| hotel:finance | Dashboard and finalized report | Required |
| hotel:manage | All above, discounts, charge deletion, stay changes in billing, catalog, rooms and property settings | Required |
| Distribution or platform support alone | None | No access |

Email remains subject to existing integration restrictions. Account provisioning stays blocked in scoped mode. Keep platform support disabled until a separate, expiring, property-specific approval and revocation flow exists. An operator must record the approver, reason, target, expiry and review the access log. Never grant support by adding a permanent manager claim.

For the legacy single-property development database only, Admin has manager and staff provisioning rights. Newly registered staff receive legacy:desk with value true. Review existing staff individually before assigning that claim. Accounts without a grant lose access. Never infer rights from staff names or automatically grant all users access.

## Enrollment and incident response

1. Verify staff identity before initial provisioning. Set a unique password of at least 12 characters. Existing password hashes remain valid.
2. Sign in on a trusted device. Privileged accounts without MFA land on authenticator setup. Enter the manual key into an authenticator and verify its six-digit code. Store recovery codes offline. Sign in again and provide a code.
3. A password-only cookie cannot authorize privileged operations. The application checks security stamps on each request. Remembering a browser is disabled. Use a one-time recovery code after password verification if the device is unavailable.
4. For revocation remove grants, deactivate membership and rotate the Identity security stamp. For a lost device, lock the account, verify identity with an independent administrator, invalidate old factors and recovery codes through trusted Identity administration, then supervise re-enrollment. Do not disable MFA globally. Review existing administrator access before rollout.

## Audit evidence

The application appends JSON lines in App_Data/audit by UTC day outside wwwroot. Correlate request, selected handler, pending entity operation, save completion, response or exception by correlation ID. Actor, property and tenant can be absent before authentication or scope resolution. An EF save inside a transaction can still roll back. A response code alone cannot prove a business change. No form values, query strings, credentials, guest names or amounts belong in these files.

Restrict the directory to the service and audited reviewers. Before hosting, forward records to protected append-only storage, monitor delivery and disk space, and approve retention and export rules with the owner. Local files do not provide tamper resistance or cover direct SQL changes. Never include them in support bundles.

## Acceptance checks

- Build the solution and run the separate test project. StaffPolicyTests covers role separation and unknown operations. SessionEvidenceTests covers security stamp refresh.
- Run Windows verification with all SQL tests enabled. PropertyReservationScopeTests exercises missing, disabled, ambiguous and revoked memberships, wrong-property grants, missing MFA and isolation.
- Run both disposable Playwright suites. Each enrolls an authenticator, verifies the password-only redirect, signs in with TOTP and exercises existing hotel workflows. Legacy staff must receive denials for management and finance.
- Validate audit correlation and redaction on synthetic operations. Review existing staff grants and backups before switching development databases. No merge or deployment is implied.
