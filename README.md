# Hotel Management System

ASP.NET Core Razor Pages application for hotel reservations, billing, and restaurant menu management.

## 1. Install the Windows prerequisites

1. Install [Git for Windows](https://git-scm.com/download/win).
2. Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) for your Windows architecture. Install SDK 10.0.405 or a later patch in the 10.0.4xx feature band, as selected by `global.json`.
3. Install [SQL Server Express LocalDB](https://learn.microsoft.com/sql/database-engine/configure-windows/sql-server-express-localdb). If the Express installer prompts for an installation type, use **Download Media**, select **LocalDB**, and run the downloaded `SqlLocalDB.msi`.
4. Open a new PowerShell window so it picks up any installer changes to PATH. An up-to-date Visual Studio 2026 installation with the ASP.NET and web development workload is optional.

## 2. Clone and build

The Phase 04 branch includes the verified Phase 02 app and the Phase 03 architecture docs. From the folder where you want to keep the project, run:

```powershell
git clone --branch codex/phase-04-dotnet-10 https://github.com/kavinda96/HotelManagementSystem.git
Set-Location HotelManagementSystem
dotnet --version
dotnet restore RazorPagesMovie.sln
dotnet build RazorPagesMovie.sln --no-restore
dotnet test tests/HotelManagementSystem.Tests/HotelManagementSystem.Tests.csproj
```

## 3. Create the local SQL Server database

Use a fresh, disposable development database. SQL Server Express users can replace the server name with their local instance, such as `.\SQLEXPRESS`. Check the server and database names before applying migrations.

```powershell
Set-Location RazorPagesMovie
$env:ASPNETCORE_ENVIRONMENT = 'Development'
sqllocaldb info
# Run this only if MSSQLLocalDB is absent from the list:
# sqllocaldb create MSSQLLocalDB
sqllocaldb start MSSQLLocalDB
dotnet user-secrets set 'ConnectionStrings:RazorPagesMovieContext' 'Server=(localdb)\MSSQLLocalDB;Database=HotelManagementDev;Integrated Security=True;MultipleActiveResultSets=True'
dotnet tool restore
dotnet ef database update
dotnet ef migrations list
```

The initial migration now creates the schema for empty databases. If a disposable database previously recorded the old empty migration, choose a new database name. Existing populated databases need a separately reviewed schema baseline before applying these migrations. Keep production connection strings out of this setup.

## 4. Create the first local administrator

From `RazorPagesMovie`, select a new local email and enter a strong, unique password at the prompt. The setup command runs once and exits. It creates an account with the existing `Admin` role only when the database has no administrator. Repeating setup leaves all existing account credentials and privileges intact. Registration still requires authentication.

```powershell
$env:DevelopmentSetup__AdminEmail = Read-Host 'New local admin email'
$secret = Read-Host 'New local admin password' -AsSecureString
$env:DevelopmentSetup__AdminPassword = [System.Net.NetworkCredential]::new('', $secret).Password
# Optional. Enable only for a disposable demo database.
# $env:DevelopmentSetup__SeedDemoData = 'true'
try {
    dotnet run --no-launch-profile -- --DevelopmentSetup:Enabled=true
    if ($LASTEXITCODE -ne 0) { throw 'Development setup failed.' }
} finally {
    Remove-Item Env:DevelopmentSetup__AdminEmail, Env:DevelopmentSetup__AdminPassword, Env:DevelopmentSetup__SeedDemoData -ErrorAction SilentlyContinue
    $secret.Dispose()
}
```

Demo seeding adds missing hotel settings, a room, a menu item, and a synthetic stay when the demo room is available. Rerunning it preserves existing records. SMTP and currency updates are disabled by default in Development. To test integrations, use local user secrets for SMTP settings or `ExchangeRates:ApiKey`, then enable the relevant `EmailSettings:Enabled` or `ExchangeRates:Enabled` setting. See [credential setup](docs/security-setup.md) for SMTP configuration. Rotate any real exchange-rate key previously committed to the repository.

## 5. Start the application

From `RazorPagesMovie`:

```powershell
dotnet dev-certs https --trust
dotnet run --launch-profile https
```

Open the HTTPS address printed by the app, normally https://localhost:7218. Sign in with the local admin account and check that the dashboard and User Management page load.

- If LocalDB is missing, install the LocalDB component of SQL Server Express. If using SQL Server Express as a service, confirm the instance is running and update the user-secret connection string.
- If Identity or hotel tables are missing, check that `dotnet ef database update` ran in Development against the same database used by the application.
- If EF commands are unavailable, rerun `dotnet tool restore` from `RazorPagesMovie`.
- If HTTPS is untrusted, rerun the developer certificate command under the same Windows account used to launch the application.

For booking scenarios and SQL Server checks, see [reservation engine testing](docs/reservation-engine-testing.md).

## 6. Run the optional SQL Server integration test

Use a local, disposable SQL Server or LocalDB instance with permission to create and drop databases. The test creates a uniquely named database, applies migrations, submits overlapping reservations through the create handler, and cleans up its own database.

From the repository root:

```powershell
$env:HOTEL_TEST_SQLSERVER = 'Server=(localdb)\MSSQLLocalDB;Integrated Security=True'
try {
    dotnet test tests/HotelManagementSystem.Tests/HotelManagementSystem.Tests.csproj
} finally {
    Remove-Item Env:HOTEL_TEST_SQLSERVER
}
```

The SQL Server test is skipped when the variable is unset.
