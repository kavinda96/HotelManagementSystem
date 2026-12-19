# Phase 08 · Financial engine review

The operator accepted Phase 07 for development progression. This branch starts from 5a3f24b. R08A and R08B remain under review. G08 is open. Do not enable for live hotel accounting. No automatic historical import occurs.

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

The migration does not open books. Finance__AllowOpening defaults to false. Only the disposable scoped browser runner enables opening automatically for its synthetic property. Keep this setting off for actual hotels while G08 is open. Disabling it prevents opening and resuming. It leaves active hotels running. A manager opens the books once per property through Finance. An empty table can be downgraded. Once populated, preserve all journal records. Stop writers, restore the rehearsed backup into isolation and reconcile subsequent commands before cutover. Never revert to legacy writers against a live activated journal.

## Optional accounting per hotel

- **Off by default.** Continue adding charges, finalizing invoices and printing in Billing. No accounting setup or daily FX rate is needed. Finance payments, deposits, reports and close belong to the add-on. The Finance link remains available to authorized staff.
- **Open.** Only in the approved disposable rehearsal, a manager verifies the hotel, business date, currency and opening balances. Opening starts the journal for this hotel. Existing opened hotels stay active. Active invoice posting remains atomic. A missing rate or an inconsistent balance can block finalization until corrected.
- **Pause.** Close days with activity and clear every folio, deposit and receivable first. Check treasury against external statements. In Finance expand Pause accounting, enter the reconciliation reference and confirm. Keep journal history read-only. Verify a fresh checkout works and produces no journal invoice.
- **Resume.** Compare external payments, cash and invoices against the last close. Resolve differences before continuing. Resume only when the carried balances are still correct. The reference documents manager review, it does not verify statements. Resume starts on the current hotel date, preserves the currency and excludes invoices finalized during the gap. Reports spanning a pause are incomplete. Do not import an opening balance a second time.
- **Concurrency and rollback.** Open, Pause and Resume are immutable zero-value journal entries. A hotel-specific shared lock keeps the mode stable through finalization. Inactive checkout still reads the mode from SQL and requires the journal schema. Test simultaneous checkout and mode changes on disposable SQL Server. Never roll back to code unaware of Pause while paused entries exist. Keep production opening disabled.

## Operator sequence

1. Resolve the opening position with Finance. Open the synthetic property in the rehearsal currency and enter any verified opening balances before trading. The first day is hotel-local today. Select the other currency for Rate and enter functional units per foreign unit with up to six decimal places. Repeat each business day before foreign transactions. Use zero Amount for controls.
2. Start a float per cashier and currency. Record manual tender references only. Never enter card credentials. Post advances to a reservation before finalisation. Existing Billing owns the accepted charges and invoice. Finalisation and its journal entry commit together after activation. Never infer that an invoice has been paid.
3. Open the reservation through Billing or Finance. Room holds accommodation debt. Guest holds food, beverage and additional charges. Transfer an amount to another window for split responsibility. Apply deposits once and enter each split tender separately. Review the result and journal before retrying a lost response.
4. Managers may issue dated AR against a debtor reference. Collect by original journal number. Refund a payment using its original folio and tender. Returning an unapplied deposit is separate. Refunds reopen debt. Reverse eligible sources in dependency order with a reason. Corrections retain the original record and post in the open period.
5. Clear the reservation for cash expenses and end-of-shift counts. Enter counted cash without an expected-value prompt. A different manager must approve each nonzero variance by source count. Reviewers with reporting rights can reconstruct expectations, so separate cashier and supervisor roles.
6. Reconcile arrivals and departures before closing a completed day. Review outstanding liabilities, currency balances and debtor ageing. Run Close in base currency and review the calculated room and bed counts against the inventory register. Confirm only one date advances and prior day reports remain available.

## Accounting and security

Scoped SQL application locks, serializable transactions, version checks and actor-bound request hashes protect writes. A journal row contains balanced signed legs, with debits positive. A unique property invoice key prevents a second final posting. Read the stored business date for reporting and UTC for chronology. Replaying an identical request returns its original ID. Reusing it with changed details must fail. Every access requires a resolved property. Application login permissions must exclude DDL, direct bulk write and trigger disable rights.

Opening float transfers safe funds to drawer. Count returns actual cash to safe and posts the difference. Receivables, deposit liability, accommodation less included tax, food and beverage, other charges, expenses and FX differences have distinct accounts. Existing nightly tax amounts are proportionally discounted. Overnight accruals use accepted in-house nights. The final invoice recognises remaining room charges and taxes after accruals. Agency stays retain Phase 07's zero direct room charge. Late checkout and early settlement can affect revenue timing. Functional balances round to two decimals, with residuals and FX on full clearing shown separately.

## Required evidence before G08

