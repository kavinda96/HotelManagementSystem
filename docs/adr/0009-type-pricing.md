# ADR 0009 · Accommodation ownership and type pricing

Proposed for acceptance in PR #9 · R07 · extends ADR 0006

## Context

The earlier 07C revision priced the physical Room row, adjusted it by room seasons and then added a plan. An exchange job could rewrite the LKR base. Separate Rooms and Accommodation pages could change overlapping inventory. This made equivalent units commercially distinct without an explicit type change.

## Decision

Accommodation owns type names, mapping, capacity, numbered units, bed identities, operational details, facilities, links, blocks and retirement. Rates and pricing owns all new commercial inputs. Keep the internal room PK and historical assignments. A numbered unit cannot override a type price. Distinct ongoing pricing requires a distinct type.

TypeRates uses the property-local stable type key already shared by Room.RoomType and AccommodationType.LegacyKey. It never keys on a changeable display name, editable short code or physical room number. Keep those keys stable through renames. Plans use mapped type GUIDs. Restrict reads and writes to verified membership and validate type eligibility on both search and sale. New rate versions are immutable. Resolve concurrent revisions using the scoped unique version index. Group publication uses one serializable transaction.

TypePricing.QuoteType provides a commercial quote without an assignment. It uses the same calendar and plan calculation as StayBook. It does not promise availability, reserve inventory or implement pooled sales. Future channel and public adapters must supply authenticated property scope and combine the result with an inventory check. Resource locks and confirmation remain inside the reservation transaction.

## Consequences

A database upgrade never chooses prices. Even identical legacy values need manager publication. Review differences, split genuinely distinct products, and publish a calendar per key. Reissue legacy plans with explicit eligibility. Preserve the sold nightly snapshot through room moves, later publications, edits to type labels and billing. Decline moves for linked products or unsafe capacity changes.

No frontend migration or change to the 20-phase sequence. Existing image storage, payment execution and a full housekeeping workflow are outside this change. A physical status label records housekeeping information only.
