using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using Xunit;

namespace HotelManagementSystem.Tests;

public sealed class PropertyOwnershipRehearsalTests
{
    [Fact]
    public void InvalidAllowlistFailsBeforeOpeningLocalDb()
    {
        foreach (string[] ids in new string[][] { [], [" "], [" user"], ["user", "USER"] })
        {
            Assert.Throws<ArgumentException>(() => { _ = LocalDbAudit.RehearseAsync("Synthetic", ids); });
        }
    }

    [Fact]
    public void JournalMigrationQuotesReservedColumnAndPreservesPostedEntries()
    {
        var options = new DbContextOptionsBuilder<RazorPagesMovieContext>()
            .UseSqlServer(@"Server=(localdb)\MSSQLLocalDB;Database=FinanceScriptOnly;Integrated Security=True").Options;
        using var db = new RazorPagesMovieContext(options);
        var migrator = db.GetService<IMigrator>();
        const string from = "20261217090000_ShortHolds";
        const string to = "20261218090000_FinancialJournal";
        var script = migrator.GenerateScript(from, to);
        Assert.Contains("[Statistics] nvarchar(max)", script);
        Assert.Contains("CHECK([Statistics] IS NULL OR ISJSON([Statistics])=1)", script);
        Assert.Contains("CREATE TRIGGER dbo.FinanceImmutable", script);
        Assert.Contains("IF EXISTS(SELECT 1 FROM dbo.FinancialJournal) THROW", migrator.GenerateScript(to, from));
    }

    [Fact]
    public void PropertyLinkScriptValidatesExistingRowsAfterOwnership()
    {
        var options = new DbContextOptionsBuilder<RazorPagesMovieContext>()
            .UseSqlServer(@"Server=(localdb)\MSSQLLocalDB;Database=HotelPhase05Tenancy_Script;Integrated Security=True").Options;
        using var database = new RazorPagesMovieContext(options);
        var script = database.GetService<IMigrator>().GenerateScript(
            "20261211084606_AddPropertyOwnership", "20261213010000_EnforcePropertyLinks");
        foreach (var name in new[] { "FK_Assignment_PropertyRoom", "FK_Assignment_PropertyStay",
                     "FK_Note_PropertyStay", "FK_Ledger_PropertyStay", "FK_Stay_PropertyHandler" })
            Assert.Contains($"WITH CHECK ADD CONSTRAINT {name}", script);
        Assert.DoesNotContain("DROP TABLE", script);
    }

    [Phase05LocalDbFact]
    public async Task AdditiveMigrationPreservesLegacyDataAndRehearsesScopedOwnership()
    {
        var connection = new SqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable(LocalSqlServerFactAttribute.ConnectionVariable))
        {
            InitialCatalog = $"HotelPhase05Tenancy_{Guid.NewGuid():N}"
        };
        var options = new DbContextOptionsBuilder<RazorPagesMovieContext>()
            .UseSqlServer(connection.ConnectionString).Options;
        await using var database = new RazorPagesMovieContext(options);

        try
        {
            await database.GetService<IMigrator>().MigrateAsync("20241029101952_InitialCreate");
            await SeedLegacyDatabaseAsync(database);
            var copied = await LocalDbAudit.RehearseAsync(connection.InitialCatalog);
            Assert.True(copied.Completed);
            Assert.True(copied.RecoveryVerified);
            Assert.All(copied.Audit.Values, found => Assert.Equal(0L, found));
            Assert.NotNull(copied.ScopedRows);
            Assert.Equal(5, copied.VerifiedPropertyLinks);
            Assert.Equal(10, copied.RequiredScopeTables);
            Assert.Equal(2, copied.VerifiedUniqueKeys);
            Assert.Equal(0, copied.VerifiedMemberships);
            Assert.Equal(10, copied.ScopedRows.Count);
            Assert.Equal(5L, copied.ScopedRows.Values.Sum());
            Assert.Equal(1L, copied.ScopedRows["Rooms"]);
            Assert.Equal(1L, copied.ScopedRows["Room assignments"]);
            Assert.Equal(1L, copied.ScopedRows["Reservation notes"]);
            Assert.Equal(1L, copied.ScopedRows["Reservations"]);
            Assert.Equal(1L, copied.ScopedRows["Billing lines"]);
            var provisioned = await LocalDbAudit.RehearseAsync(connection.InitialCatalog, ["legacy-audit-member"]);
            Assert.True(provisioned.Completed);
            Assert.Equal(1, provisioned.VerifiedMemberships);
            Assert.Equal(10, provisioned.RequiredScopeTables);
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                LocalDbAudit.RehearseAsync(connection.InitialCatalog, ["legacy-audit-member", "unknown-account"]));
            Assert.Contains("exact ID", error.Message);
            Assert.DoesNotContain("unknown-account", error.Message);
            Assert.Equal(["20241029101952_InitialCreate"], await database.Database.GetAppliedMigrationsAsync());