- Race two staff against one remaining advance and against one drawer. Replay unchanged and changed payloads. Confirm different tenants and hotels cannot see or post each other's IDs, even after a stale property switch.
- Crash after posting a night and immediately before close commit. Reopen and retry. Reconcile one close, one posting per eligible stay and no duplicate invoice. Test two simultaneous finalisations, rollback on missing FX and grade denied desk permissions.
- Run Windows, SQL Server and authenticated browser suites. Test manager, finance and cashier roles, foreign partial refunds and reversals, cancelled advances, zero denominators and reports spanning midnight. Capture post-migration controls.
- Obtain B06 approval covering cutover balances, taxation and fiscal numbering, rounding, FX, AR terms and close cutoff. Existing invoice numbers and payment records have no new fiscal certification.
- Resolve remaining scope before live use. Approved cutover balances, signed denominator rules, fiscal templates, agency revenue recognition, tax rules beyond accepted accommodation tax, configurable service charges, complimentary approval, postponed deposit transfers, meal entitlements and quote/proforma output need separate verification or implementation. POS clearance belongs to Phase 19. Validate late-stay corrections, currency changes on funded bookings, treasury reconciliation, multi-day FX and high-volume performance. Measure SQL query plans and aggregate costs on representative property data before production.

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

Record manager and cashier evidence without guest details. Confirm finance-only users cannot write, including replay after a role change. Normal postings and finalisation select the open period plus related stays, activation and retry records. Reports select the requested day, active period and selected reservation. AR and treasury sums run on SQL Server. Close selects the active period and the accepted snapshots for occupied stays. G08 stays open pending remaining evidence above and B06 approval. Keep live activation off.

## R08A and R08B engineering verification

Production accounting is disabled. The startup guard rejects Finance__AllowOpening=true outside the approved scoped Development LocalDB test configuration with a HotelPhase05Tenancy_ catalogue. HotelBlueSkyDev is excluded. Keep the switch off on every actual property. This change adds no migration. Continue to use the disposable browser harness for rehearsal.

### Cutover rehearsal

Use a reconciled, independently approved source trial balance. Choose Import opening trial balance once immediately after Open. Enter the sum of debits as Amount, select the functional currency and record the external reconciliation reference. Submit up to 250 unique reservation/account lines. Use a decimal point and no thousands separators. Example with an independent debit control of 150 and a synthetic finalized reservation 42:

```text
-,Safe,100
42,Guest,50
42,Deposit,-20
-,Opening equity,-130
```

The importer checks ownership, currency, active status and invoice ceilings before committing the batch and balancing each reservation through Opening clearing. Verify zero net clearing, compare all opening accounts with the source and keep the batch reference. Split company debt into dated AR through InvoiceAR. Historical sales and taxes are not recognized again. Do not net foreign balances into this functional-currency exercise without approved conversion rules. Use a fresh disposable database to repeat the rehearsal.

### Reconciliation and close

* Reconcile each tender using cumulative ledger balances in the tender currency. Cash compares with the safe after drawer counts. Bank and Card compare with their individual clearing accounts. Observations never generate balancing entries. A mismatch or stale amount on the latest submitted reconciliation blocks close. Mandatory tender coverage is a policy decision.
* Accepted tax and discount inputs, prior accruals and the incremental posted tax are retained with new room journals. Existing invoices keep their original numbers. These are accounting records without fiscal certification.
* The close uses the hotel's business date and excludes the departure date, blocked inventory and retired units. A whole-room sale removes that room's beds. An unused dual-use room contributes to the bed pool only. Bundled rooms count by physical component. Occupancy includes complimentary usage. Sold counts include agency nights and positive direct rates below 100% discount. Adjustments without a corresponding sold night remain separate. These conventions need B06 review.
* Verify room plus bed revenue plus both adjustments against the functional Accommodation credit. Inspect the frozen close record for previous days. Late audit uses the inventory configuration available at close. Review backdated maintenance changes independently.
* The recovery fixture injects an exception after writing Close with an accrued night in the transaction. Check rollback, replay, a stale safe balance, missing FX, simultaneous finalization, a foreign card payment and partial refund. Use the scoped browser test for the opening import and safe reconciliation.
* The calculation benchmark processes 365 sets of 500 rooms. Record SQL Server latency, memory and plans separately for report, finalization and close on a representative isolated copy. The calculation benchmark provides no SQL latency guarantee.

The accountant owns B06. Tax jurisdiction, fiscal sequence, numbering certification, timing of agency revenue, FX source, rounding, ageing and cutoff remain unapproved. G08 requires Windows evidence on this revision, process-stop recovery evidence, a reconciled cutover and policy approval. No automatic promotion or merge.

On a configured Windows development machine run `node tests/browser/verify-finance.mjs` at the repository root for the three verification steps in sequence. The runner forces LocalDB for the regression child, stops on skipped regression tests and prints the temporary TRX path. No package installation, policy changes or real hotel migrations are performed.
