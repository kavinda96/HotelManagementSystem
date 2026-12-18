# Phase 08 · Financial engine review

The operator accepted Phase 07 for development progression. This branch starts from 5a3f24b. R08A and R08B remain under review. G08 is open. Do not enable for live hotel accounting. No historical import occurs.

## Rehearsal

Use a disposable SQL Server copy with the complete preceding migration history. Capture row counts, per-currency reservation and invoice totals and an independently restorable backup. From the repository root run the following against the disposable configuration only.

```powershell
dotnet build RazorPagesMovie/RazorPagesMovie.csproj
dotnet run --project tests/FinanceChecks
dotnet ef migrations list --project RazorPagesMovie
dotnet ef migrations script 20261217090000_ShortHolds 20261218090000_FinancialJournal --project RazorPagesMovie --output finance-review.sql
```

Check the migration list and use the actual preceding ID if different. Verify database identity and review the script before applying it on that copy. The new table requires the scoped Reservations alternate key. Verify the unchanged historical controls after migration.

```powershell
dotnet ef database update 20261218090000_FinancialJournal --project RazorPagesMovie
```

The migration does not open books. Finance__AllowOpening defaults to false. Only the disposable scoped browser runner enables opening automatically for its synthetic property. Keep this setting off for actual hotels while G08 is open. Disabling it after opening prevents new activations and leaves existing accounting active. A manager must do that once per property through Finance. An empty table can be downgraded. Once populated, preserve all journal records. Stop writers, restore the rehearsed backup into isolation and reconcile subsequent commands before cutover. Never revert to legacy writers against a live activated journal.

## Operator sequence

1. Resolve the opening position with Finance. In a rehearsal property with no outstanding legacy debt, open books in the approved base currency. The first day is hotel-local today. Select the other currency for Rate and enter functional units per foreign unit with up to six decimal places. Repeat each business day before foreign transactions. Use zero Amount for controls.
2. Start a float per cashier and currency. Record manual tender references only. Never enter card credentials. Post advances to a reservation before finalisation. Existing Billing owns the accepted charges and invoice. Finalisation and its journal entry commit together after activation. Never infer that an invoice has been paid.
3. Open the reservation through Billing or Finance. Room holds accommodation debt. Guest holds food, beverage and additional charges. Transfer an amount to another window for split responsibility. Apply deposits once and enter each split tender separately. Review the result and journal before retrying a lost response.
4. Managers may issue dated AR against a debtor reference. Collect by original journal number. Refund a payment using its original folio and tender. Returning an unapplied deposit is separate. Refunds reopen debt. Reverse eligible sources in dependency order with a reason. Corrections retain the original record and post in the open period.
5. Clear the reservation for cash expenses and end-of-shift counts. Enter counted cash without an expected-value prompt. A different manager must approve each nonzero variance by source count. Reviewers with reporting rights can reconstruct expectations, so separate cashier and supervisor roles.
6. Reconcile arrivals and departures before closing a completed day. Review outstanding liabilities, currency balances and debtor ageing. Record verified sellable, occupied and sold counts separately for rooms and independently sold beds and allocate net bed revenue in base currency. Counts are operator evidence. Record linked units only once. Run Close in base currency. Confirm only one date advances and prior day reports remain available.

## Accounting and security

Scoped SQL application locks, serializable transactions, version checks and actor-bound request hashes protect writes. A journal row contains balanced signed legs, with debits positive. A unique property invoice key prevents a second final posting. Read the stored business date for reporting and UTC for chronology. Replaying an identical request returns its original ID. Reusing it with changed details must fail. Every access requires a resolved property. Application login permissions must exclude DDL, direct bulk write and trigger disable rights.

Opening float transfers safe funds to drawer. Count returns actual cash to safe and posts the difference. Receivables, deposit liability, accommodation less included tax, food and beverage, other charges, expenses and FX differences have distinct accounts. Existing nightly tax amounts are proportionally discounted. Overnight accruals use accepted in-house nights. The final invoice recognises remaining room charges and taxes after accruals. Agency stays retain Phase 07's zero direct room charge. Late checkout and early settlement can affect revenue timing. Functional balances round to two decimals, with residuals and FX on full clearing shown separately.