            await database.GetService<IMigrator>().MigrateAsync("20261211084606_AddPropertyOwnership");

            Assert.Null(await database.Reservations.Select(row => EF.Property<Guid?>(row, "HotelId")).SingleAsync());
            Assert.Equal(100m, await database.Reservations.Select(row => row.TotalFinalAmount).SingleAsync());
            Assert.Equal(100m, await database.BillingTransactions.Select(row => row.ItemPrice).SingleAsync());

            var tenant = new Tenant { Code = "development", Name = "Development Tenant" };
            database.Add(tenant);
            await database.SaveChangesAsync();
            var primary = new Hotel
            {
                TenantId = tenant.Id, Code = "development", Name = "Development Property",
                TimeZoneId = "Asia/Colombo"
            };
            var secondary = new Hotel
            {
                TenantId = tenant.Id, Code = "synthetic", Name = "Synthetic Property",
                TimeZoneId = "Australia/Sydney"
            };
            database.AddRange(primary, secondary);
            await database.SaveChangesAsync();

            Assert.Equal(5, await BackfillAsync(database, primary));
            Assert.Equal(0, await BackfillAsync(database, primary));
            Assert.Equal(primary.Id, await database.Room.Select(row => EF.Property<Guid?>(row, "HotelId")).SingleAsync());
            Assert.Equal(primary.Id, await database.RoomReservationcs.Select(row => EF.Property<Guid?>(row, "HotelId")).SingleAsync());
            Assert.Equal(primary.Id, await database.ReservationNotes.Select(row => EF.Property<Guid?>(row, "HotelId")).SingleAsync());
            Assert.Equal(primary.Id, await database.BillingTransactions.Select(row => EF.Property<Guid?>(row, "HotelId")).SingleAsync());
            Assert.Equal(100m, await database.BillingTransactions.Select(row => row.ItemPrice).SingleAsync());
            Assert.Equal(100m, await database.Reservations.Select(row => row.TotalFinalAmount).SingleAsync());

            await database.Database.MigrateAsync();

            const string member = "legacy-audit-member";
            database.Add(new HotelMembership { UserId = member, TenantId = tenant.Id, HotelId = primary.Id, IsActive = true });
            var otherStay = new Reservations
            {
                CustomerName = "Synthetic second property guest", NIN = "SYNTHETIC",
                Address = "Example", Country = "Example", Mobile = "+1 202-555-0100", GuestCount = 1,
                CheckInDate = new DateTime(2035, 5, 10), ExpectedCheckOutDate = new DateTime(2035, 5, 11)
            };
            database.Add(otherStay);
            database.Entry(otherStay).Property("TenantId").CurrentValue = tenant.Id;
            database.Entry(otherStay).Property("HotelId").CurrentValue = secondary.Id;
            await database.SaveChangesAsync();

            var otherRoom = new Room { RoomNo = "SECOND", BedsCount = 1, IsAvailable = 1 };
            var agency = new ThirdPartyHandlers
            {
                CompanyName = "Synthetic agency", Address = "Example", ContactNo = "555-0100", Email = "agency@example.test"
            };
            database.AddRange(otherRoom, agency);
            foreach (object row in new object[] { otherRoom, agency })
            {
                database.Entry(row).Property("TenantId").CurrentValue = tenant.Id;
                database.Entry(row).Property("HotelId").CurrentValue = secondary.Id;
            }
            await database.SaveChangesAsync();

