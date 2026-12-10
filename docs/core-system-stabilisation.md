# Phase 2 development summary

## Changes

- Pending bookings can be edited, cancelled or checked in. Check-in requires the hotel's current business date to fall within the assigned stays and the rooms to be physically unoccupied. Only checked-in reservations can be checked out. Only checked-out reservations can be finalized. Active checkout dates can be changed from Billing when all assigned rooms remain free for the requested dates.
- Cancellation invalidates room assignments in the same transaction. Check-in, checkout and finalization use the persisted status to reject repeated submissions. Checkout records the actual checkout date, per-room rates, room-charge line and any discount together. Finalization reads the active ledger.
- Search and write paths use the same active-stay overlap rule. A stay from the 10th to the 12th blocks the nights of the 10th and 11th. The 12th is available for a new stay. Rooms marked unavailable cannot be selected for new bookings. The dashboard reports nightly availability and physical occupancy separately.
- Billing uses server-side catalogue prices and rejects writes to cancelled or finalized bills. Account provisioning and deletion require administrator access. Billing note attribution comes from the signed-in account.
- No migration is required for an existing initialized development database. Existing rows are preserved. A finalized invoice created before this update retains its saved totals.

## Update an existing Windows development checkout

From the repository root in PowerShell:

```powershell
git status --short --branch
git fetch origin
git switch --track origin/codex/core-system-stabilisation
dotnet restore RazorPagesMovie.sln
dotnet build RazorPagesMovie.sln --no-restore
dotnet test tests/HotelManagementSystem.Tests/HotelManagementSystem.Tests.csproj
```

If the local branch already exists, run `git switch codex/core-system-stabilisation` and `git pull --ff-only`. Commit or set aside any local work before switching. Keep the existing LocalDB connection configured in user secrets. For a fresh laptop, install the prerequisites in the repository [Windows setup guide](../README.md), clone using `git clone --branch codex/core-system-stabilisation https://github.com/kavinda96/HotelManagementSystem.git`, and continue from the guide’s LocalDB setup section.

Start the existing database and application:

```powershell
sqllocaldb start MSSQLLocalDB
Set-Location RazorPagesMovie
dotnet run --launch-profile https
```

Open the printed HTTPS address, normally `https://localhost:7218`, and sign in with the existing administrator. In a disposable development database, try a multi-room booking that starts today, an overlapping booking, one beginning on the checkout date, cancellation of a pending booking, checkout before check-in, a conflicting extension and repeated checkout. Check reservation rows, dashboard, calendar and bill lines after each action. For permissions, try provisioning a staff account as the admin, then sign in as that staff member and verify that User Management and staff provisioning are unavailable.

## Run the SQL Server regression tests locally

Run from the repository root in PowerShell. Use your LocalDB instance or another disposable SQL Server instance. The tests replace the database name with unique temporary names, apply migrations, and drop only the databases they create.

```powershell
sqllocaldb start MSSQLLocalDB
$env:HOTEL_TEST_SQLSERVER = 'Server=(localdb)\MSSQLLocalDB;Integrated Security=True'
try {
    dotnet test tests/HotelManagementSystem.Tests/HotelManagementSystem.Tests.csproj --logger 'console;verbosity=normal'
    if ($LASTEXITCODE -ne 0) { throw 'Hotel Management System tests failed.' }
} finally {
    Remove-Item Env:HOTEL_TEST_SQLSERVER -ErrorAction SilentlyContinue
}
```

The suite covers date parsing, overlap and same-day turnover, invalid state transitions, competing creates, cancellation, a conflicting extension, concurrent checkout posting, dashboard counts and final totals. The SQL Server tests are skipped when the local connection variable is absent.

## Cloud verification

- `dotnet build RazorPagesMovie.sln --no-restore` passed with 82 warnings and zero errors.
- `dotnet test tests/HotelManagementSystem.Tests/HotelManagementSystem.Tests.csproj` passed 31 tests. Two SQL Server tests were skipped because the Microsoft registry's image blob host is blocked by the cloud network policy.
- `dotnet ef migrations has-pending-model-changes --no-build` reported no pending changes from the application directory.

- Anonymous requests to beverage creation, staff registration, User Management and Billing redirected to Identity login in a local HTTP smoke test. Signed-in authorization still needs a LocalDB check.

See the [technical audit](core-system-audit.md) for priorities and remaining work.

## Browser smoke suite

The [Playwright instructions](../tests/browser/README.md) describe the isolated Windows runner and where to find failure screenshots. The anonymous access smoke test passed in Cloud Chromium. The four signed-in browser scenarios still need a Windows LocalDB run. The Cloud environment has no connection to the Windows laptop and its SQL Server image download remains blocked.
