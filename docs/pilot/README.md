# KEEPER V2.1 · two-hotel release decision

**Proposed for owner review. No cutover authorised.** Pilot Blue Sky first. Give Rita’s an independent property setup, acceptance run and release decision. A person signs in to exactly one active hotel. No switcher, implicit default hotel or cross-hotel search.

**The desk should answer three questions independently.** What price was agreed? Who owes which charges? Which money has the hotel actually received? A USD 300 prepaid Booking.com stay can have zero guest room balance, zero hotel cash and a pending OTA payout at once. A channel label alone answers none of those questions.

1. [Review the evidence and scope below](#evidence-and-gaps).
2. [Inspect the design, controls and workflows](DESIGN.md) and [open the Orchid prototype](Orchid.html) by downloading the HTML and opening it locally. It uses synthetic data and has no server connection.
3. [Review PR order, test oracles, migration and launch gates](RELEASE.md). See also the [master roadmap](../ROADMAP.md).

### Decisions for the owner

| Decision | Recommended position | Evidence needed before enabling |
|---|---|---|
| Pricing freedom | Keep published and agreed rates as defaults. Permit verified external totals and one-stay negotiation. Missing rates and free stays default off. | Each hotel signs limits, evidence rules and approvers. |
| Credit and visibility | Allow departure with approved third-party debt. Never give guests the internal invoice as a fallback. | Partner terms, credit limits, statutory documents and dispute procedure approved. |
| Payments | Always available. Advanced accounting is a subscriber. No journal dependency in the desk transaction. | Reconcile open balances and approve currency, rounding, document and business-date policies separately per hotel. |
| Early distribution | Staff update extranets with tracked reminders. No claim of synchronisation. | Named shift cover, maximum task age, stop-sell escalation and daily comparison drill. |
| Launch | No production use today. Require 10A–D, applicable 16 and staging evidence before 17. | Local tax adviser signs VAT, service charges, credit notes, numbering, confidentiality and retention. No invented statutory defaults. |

## Evidence and gaps

Reviewed development at **14a64b6** (PR 14, following reports PR 15). Phase 10A **f8fe6a4** is separate, with the same development parent. Its [Windows run](https://github.com/kavinda96/HotelManagementSystem/actions/runs/50474332726) passed 133 tests, six legacy and 23 scoped browser tests, 24 Orchid tests including visual capture, workload and finance checks. These are overlapping suites and synthetic evidence. They do not certify the proposals below. No assumption that every historical branch is integrated. Compare changes against development before reusing any branch. Historical status entries describe their own snapshots.

| Area and repository evidence | Existing capability | Gap and disposition |
|---|---|---|
| 01–06 · global.json, Program.cs, Data/PropertyReservationScope.cs, StaffAccess.cs, SecurityAudit.cs | .NET 10 Razor Pages, SQL Server, Identity, scoped membership, MFA, role and handler checks, correlated audit | Scoped startup explicitly requires approved Development LocalDB. A production host, durable key storage, isolated secrets and durable audit must pass 16. Never bypass this guard to launch. |
| 07 · Services/ReservationBookingGuard.cs, DeskBooking.cs, DeskSearch.cs, MixedOrder.cs, LinkedInventory.cs | Conflict checks, quotes, holds, group and linked products, occupancy decisions | Every sales entry point needs one price contract. Preserve availability, maintenance, party and linked-bed controls even for externally confirmed stays. |
| 07 · TypePricing, PlanPricing, StayBook, SaleWriter, StayAmendment, CommercialHistory | Night and plan data, revisions, sold details, legacy roomPrice fallback | First-night roomPrice cannot reconstruct varying nights. Preserve complete revisions and a separate original comparison. Explicit free nights must survive zero-price fallback. |
| 07 · Models/Reservations, ThirdPartyHandlers, Services/TradeTerms.cs, Reserve/Agreements | Partner links, dated plan terms, gross percentage fee, booking indicators | A third-party flag cannot encode source, debtor or payment. Extend one directory for credit, net contracts, external references and evidence. |
| 08 · Pages/Reserve/Create.cshtml.cs, Billing/_Settlement, FinancialDesk.CanTakePayments and BookingAdvance | Booking receipts and cashier actions exist. CanTakePayments checks IsEnabledAsync against FinancialJournal. | With inactive books, the payment UI disappears. Extract independent operational records first. Removing a visibility guard alone would leave financial writes coupled. |
| 08B · ReservationLifecycle, FinancialDesk.PrepareInvoice/Invoice, JournalRules, FinanceControls, FinancialJournal migration | Finalization, deposits, allocation, reversal, drawer and accounting rules, request fingerprints | Keep the controls. Separate operational allocation from GL posting. Add true security custody, third-party coverage and many-to-many settlements. |
| 09 · orchid/navigation.tsx, Reservations.tsx, Operations.tsx, Pages/Billing/_Invoice.cshtml | Reusable responsive shell and booking controls. Invoice displays room data and FolioTotal. | Separate server projections and document audiences. CSS hiding or subtracting a line in the browser could disclose rates. |
| 10 · PropertySettings, separate 10A HotelRights, StaffStore and StaffReview | Basic parameters on development. Branch adds roles, exceptions, sessions, MFA and approval retries. | Integrate only after independent review. Recheck sensitive actions at commit. Replace journal-dependent approval inputs with stable operational revisions. No self-approval for escalated actions. |
| 13–14 · ADR 0004 and 0007 | Provider boundary and delivery proposals | No verified gateway or live OTA sync assumed. Manual references, receipt verification and task evidence are pilot requirements. Automated connectors follow certification. |
| Reporting · Pages/Reports.cshtml.cs and Transactions.cshtml.cs | Operational sales from billing lines versus separate journal activity | Add operational cash, liabilities, payout exceptions and settlement ageing without requiring the GL. Keep extended BI in 20C. |
| 16–17 · docs/DEPLOYMENT.md, tests/browser, tools/LocalDbAudit | Rehearsal tools and synthetic tests | No live balances, signed recovery evidence or Rita’s production configuration verified. Each needs its own cutover. |

### Practices worth adopting

Use a front-desk folio per payer, an immutable sold-rate history, shift handover exceptions and batch remittance matching. Measure time to collect an advance, unresolved payout age, stale channel tasks and accidental duplicate collections during pilot. Target zero duplicate postings and guest disclosures. Set speed and staffing thresholds from the actual desk rehearsal. Avoid copying the complexity of a chain-wide PMS into two independent operations.