            async Task RejectAsync(string constraint, FormattableString sql)
            {
                var error = await Assert.ThrowsAsync<SqlException>(() => database.Database.ExecuteSqlInterpolatedAsync(sql));
                Assert.Equal(547, error.Number);
                Assert.Contains(constraint, error.Message);
            }

            await RejectAsync("FK_Assignment_PropertyRoom", $"UPDATE dbo.RoomReservationcs SET RoomId = {otherRoom.Id}");
            await RejectAsync("FK_Assignment_PropertyStay", $"UPDATE dbo.RoomReservationcs SET ResevationId = {otherStay.Id}");
            await RejectAsync("FK_Note_PropertyStay", $"UPDATE dbo.ReservationNotes SET ReservationId = {otherStay.Id}");
            await RejectAsync("FK_Ledger_PropertyStay", $"UPDATE dbo.BillingTransactions SET InvoiceNo = {otherStay.Id}");
            await RejectAsync("FK_Stay_PropertyHandler",
                $"UPDATE dbo.Reservations SET ThirdPartyHandlerId = {agency.Id} WHERE Id <> {otherStay.Id}");
            await RejectAsync("FK_Note_PropertyStay",
                $"UPDATE dbo.ReservationNotes SET TenantId = NULL, HotelId = NULL");
            await RejectAsync("FK_Assignment_PropertyRoom", $"UPDATE dbo.Room SET HotelId = {secondary.Id} WHERE Id <> {otherRoom.Id}");
            await RejectAsync("FK_Ledger_PropertyStay",
                $"INSERT dbo.BillingTransactions (TenantId, HotelId, InvoiceNo, ItemPrice, ItemQty, tranStatus) VALUES ({tenant.Id}, {primary.Id}, {otherStay.Id}, 10, 1, 1)");
            Assert.Equal(1, await database.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE dbo.Reservations SET ThirdPartyHandlerId = {agency.Id} WHERE Id = {otherStay.Id}"));
            Assert.Equal(100m, await database.BillingTransactions.Select(row => row.ItemPrice).SingleAsync());

            IQueryable<Reservations> VisibleTo(Guid requestingTenant, Guid requestingHotel) =>
                from stay in database.Reservations
                join membership in database.Set<HotelMembership>()
                on new { TenantId = EF.Property<Guid?>(stay, "TenantId"), HotelId = EF.Property<Guid?>(stay, "HotelId") }
                equals new { TenantId = (Guid?)membership.TenantId, HotelId = (Guid?)membership.HotelId }
                where membership.UserId == member && membership.IsActive &&
                      membership.TenantId == requestingTenant && membership.HotelId == requestingHotel
                select stay;

            Assert.Equal("Synthetic legacy guest", await VisibleTo(tenant.Id, primary.Id).Select(row => row.CustomerName).SingleAsync());
            Assert.Empty(await VisibleTo(tenant.Id, secondary.Id).ToListAsync());

            var unrelatedTenant = new Tenant { Code = "other", Name = "Unrelated Synthetic Tenant" };
            database.Add(unrelatedTenant);
            await database.SaveChangesAsync();
            Assert.Empty(await VisibleTo(unrelatedTenant.Id, primary.Id).ToListAsync());

            var wrongScope = await Assert.ThrowsAsync<SqlException>(() => database.Reservations
                .Where(row => row.Id == otherStay.Id)
                .ExecuteUpdateAsync(update => update
                    .SetProperty(row => EF.Property<Guid?>(row, "TenantId"), unrelatedTenant.Id)));
            Assert.Equal(547, wrongScope.Number);

            database.Add(new HotelMembership
            {
                UserId = member, TenantId = unrelatedTenant.Id, HotelId = primary.Id, IsActive = true
            });
            var mismatch = await Assert.ThrowsAsync<DbUpdateException>(() => database.SaveChangesAsync());
            Assert.Equal(547, Assert.IsType<SqlException>(mismatch.InnerException).Number);
        }
        finally
        {
            await database.Database.EnsureDeletedAsync();
        }
    }

    // This rehearsal fixture creates a uniquely named LocalDB database before calling this method.
    // Legacy rows can only be stamped after the approved scope exists and within one transaction.
    private static async Task<int> BackfillAsync(RazorPagesMovieContext database, Hotel target)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        async Task<int> StampAsync<TEntity>() where TEntity : class =>
            await database.Set<TEntity>()
                .Where(row => EF.Property<Guid?>(row, "TenantId") == null && EF.Property<Guid?>(row, "HotelId") == null)
                .ExecuteUpdateAsync(update => update
                    .SetProperty(row => EF.Property<Guid?>(row, "TenantId"), target.TenantId)
                    .SetProperty(row => EF.Property<Guid?>(row, "HotelId"), target.Id));

        var count = await StampAsync<Room>() + await StampAsync<Reservations>() + await StampAsync<RoomReservationcs>() +
            await StampAsync<ReservationNotes>() + await StampAsync<Bill>() + await StampAsync<SysPara>() +
            await StampAsync<ExchangeRate>() + await StampAsync<Food>() + await StampAsync<Beverage>() +
            await StampAsync<ThirdPartyHandlers>();
        await transaction.CommitAsync();
        return count;
    }

    [Phase05LocalDbFact]
    public async Task BlueSkyPreservesLoginAndLegacySourceAndRejectsRepeatCutover()
    {
        var id = Guid.NewGuid();
        var folder = Directory.CreateTempSubdirectory("blue-sky-fixture-");
        RazorPagesMovieContext Context(string name)
        {
            var connection = new SqlConnectionStringBuilder
            {
                InitialCatalog = name, DataSource = @"(localdb)\MSSQLLocalDB", IntegratedSecurity = true,
                TrustServerCertificate = true, Pooling = false
            };
            return new RazorPagesMovieContext(new DbContextOptionsBuilder<RazorPagesMovieContext>()
                .UseSqlServer(connection.ConnectionString).Options);
        }
        await using var source = Context($"HotelPhase05Tenancy_{id:N}");
        await using var destination = Context($"HotelPhase05BlueSky_{id:N}");
        try
        {
            await source.GetService<IMigrator>().MigrateAsync("20241029101952_InitialCreate");
            await SeedLegacyDatabaseAsync(source);
            var hasher = new Microsoft.AspNetCore.Identity.PasswordHasher<ApplicationUser>();
            var account = await source.Users.SingleAsync();
            var password = Guid.NewGuid().ToString("N");
            account.PasswordHash = hasher.HashPassword(account, password);
            await source.SaveChangesAsync();
            await source.Database.ExecuteSqlRawAsync("""
                INSERT dbo.AspNetRoles (Id, Name, NormalizedName) VALUES ('role', 'Admin', 'ADMIN');
                INSERT dbo.AspNetUserRoles (UserId, RoleId) VALUES ('legacy-audit-member', 'role');
                INSERT dbo.SysPara ([Key], [Value], createdDate) VALUES ('HOTELNAME', 'Demo Hotel', GETUTCDATE());
                """);

            var report = await LocalDbAudit.PrepareFixtureAsync(id, folder.FullName);
            Assert.True(report.RecoveryVerified);
            Assert.True(File.Exists(report.Backup));
            Assert.Equal(6L, report.OperationalRows);
            Assert.Equal(1, report.VerifiedMemberships);
            Assert.Equal("Demo Hotel", await source.Database.SqlQueryRaw<string>(
                "SELECT [Value] FROM dbo.SysPara").SingleAsync());
            Assert.Equal(["20241029101952_InitialCreate"], await source.Database.GetAppliedMigrationsAsync());
            Assert.Equal("Hotel Blue Sky", (await destination.SysPara.SingleAsync()).Value);
            var hotel = await destination.Set<Hotel>().SingleAsync();
            Assert.Equal("Hotel Blue Sky", hotel.Name);
            Assert.Equal("Asia/Colombo", hotel.TimeZoneId);
            var login = await destination.Users.SingleAsync();
            Assert.Equal(account.Id, login.Id);
            Assert.Equal(Microsoft.AspNetCore.Identity.PasswordVerificationResult.Success,
                hasher.VerifyHashedPassword(login, login.PasswordHash!, password));
            Assert.Equal(hotel.Id.ToString("D"), (await destination.UserClaims.SingleAsync()).ClaimValue);
            Assert.Equal(100m, (await destination.Reservations.SingleAsync()).TotalFinalAmount);
            await Assert.ThrowsAsync<InvalidOperationException>(() => LocalDbAudit.PrepareFixtureAsync(id, folder.FullName));
            Assert.Equal(1, await destination.Set<Hotel>().CountAsync());
        }
        finally
        {
            await destination.Database.EnsureDeletedAsync();
            await source.Database.EnsureDeletedAsync();
            folder.Delete(recursive: true);
        }
    }

    [Phase05LocalDbFact]
    public async Task CatalogueUpgradePreservesBothStartingPoints()
    {
        var connection = new SqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable(LocalSqlServerFactAttribute.ConnectionVariable))
            { InitialCatalog = $"HotelPhase05Tenancy_{Guid.NewGuid():N}" };
        await using var db = new RazorPagesMovieContext(new DbContextOptionsBuilder<RazorPagesMovieContext>()
            .UseSqlServer(connection.ConnectionString).Options);
        try
        {
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync("20241029101952_InitialCreate");
            await SeedLegacyDatabaseAsync(db);
            await migrator.MigrateAsync("20261213010000_EnforcePropertyLinks");
            Assert.Contains("independent restore", await LocalDbAudit.CatalogueRehearsal(connection.InitialCatalog));
            await migrator.MigrateAsync("20261213091722_CommercialInventory");
            var room = await db.Room.SingleAsync();
            db.Holds.Add(new InventoryHold { RoomId = room.Id, Token = Guid.NewGuid(), Actor = "fixture",
                Start = DateTime.Today, End = DateTime.Today.AddDays(1), ExpiresUtc = DateTime.UtcNow.AddMinutes(10) });
            db.Seasons.Add(new Season { RoomId = room.Id, Start = DateTime.Today, End = DateTime.Today.AddDays(1),
                USD = 100, LKR = 30000, IncludedTaxPercent = 10 });
            db.Revisions.Add(new StayRevision { ReservationId = (await db.Reservations.SingleAsync()).Id,
                RecordedUtc = DateTime.UtcNow, Actor = "fixture", Action = "Create", Snapshot = "{\"gross\":100}" });
            await db.SaveChangesAsync();
            Assert.Contains("independent restore", await LocalDbAudit.CatalogueRehearsal(connection.InitialCatalog));
            await migrator.MigrateAsync("20261214045638_AccommodationCatalogue");
            Assert.Contains("independent restore", await LocalDbAudit.CatalogueRehearsal(connection.InitialCatalog));
            await migrator.MigrateAsync("20261214054354_LinkedInventory");
            Assert.Contains("independent restore", await LocalDbAudit.CatalogueRehearsal(connection.InitialCatalog));
            await migrator.MigrateAsync("20261214064034_RatePlans");
            room.RoomType = "Audit";
            db.Room.Add(new Room { RoomNo = "DEV-102", RoomType = "Audit", PriceUSD = 140, Price = 40000,
                BedsCount = 1, IsAvailable = 1 });
            await db.SaveChangesAsync();
            await using (var audit = new SqlConnection(connection.ConnectionString))
            {
                await audit.OpenAsync();
                var path = Path.Combine(AppContext.BaseDirectory,"../../../../../scripts/database/07c-preview.sql");
                await using var command = new SqlCommand(await File.ReadAllTextAsync(path),audit);
                await using var result = await command.ExecuteReaderAsync();
                Assert.True(await result.ReadAsync());
                Assert.Equal(1,(int)result["HasConflict"]);
                while (await result.NextResultAsync()) { while (await result.ReadAsync()) { } }
            }
            Assert.Contains("independent restore", await LocalDbAudit.CatalogueRehearsal(connection.InitialCatalog));
            await migrator.MigrateAsync("20261214081500_TypePricing");
            var preview = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory,
                "../../../../../scripts/database/07d1-preview.sql"));
            await db.Database.ExecuteSqlRawAsync(preview);
            Assert.Contains("independent restore", await LocalDbAudit.CatalogueRehearsal(connection.InitialCatalog));
            await migrator.MigrateAsync("20261215090000_ReservationFoundation");
            Assert.Contains("independent restore", await LocalDbAudit.CatalogueRehearsal(connection.InitialCatalog));
            await migrator.MigrateAsync("20261215120000_CommercialDesk");
            Assert.Contains("independent restore", await LocalDbAudit.CatalogueRehearsal(connection.InitialCatalog));
            Assert.Equal(new[]{"20261216090000_PropertyOperations","20261216120000_BedCare","20261216160000_TentativeStays","20261217090000_ShortHolds","20261218090000_FinancialJournal","20261220090000_StaffControl","20261221090000_StayReceipts","20261222090000_SourcePricing","20261223090000_AdvanceAssignments","20261224090000_OperationalStorage","20261225090000_DirectRequests","20261226090000_HotelWebsites","20261227090000_ExpenseEvents","20261228090000_StockLedger"},
                (await db.Database.GetPendingMigrationsAsync()).ToArray());
            await migrator.MigrateAsync("20261216090000_PropertyOperations");
            Assert.Equal(new[]{"20261216120000_BedCare","20261216160000_TentativeStays","20261217090000_ShortHolds","20261218090000_FinancialJournal","20261220090000_StaffControl","20261221090000_StayReceipts","20261222090000_SourcePricing","20261223090000_AdvanceAssignments","20261224090000_OperationalStorage","20261225090000_DirectRequests","20261226090000_HotelWebsites","20261227090000_ExpenseEvents","20261228090000_StockLedger"},
                (await db.Database.GetPendingMigrationsAsync()).ToArray());
            await migrator.MigrateAsync("20261216120000_BedCare");
            Assert.Contains("independent restore",await LocalDbAudit.CatalogueRehearsal(connection.InitialCatalog));
            Assert.Equal(new[]{"20261216160000_TentativeStays","20261217090000_ShortHolds","20261218090000_FinancialJournal","20261220090000_StaffControl","20261221090000_StayReceipts","20261222090000_SourcePricing","20261223090000_AdvanceAssignments","20261224090000_OperationalStorage","20261225090000_DirectRequests","20261226090000_HotelWebsites","20261227090000_ExpenseEvents","20261228090000_StockLedger"},
                (await db.Database.GetPendingMigrationsAsync()).ToArray());
            await migrator.MigrateAsync("20261216160000_TentativeStays");
            Assert.Contains("independent restore",await LocalDbAudit.CatalogueRehearsal(connection.InitialCatalog));
            Assert.Equal(new[]{"20261217090000_ShortHolds","20261218090000_FinancialJournal","20261220090000_StaffControl","20261221090000_StayReceipts","20261222090000_SourcePricing","20261223090000_AdvanceAssignments","20261224090000_OperationalStorage","20261225090000_DirectRequests","20261226090000_HotelWebsites","20261227090000_ExpenseEvents","20261228090000_StockLedger"},await db.Database.GetPendingMigrationsAsync());
            await db.GetService<IMigrator>().MigrateAsync("20261217090000_ShortHolds");
            Assert.Equal(new[]{"20261218090000_FinancialJournal","20261220090000_StaffControl","20261221090000_StayReceipts","20261222090000_SourcePricing","20261223090000_AdvanceAssignments","20261224090000_OperationalStorage","20261225090000_DirectRequests","20261226090000_HotelWebsites","20261227090000_ExpenseEvents","20261228090000_StockLedger"},await db.Database.GetPendingMigrationsAsync());
            await migrator.MigrateAsync("20261223090000_AdvanceAssignments");
            var organization=new Tenant {Code="migration",Name="Synthetic"};
            db.Add(organization);
            await db.SaveChangesAsync();
            var property=new Hotel {TenantId=organization.Id,Code="migration",Name="Fixture",TimeZoneId="UTC"};
            db.Add(property);
            await db.SaveChangesAsync();
            var oldDocument="""{"Epoch":7,"Mail":{"Host":"fixture.invalid","Password":"protected-test"},"Terms":{"Cancellation":25}}""";
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT dbo.StaffControl(TenantId,HotelId,Revision,Document) VALUES({organization.Id},{property.Id},3,{oldDocument})");
            await db.Database.MigrateAsync();
            Assert.Equal(1,await db.Database.SqlQuery<int>($"""
                SELECT COUNT(*) AS [Value] FROM dbo.StaffControl s
                JOIN dbo.HotelEmailSettings m ON s.HotelId=m.HotelId AND s.TenantId=m.TenantId
                JOIN dbo.CancellationPolicies c ON s.HotelId=c.HotelId AND s.TenantId=c.TenantId
                WHERE s.HotelId={property.Id} AND s.Revision=3 AND JSON_VALUE(s.Document,'$.Epoch')='7'
                AND JSON_QUERY(s.Document,'$.Terms') IS NULL AND JSON_QUERY(s.Document,'$.Mail') IS NULL
                AND JSON_VALUE(m.Document,'$.Password')='protected-test' AND JSON_VALUE(c.Document,'$.Cancellation')='25'
                """).SingleAsync());
            await db.Database.ExecuteSqlRawAsync(preview);
            Assert.Equal(0,await db.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS [Value] FROM dbo.ReservationGuestNights").SingleAsync());
            Assert.Equal(0,await db.Database.SqlQueryRaw<int>("""
                SELECT COUNT(*) AS [Value] FROM dbo.Reservations r
                WHERE r.TenantId IS NOT NULL AND r.HotelId IS NOT NULL AND NOT EXISTS (
                    SELECT 1 FROM dbo.CommercialBookings c WHERE c.ReservationId=r.Id
                    AND c.TenantId=r.TenantId AND c.HotelId=r.HotelId AND c.Origin='Legacy')
                """).SingleAsync());
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }

    private static Task<int> SeedLegacyDatabaseAsync(RazorPagesMovieContext database) =>
        database.Database.ExecuteSqlRawAsync("""
            INSERT INTO dbo.AspNetUsers
                (Id, SecondaryUserId, isAdmin, isSuperAdmin, EmailConfirmed, PhoneNumberConfirmed,
                 TwoFactorEnabled, LockoutEnabled, AccessFailedCount)
            VALUES ('legacy-audit-member', 1, 0, 0, 0, 0, 0, 0, 0);

            INSERT INTO dbo.Room (RoomNo, Price, BedsCount, IsAvailable, PriceUSD)
            VALUES ('DEV-101', 100, 1, 1, 100);
            DECLARE @room int = CONVERT(int, SCOPE_IDENTITY());

            INSERT INTO dbo.Reservations
                (CustomerName, NIN, Address, Country, Mobile, CheckInDate, ExpectedCheckOutDate, GuestCount,
                 RealCheckOutDate, status, DiscountRate, IsThirdPartyBooking, CreatedDate, DiscountedPrice,
                 TotalAmount, TotalFinalAmount, validity, UserId)
            VALUES ('Synthetic legacy guest', 'SYNTHETIC', 'Example', 'Example', '+1 202-555-0100',
                '2035-05-01', '2035-05-02', 1, '2035-05-02', 3, 0, 0, '2035-04-01', 0, 100, 100, 1, '1');
            DECLARE @stay int = CONVERT(int, SCOPE_IDENTITY());

            INSERT INTO dbo.RoomReservationcs (RoomId, ResevationId, CheckInDate, CheckOutDate, Status, roomPrice)
            VALUES (@room, @stay, '2035-05-01', '2035-05-02', 1, 100);
            INSERT INTO dbo.ReservationNotes (ReservationId, Description, AddedUserId, CreatedDate)
            VALUES (@stay, 'Synthetic legacy note', 1, '2035-05-01');
            INSERT INTO dbo.BillingTransactions (InvoiceNo, ItemPrice, ItemQty, tranStatus)
            VALUES (@stay, 100, 1, 1);
            """);
}
