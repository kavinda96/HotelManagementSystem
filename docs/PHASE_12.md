# Phase 12 · Hotel websites

## Local preview

Apply migration 20261226090000_HotelWebsites to a backed-up development database. Start Blue Sky and sign in as owner. In Property settings → Website select Ocean or Garden, enter public contact details, choose the existing accommodation types to feature, then save and preview. Use only approved public information. Each property uses its own staff session and database scope. A visual theme never selects another hotel's inventory.

Hotel Blue Sky starts with Ocean. Hotels with names or codes beginning with Rita start with Garden. Both can change styles. These are templates, not assertions about room equipment, location or rates. Replace the sample introduction and translations before publication. The editor supports up to 60 types, one image per featured type and a cover. Place licensed files under /media/ on the same origin via the static host, or use approved images.unsplash.com photo URLs. Remote images disclose the viewer's IP to the provider. Leave images blank for illustrations. The editor does not upload files.

Use the Sinhala switch to check localized content. Missing translations fall back to English. Phase 11 booking and policy text remains in English. Room links pass only a type code. The booking page reloads current types, validates dates and guests and requests server pricing. Configure Request mode for both pilot properties. No online payment or automatic approval is enabled by selecting a theme. Local booking uses the Phase 11 simulator with the same access and mail controls. Use synthetic contacts only.

## Publishing

Saving a draft updates property staff configuration. Publishing copies only the validated public projection to HotelWebsites under a serializable transaction with owner checks and an audit event. Withdrawal clears the projection. Restoring copies the previous version into draft for review and explicit republication. The publication switch is independent of direct booking policy. Hidden website cards do not withdraw inventory from the booking engine.

Each public host needs its own verified DNS, TLS, exact Public__Domain and restricted database identity mapped to the matching enabled DirectSites row as described in PHASE_11/operations.md. Match the hostname and principal at deployment. The procedure dbo.PublicWebsite gives KeeperBookingApi only the matching publication, never drafts. Verify two distinct identities against synthetic hosts before enabling ingress. Keep Public__Website and Public__Enabled off until approved. The former controls the landing page at / and the latter gates the public API and assets. Test the booking dispatcher, mail, challenge keys and recovery in staging. Do not expose the staff host.

## Rollback

Disable Public__Website and drain requests. Preserve the publication, staff settings and audit records in a matched backup. Prefer rolling the website host back with ingress off and retaining the additive schema. Downgrading the migration drops the published projection. Older staff versions can discard unknown website fields on their next settings write, so stop writes and restore matching data before downgrading.