## Required evidence before G08

- Race two staff against one remaining advance and against one drawer. Replay unchanged and changed payloads. Confirm different tenants and hotels cannot see or post each other's IDs, even after a stale property switch.
- Crash after posting a night and immediately before close commit. Reopen and retry. Reconcile one close, one posting per eligible stay and no duplicate invoice. Test two simultaneous finalisations, rollback on missing FX and grade denied desk permissions.
- Run Windows, SQL Server and authenticated browser suites. Test manager, finance and cashier roles, foreign partial refunds and reversals, cancelled advances, zero denominators and reports spanning midnight. Capture post-migration controls.
- Obtain B06 approval covering cutover balances, taxation and fiscal numbering, rounding, FX, AR terms and close cutoff. Existing invoice numbers and payment records have no new fiscal certification.
- Resolve remaining scope before live use. Historical opening balances, fully automated inventory denominators, fiscal templates, agency revenue recognition, tax rules beyond accepted accommodation tax, configurable service charges, complimentary approval, postponed deposit transfers, meal entitlements and quote/proforma output need separate verification or implementation. POS clearance belongs to Phase 19. Validate late-stay corrections, currency changes on funded bookings, treasury reconciliation, multi-day FX and high-volume performance. The draft reads property history in memory and needs bounded projections for production.

## Windows verification on an isolated database

Run from the repository root in Developer PowerShell. The browser runner builds its own copy, applies migrations to a synthetic LocalDB database, tests financial replay and removes the temporary database. It does not require a manual database update. The LocalDB integration tests require HOTEL_TEST_SQLSERVER to point at the disposable LocalDB instance as documented for Phase 07.

```powershell
dotnet test tests/HotelManagementSystem.Tests
dotnet run --project tests/FinanceChecks
node tests/browser/run-localdb.mjs --scoped
```

## R08 recovery and adjustment review

The prior Windows baseline passed 111 regression tests, 18 finance checks and the scoped browser run per operator report. Repeat the three commands above on this revision. The expanded finance harness has 36 checks. The nonlegacy property scope fixture creates a dedicated synthetic hotel, injects SQL failures after expense, deposit refund and Close inserts, and retries through fresh request scopes. Two submissions of the same expense must yield one posting and one replay. Verify that drawer variance is zero. This fault injection covers transaction rollback and lost acknowledgements. It does not simulate a SQL Server process crash or a populated nightly accrual failure.

| Control | Rehearsal procedure | Expected evidence |
|---|---|---|
| Opening | Immediately after Open, use Opening once for counted base-currency safe cash | Safe debit and opening equity credit. No historical balances inferred |
| CE-02 / CE-10 | Register the same guest in slot one on both stays. Cancel the booked source through the existing cancellation workflow and book the replacement. Transfer part of its retained deposit as manager | Original history remains, inventory released by cancellation. Two linked same-currency entries net to zero in clearing. Reject excess credit, unrelated guests and other properties |
| CE-11 | Approve an allowance against an outstanding folio with a reason, then reverse the allowance | Debt decreases and returns. No tender or change to the issued invoice |
| CE-12 | Enter a percentage as Amount on the invoiced Guest folio | Food, drinks and other extras form the basis. One active adjustment per invoice. Reverse before replacing. This is a manual non-fiscal rehearsal, not an automatic property tax rule |
| CE-16 | Compare daily operating totals against account legs in base currency | Exclude deposits and tax from revenue. Deduct allowances and show paid-out expenses separately. Difference is not statutory profit |
| AR | Reverse a partial collection and collect the restored amount | Original invoice limit restored exactly once |

Record manager and cashier evidence without guest details. Confirm finance-only users cannot write, including replay after a role change. Normal postings and finalisation select the open period plus related stays, activation and retry records. Reporting and close still read property history. G08 stays open pending remaining evidence above and B06 approval. Keep live activation off.
