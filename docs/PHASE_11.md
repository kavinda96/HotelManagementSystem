# Phase 11 · Direct requests

Phase 07 supplies DeskSearch, the serializable inventory lock, Holds and SaleWriter. Phase 08 supplies BookingAdvance only for verified funds. Phase 10 supplies HOTELWEBSITE pricing, hotel rights and protected EmailDeliveries. ADR 0003 prohibits granting the public identity staff access. The original confirm endpoint becomes a policy-driven submission. Pending approval is the default for every property. Only a validated instant policy can convert a public submission without staff action.

## Delivery sequence and acceptance

1. Foundation. Separate .NET host and narrow SQL procedure boundary. A single deployment binding maps a verified website host and dedicated SQL principal to exactly one hotel. No staff assembly or cookies in the public host.
2. 11A. Public inventory and nightly quote projection. Use bounded short holds with distinct approval and payment deadlines. Verify overlapping staff writes under the existing property lock.
3. 11B. Store property policies, short-lived transport operations, durable requests including immutable original and versioned offers, scoped reservation link and activity events. Serialize retries and require possession of an expiring random guest secret. No guest approval route.
4. 11C. Staff inbox, approval, payment evidence and transactional mail. Commit changes and protected mail together. SMTP runs after commit.
5. 11D. Test cross-property denial, anonymous input constraints, replay, races, expiration and reporting against synthetic properties. Keep launch disabled until permissions, recovery, bot controls and scale are verified.

```mermaid
flowchart LR
 Website --> API[Separate public API]
 API -->|execute only| Inbox[SQL command mailbox]
 Inbox --> Worker[Private dispatcher in staff host]
 Staff[Orchid Razor Pages] --> Direct[Direct booking service]
 Worker --> Direct
 Direct --> Desk[DeskSearch and SourcePricing]
 Direct --> Writer[SaleWriter and financial desk]
 Direct --> Outbox[EmailDeliveries]
 Outbox --> MailWorker
```

```mermaid
stateDiagram-v2
 [*] --> Quoted
 Quoted --> PendingApproval
 Quoted --> AwaitingAdvancePayment
 Quoted --> Confirmed: instant only
 PendingApproval --> AwaitingAdvancePayment
 PendingApproval --> Confirmed: staff
 AwaitingAdvancePayment --> Confirmed: staff verifies funds
 PendingApproval --> Offered
 AwaitingAdvancePayment --> Offered
 Offered --> PendingApproval: guest accepts specific revision
 PendingApproval --> Declined
 PendingApproval --> Expired
 PendingApproval --> Cancelled
 AwaitingAdvancePayment --> Expired
 Offered --> Expired
```

Customer acceptance never grants staff approval. Decline and cancellation also release outstanding offers and payment holds. Phase 12 owns website UI. Phase 13 owns online settlement. Phase 14 owns OTA.
