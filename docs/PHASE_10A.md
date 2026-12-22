# Phase 10A · single-hotel access

Feature branch only. Windows integration and visual acceptance are required before rollout.

## Activation and scope

1. Use a disposable, migrated development copy. The StaffControl migration adds three tables and an immutable history trigger. It does not change accounts or financial settings. Down refuses to discard a used directory or audit history.
2. Review all active staff, confirm the designated owner and agree limits. Existing hotels retain the previous grants until explicitly enrolled. In a maintenance window, review tools/ProvisionStaffOwner.sql and supply the verified tenant, hotel and user IDs on a development copy. It requires one active membership, an existing manager grant, MFA and an unlocked account. It refuses repeat provisioning.
3. Sign in again. Open Administration → Users & access. Assign roles to existing staff before reopening access. **Every unassigned non-owner is denied immediately after activation.** Staff cannot add owners, remove owner access or administer themselves. Keep the owner and managed claims intact. External identity administration remains a trusted boundary.
4. Revoke sessions or suspend a user from the directory. Suspension removes the assignment, preserves membership and history and requires explicit reassignment. Revalidate on the next request. Never revert to a legacy binary or remove the managed marker to restore access. In an emergency stop service and repair the assignments under controlled administration.

All active sessions require exactly one active membership. No property picker, cross-hotel invitations to existing identities or shared-account recovery. The server resolves the scope before trusting route or form data.

## Controls

- 10A.1–2 · HotelRights defines the action vocabulary, role templates and page and handler gates. A custom role can be copied from a template. Temporary grants require UTC expiry. Denials win. Access hours are whole local hours in a single day. Default coverage is 0–24. Staff changes use an optimistic revision and a per-hotel transaction lock.
- 10A.3 · Invitations use the staff email and a 24-hour random code on /Join. Reissue invalidates the old code. The database stores a digest. Development with email disabled displays the code once to the owner. Configure trusted SMTP before real delivery. Email requests do not certify delivery. Staff recovery uses the existing Identity reset provider and requires a verified email, a single membership and active assignment. It does not remove MFA.
- 10A.4 · Limits apply per user at this hotel. Discounts use percentages. Refund and expense limits use the selected currency. Defaults are zero. Different currencies, over-limit amounts and delegated charge voids need a second authorised person. The owner has direct authority. The requester repeats the same action within 30 minutes, including memo and journal version. Approval consumption and business writes share a transaction. A changed policy clears pending decisions. Occupancy exceptions retain the existing decision log and require another approver.
- 10A.5–6 · Owner and sensitive roles require MFA. Owner sessions are capped at ten, staff default to two. Idle duration follows StaffSession configuration. The directory shows the latest 200 session records and 100 staff events. Separate request audit records denials. Never put guest, payment or credential information in reasons.
- 10A.7 · Role checks complement the original membership and service checks. Room assignments limit housekeeping. Enabling staff administration never opens accounting. No POS or platform support access is granted.
- 10A.8 · Run the Windows verification workflow on the feature branch. StaffStoreTests uses a disposable SQL database for review, replay, membership and session checks. The last scoped Playwright test activates a synthetic owner after the compatibility journeys and checks invitation rotation, replay, restricted routes and suspension. Verify both Orchid themes and mobile layout before release. Linux skips LocalDB coverage.

## Managed staff overview

Orchid follows each user's page grants. The overview requires calendar access to show a room plan. Manager invitations include all active rooms for housekeeping. Earlier Manager invitations inherit this only with a recorded activation and no saved assignment. Saving an empty selection explicitly denies all rooms. Housekeepers require selected rooms or All rooms. The same assignment applies to status tiles, room and bed lists and changes.
