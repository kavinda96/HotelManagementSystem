# Reservation engine verification

Changes protect create, edit and billing checkout-date POSTs with SQL Server serializable transactions. The overlap rule is half-open: existing check-in < new check-out and existing check-out > new check-in, for active room assignments. This permits same-day turnover. Availability searches use ISO calendar dates without timezone conversion. The existing room availability flag is not reinterpreted as a maintenance flag.

## Build and parser unit tests

From the repository root using .NET 8 SDK:
```sh
dotnet build RazorPagesMovie.sln
dotnet test tests/HotelManagementSystem.Tests/HotelManagementSystem.Tests.csproj
```

These tests have been authored, not executed by the connector. The parser tests are not a substitute for SQL Server concurrency tests.

## Required staging checks (use a separate database, never production)

1. Create a valid booking for room A from Dec 10 to Dec 12. Attempt another booking for A from Dec 11 to Dec 13: it must fail without creating any reservation or assignment. Book room A from Dec 12 to Dec 13: it must succeed.
2. Submit equal/reversed dates, malformed dates, no rooms, duplicate rooms and nonexistent room IDs: no writes should occur.
3. Open two sessions with the same available room and dates. Submit simultaneously, repeating several times with separate test dates. Exactly one booking should commit; the other must show an availability or concurrency error. Verify database records, including absence of orphan reservation headers.
4. Edit a reservation into a conflicting date range or room: reject and retain original assignments. Edit without changing room/dates: succeed. Verify status, audit and billing fields remain unchanged.
5. Book room A for a later stay, then attempt to extend an earlier reservation into that stay through the billing checkout-date handler: reject without changing either date. A non-overlapping extension should succeed. The checkout-date form is currently commented out in the existing billing view; exercise the handler with an authenticated antiforgery-valid integration test or a staging-only form.
6. Cancel a booking through the existing UI and verify its inactive room assignments no longer block new bookings.
7. Verify searches in create/edit/availability show same-day turnover correctly, and validation messages render with third-party options populated.
8. Verify original booking and billing behavior and all hotel configurations before merging.

## Remaining scope

Review any future write path and ensure it also checks availability inside a serializable transaction. Existing legacy overlaps require a separate data audit. Dashboard/calendar queries and maintenance-room semantics still need review. No database migration or deployment is included. Email credentials removed in the parent branch must be replaced with secure runtime configuration before deployment.
