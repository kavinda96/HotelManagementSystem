# KEEPER · User & Access Management

**Pilot scope amendment** · [V2.1](pilot/README.md) requires exactly one active hotel. Cases involving switching below are deferred. Test separate principals, denied ambiguous memberships, forged scope and stale requests instead.

B13 · Owner direction recorded 18 December 2026 · Planned work

A hotel owner can decide who may perform each action at each property. KEEPER operators manage the service separately. This plan extends [R06, R09B, R10A and R18A–B](MASTER_REQUIREMENTS.md) within the existing [release boundaries](ROADMAP.md). No application changes or release sign-off are implied.

## 09 · Orchid designs and existing staff routes

Under Administration → Users & Access, design a searchable staff directory, invitations, employee details, property assignments, roles, permissions, sessions and activity history. Show account status, effective permissions, their source, expiry and approval limits. Preview the affected people and properties before saving a role change. Explain denied actions without revealing another hotel's data.

Use the Orchid navigation rail, plum and apricot palette, DM Sans and both themes. Provide a compact permissions matrix on desktop and a searchable action list on phones. Include keyboard operation, visible focus, text status labels, loading, empty, failed and stale-edit states. Review mockups before production work. Migrate existing routes in 09B. New administration workflows ship in 10A.

## 10A · Hotel administration

- Invite by email with a single-use, expiring, property-bound invitation. Support resend, cancellation, activation, deactivation, reactivation and password recovery. Reissuing an invitation invalidates the previous link. Preserve staff history after departure.
- Assign different roles to the same employee at different properties. Offer owner, manager, receptionist, cashier, accountant, housekeeper, housekeeping supervisor and auditor templates. Add restaurant and maintenance templates when their modules are enabled. Owners can copy and edit custom roles.
- Separate viewing, creating, editing, cancelling, approving, exporting and administering. Include rate edits, discounts, refunds, occupancy exceptions, financial reports and staff administration. Show how role grants and individual exceptions combine. Require reasons for exceptions and support expiry.
- Show login history, active sessions and redacted activity. Allow authorised administrators to revoke property access and force sign-out within their scope. Keep identity-wide recovery separate from property administration. Preserve access to unrelated properties.
- Enforce Phase 06 membership, privileged MFA and least privilege on the server for every operation. Default to denial. A disabled membership, expired grant, explicit denial or missing entitlement takes precedence over an allow. Never delegate beyond the grantor's authority, allow self-escalation or remove the last active owner. Reject stale permission updates.
- Configure discount and refund approval limits per property, with explicit units and currency. Within the limit, require the underlying permission. Above it, require a different authorised approver before posting. Recheck permissions and amounts at execution. Preserve Phase 07 occupancy rules and Phase 08 settlement, journal and cashier controls. An occupancy exception requires a permitted policy, authority, reason and audit record.
- Record actor, target, property, time, reason, outcome and redacted changes for sensitive actions. Exclude passwords, tokens and recovery codes. Confirm initial role grants, exception policy and financial thresholds with the owner before enabling them.

## 18 · Commercial platform administration

Provide a separate KEEPER operator console for registered hotels, owner provisioning and recovery, subscriptions, plans, module entitlements, usage and platform administrator accounts. Separate platform administration from support privileges. Neither automatically confers hotel staff permissions.

Require an approved, time-limited support grant for a named operator, tenant, property, purpose and action set. Require privileged MFA, show the active scope and audit grant, use, expiry and revocation. Block further access on expiry or withdrawal. Preserve subscription grace, guest departure, export and retention safeguards.

## Acceptance evidence

Use synthetic staff at two properties in one tenant and a third in another. Apply the [cross-cutting evidence rules](ACCEPTANCE_CRITERIA.md). Record the build, fixture, decisions, before and after state, redacted audit trail and test results. Rejected operations must leave business state unchanged.

| Gate | Demonstration | Expected result |
|---|---|---|
| G09 | Walk through invite, access review and revocation in both themes on desktop, tablet and phone with keyboard, touch and assistive technology. | Staff can identify the property, granted actions and denial reasons. Existing routes retain permission parity and rollback evidence. |
| G10 | Resend an invite, replay the old and accepted links, test an expired link, then deactivate and reactivate the employee. | Only the current valid invitation works once. Old sessions remain invalid and history survives. |
| G10 | Give one employee reception at A and housekeeping at B. Switch during an edit, replay a request against C and revoke A during a session. | No stale or cross-scope reads, writes or exports. B remains limited to housekeeping. Revoked A access fails on the next request. |
| G10 | Copy a role, deny one inherited action, expire a temporary grant, attempt self-promotion and concurrently remove the final owners. | Effective permissions match the display. Direct requests enforce denials. At least one active owner remains. |
| G10 | Test at and above both financial limits, self-approval, duplicate approval and an unauthorised occupancy exception. | Only permitted changes succeed. Escalation requires independent approval. No duplicate posting or policy bypass occurs. |
| G18 | Provision a hotel, change a plan, attempt direct hotel access, then use, revoke and expire separate support grants. | Only approved actions within the active scope succeed. Cross-tenant access fails and activity is traceable. |

For rollback, revert this documentation change independently. Each implementation increment must prove a return to the previous supported workflow without restoring revoked access or deleting audit evidence.
