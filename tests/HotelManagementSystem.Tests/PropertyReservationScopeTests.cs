using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Primitives;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using RazorPagesMovie.Pages.Reserve;
using RazorPagesMovie.Services;
using Xunit;

namespace HotelManagementSystem.Tests;

public sealed class PropertyReservationScopeTests
{
    [Fact]
    public void ReleaseTermsCapFeesAndRespectGracePeriod()
    {
        var policy=new GuestTerms(20,100,500,5,2);
        var day=new DateTime(2026,12,23);
        Assert.Equal(0m,policy.Quote(false,day.AddDays(2),day,100,"USD").Fee);
        var late=policy.Quote(false,day,day,100,"USD");
        Assert.Equal(20m,late.Fee);
        Assert.Equal(55m,late.Refundable(75));
        Assert.Equal(0m,policy.Quote(true,day,day,100,"USD").Refundable(100));
        Assert.Equal(3m,new GuestTerms(FixedUsd:5).Quote(false,day,day,3,"USD").Fee);
        Assert.Equal(0m,new GuestTerms().Quote(false,day,day,35,"USD").Fee);
    }

    [Phase05LocalDbFact]
    public Task ReservationHandlersKeepReadsAndWritesWithinVerifiedMembership() =>
        VerifyScopeAsync(legacySchema: false);

    [Phase05LocalDbFact]
    public Task LegacyScopeFiltersMismatchedLedgerBeforeEnforcement() =>
        VerifyScopeAsync(legacySchema: true);

    [Theory]
    [InlineData("Owner",true,true)]
    [InlineData("Manager",true,true)]
    [InlineData("Receptionist",true,false)]
    [InlineData("Cashier",false,false)]
    [InlineData("Housekeeper",false,true)]
    public void DashboardAndHousekeepingFollowRole(string role,bool calendar,bool care)
    {
        var rights=new HotelRights(new StaffDirectory(),StaffStore.InvitedProfile(role),role=="Owner",DateTime.UtcNow,10);
        Assert.Equal(calendar,rights.Page("/Calender/CalenderView"));
        Assert.Equal(care,rights.Page("/Reserve/Care"));
        Assert.Equal(role=="Owner",rights.Has("settings"));
        if(role=="Manager")Assert.Null(rights.Profile.Rooms);
        if(role=="Housekeeper")Assert.Empty(rights.Profile.Rooms!);
    }

    private static async Task VerifyMailIsolation(RazorPagesMovieContext database,Guid tenant,Guid first,string connection)
    {
        var hotel=new Hotel{TenantId=tenant,Code="mail",Name="Mail test",TimeZoneId="UTC"};
        database.Add(hotel);
        await database.SaveChangesAsync();
        var app=Microsoft.AspNetCore.Builder.WebApplication.CreateBuilder();
        var temp=Directory.CreateTempSubdirectory();
        app.Environment.ContentRootPath=temp.FullName;
        var settings=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{{"EmailSettings:Enabled","true"}}).Build();
        var queue=new MailQueue(app.Environment,new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider(),settings,NullLogger<MailQueue>.Instance);
        var services=new ServiceCollection();
        services.AddDbContext<RazorPagesMovieContext>(options=>options.UseSqlServer(connection));
        services.AddScoped<IHotelInfoService>(sp=>new HotelInfoService(sp.GetRequiredService<RazorPagesMovieContext>(),settings));
        await using var provider=services.BuildServiceProvider();
        await using var own=provider.CreateAsyncScope();
        var db=own.ServiceProvider.GetRequiredService<RazorPagesMovieContext>();
        await db.BindJobAsync(tenant,hotel.Id,default);
        db.Actor="test";
        db.Staff=new StaffStore(db);
        try{
            db.Staff.State.Profiles["test"]=new StaffProfile("Manager",[],[],Rooms:[]);
            await db.Staff.Audit("Activated","invite","Test activation");
            db.Rights=await db.Staff.Resolve("test");
            Assert.Null(db.Rights!.Profile.Rooms);
            db.Access=db.Rights.ForPage("/Homepage/Index");
            Assert.True(OrchidRoutes.Enabled(settings,db,"/Calender/CalenderView"));
            await db.Staff.Audit("Assign","test","No assigned rooms");
            Assert.Empty((await db.Staff.Resolve("test"))!.Profile.Rooms!);
            db.Rights=null;
            Assert.False(queue.TryAdd(db,new("test",0,"test"),"off"));
            await using(var tx=await db.Database.BeginTransactionAsync()){
                await db.Staff.Load(true);
                db.Staff.State.Mail=new HotelMail{Enabled=true,Host="blocked.invalid",Sender="sender@example.invalid"};
                db.Staff.State.Terms=new GuestTerms(Cancellation:25);
                await db.Staff.Save("Mail test","test","Synthetic isolated delivery",false);
                await tx.CommitAsync();
            }
            await db.Staff.Load();
            Assert.Equal(25m,db.Staff.State.Terms.Cancellation);
            Assert.True(db.Staff.State.Mail.Enabled);
            var staffJson=await db.Database.SqlQuery<string>($"SELECT Document AS [Value] FROM dbo.StaffControl WHERE TenantId={tenant} AND HotelId={hotel.Id}").SingleAsync();
            Assert.DoesNotContain("blocked.invalid",staffJson);
            Assert.DoesNotContain("Cancellation",staffJson);
            var audit=new SecurityAudit(app.Environment,new HttpContextAccessor());
            audit.Record(db,"synthetic-check");
            Assert.Equal(1,await db.Database.SqlQuery<int>($"SELECT COUNT(*) AS [Value] FROM dbo.AuditEvents WHERE TenantId={tenant} AND HotelId={hotel.Id} AND JSON_VALUE(Document,'$.action')='synthetic-check'").SingleAsync());
            Assert.True(queue.TryAdd(db,new("test",0,"test"),"one"));
            Assert.False(queue.TryAdd(db,new("test",0,"test"),"one"));
            var worker=new MailWorker(provider.GetRequiredService<IServiceScopeFactory>(),queue,settings,NullLogger<MailWorker>.Instance);
            await worker.RunHotel(tenant,hotel.Id,default);
            var failed=Assert.Single(queue.History(db));
            Assert.Equal("Failed",failed.State);
            Assert.True(queue.Retry(db,failed.Id));
            Assert.False(queue.Retry(db,failed.Id));
            await using var other=provider.CreateAsyncScope();
            var different=other.ServiceProvider.GetRequiredService<RazorPagesMovieContext>();
            await different.BindJobAsync(tenant,first,default);
            var pending=Assert.Single(queue.Pending(db));
            var job=queue.Read(db,pending);
            Assert.Empty(queue.Pending(different));
            Assert.Throws<DbUpdateConcurrencyException>(()=>queue.Write(different,pending,job));
            queue.Write(db,pending,job with { State="Sending" });
            Assert.Throws<DbUpdateConcurrencyException>(()=>queue.Write(db,pending,job));
            Assert.Empty(queue.History(different));
            Assert.False(queue.Retry(different,failed.Id));
        }finally{temp.Delete(true);}
    }

    [Phase05LocalDbFact]
    public Task SplitStayCommitsOnceAndProtectsTheOtherHotel() =>
        VerifyScopeAsync(legacySchema:false,splitOnly:true);

    [Phase05LocalDbFact]
    public Task SplitStaySingleSaveRecordsEveryGuestNight() =>
        VerifyScopeAsync(legacySchema:false,splitOnly:true,compete:false);

    private static async Task VerifyScopeAsync(bool legacySchema,bool splitOnly=false,bool compete=true)
    {
        var connection = new SqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable(LocalSqlServerFactAttribute.ConnectionVariable))
        {
            InitialCatalog = $"HotelPhase05Tenancy_{Guid.NewGuid():N}"
        };
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<RazorPagesMovieContext>(options => options.UseSqlServer(connection.ConnectionString));
        services.AddIdentityCore<ApplicationUser>().AddEntityFrameworkStores<RazorPagesMovieContext>();
        await using var provider = services.BuildServiceProvider();
        await using var setup = provider.CreateAsyncScope();
        var database = setup.ServiceProvider.GetRequiredService<RazorPagesMovieContext>();
        var start = new DateTime(2035, 5, 10);

        try
        {
            if (legacySchema)
            {
                var migrator = database.GetService<IMigrator>();
                await migrator.MigrateAsync("20261211084606_AddPropertyOwnership");
                // Exercise old mismatched ledger rows without installing the later property FKs.
                var ddl = migrator.GenerateScript("20261213010000_EnforcePropertyLinks",
                    "20261213091722_CommercialInventory", MigrationsSqlGenerationOptions.NoTransactions);
                foreach (var batch in System.Text.RegularExpressions.Regex.Split(ddl, @"(?m)^GO\s*$"))
                {
                    if (batch.Contains("-- Property links require")) break;
                    if (!string.IsNullOrWhiteSpace(batch)) await database.Database.ExecuteSqlRawAsync(batch);
                }
                // Provision the type lookup only. Legacy fixtures deliberately omit the property link keys.
                var catalog = migrator.GenerateScript("20261213091722_CommercialInventory",
                    "20261214045638_AccommodationCatalogue", MigrationsSqlGenerationOptions.NoTransactions);
                var typeDdl = System.Text.RegularExpressions.Regex.Split(catalog, @"(?m)^GO\s*$")
                    .Single(batch => batch.Contains("CREATE TABLE [AccommodationTypes]"));
                await database.Database.ExecuteSqlRawAsync(typeDdl);
                var linked = migrator.GenerateScript("20261214045638_AccommodationCatalogue",
                    "20261214081500_TypePricing", MigrationsSqlGenerationOptions.NoTransactions);
                foreach (var batch in System.Text.RegularExpressions.Regex.Split(linked, @"(?m)^GO\s*$"))
                    if (batch.Contains("CREATE TABLE [")) await database.Database.ExecuteSqlRawAsync(batch);
                var shortDdl=migrator.GenerateScript("20261216160000_TentativeStays",
                    "20261217090000_ShortHolds",MigrationsSqlGenerationOptions.NoTransactions);
                foreach(var batch in System.Text.RegularExpressions.Regex.Split(shortDdl, @"(?m)^GO\s*$"))
                    if(batch.Contains("CREATE TABLE dbo.ShortHolds")) await database.Database.ExecuteSqlRawAsync(batch);
                var foundation = migrator.GenerateScript("20261214081500_TypePricing",
                    "20261215090000_ReservationFoundation", MigrationsSqlGenerationOptions.NoTransactions);
                foreach (var batch in System.Text.RegularExpressions.Regex.Split(foundation, @"(?m)^GO\s*$"))
                    if (batch.Contains("CREATE TABLE dbo.CommercialBookings")) await database.Database.ExecuteSqlRawAsync(batch);
                var finance = migrator.GenerateScript("20261217090000_ShortHolds",
                    "20261223090000_AdvanceAssignments", MigrationsSqlGenerationOptions.NoTransactions);
                foreach (var batch in System.Text.RegularExpressions.Regex.Split(finance, @"(?m)^GO\s*$"))
                    if (batch.Contains("CREATE TABLE dbo.AdvanceAssignments") || batch.Contains("CREATE VIEW dbo.EffectiveStayReceipts") || batch.Contains("CREATE TABLE dbo.SourceRules") || batch.Contains("CREATE TABLE dbo.StayReceipts") || batch.Contains("CREATE TRIGGER dbo.ReceiptImmutable") || batch.Contains("CREATE TABLE dbo.FinancialJournal") || batch.Contains("CREATE TRIGGER dbo.FinanceImmutable"))
                        await database.Database.ExecuteSqlRawAsync(batch);
            }
            else
                await database.Database.MigrateAsync();
            var tenant = new Tenant { Code = "scope-test", Name = "Synthetic tenant" };
            database.Add(tenant);
            await database.SaveChangesAsync();
            var first = new Hotel { TenantId = tenant.Id, Code = "first", Name = "First", TimeZoneId = "UTC" };
            var other = new Hotel { TenantId = tenant.Id, Code = "other", Name = "Other", TimeZoneId = "UTC" };
            var member = new ApplicationUser { TwoFactorEnabled = true, UserName = "first-member", SecondaryUserId = 1 };
            var outsider = new ApplicationUser { UserName = "outsider", SecondaryUserId = 2 };
            database.AddRange(first, other, member, outsider);
            await database.SaveChangesAsync();
            database.AddRange(
                new HotelMembership { UserId = member.Id, TenantId = tenant.Id, HotelId = first.Id, IsActive = true },
                new HotelMembership { UserId = outsider.Id, TenantId = tenant.Id, HotelId = other.Id, IsActive = false });
            if(!legacySchema)await VerifyMailIsolation(database,tenant.Id,first.Id,connection.ConnectionString);
            var firstRoom = new Room { RoomType = "Test", PriceUSD = 50, RoomNo = "101", BedsCount = 1, IsAvailable = 1 };
            var otherRoom = new Room { RoomNo = "101", BedsCount = 1, IsAvailable = 1 };
            var otherStay = Guest("Other property guest", start);
            var otherFood = new Food { FoodName = "Other property dish", FoodType = 1, IsAvailable = 1, Price = 100 };
            var ownFood = new Food { FoodName = "First property dish", FoodType = 1, IsAvailable = 1, Price = 20 };
            var handler = new ThirdPartyHandlers
            {
                CompanyName = "Synthetic agency", Address = "Example", ContactNo = "555-0100", Email = "agency@example.test"
            };
            Stamp(firstRoom, first);
            Stamp(RateCalendar.Publish("Test", 1, new() { Base = new() { USD = 50, LKR = 15000 } }, "fixture"), first);
            Stamp(RateCalendar.Publish("Test", 2, new() { Base = new() { USD = 999, LKR = 999 } }, "fixture"), other);
            Stamp(otherRoom, other);
            Stamp(otherStay, other);
            Stamp(handler, other);
            Stamp(ownFood, first);
            Stamp(otherFood, other);
            Stamp(new SysPara { Key = "HOTELNAME", Value = "First property name" }, first);
            Stamp(new SysPara { Key = "HOTELNAME", Value = "Other property name" }, other);
            await database.SaveChangesAsync();
            var otherBill = new Bill
            {
                InvoiceNo = otherStay.Id, Category = "4", BillingItem = "Other charge",
                ItemPrice = 90, ItemQty = 1
            };
            Stamp(otherBill, other);
            Stamp(new ReservationNotes { ReservationId = otherStay.Id, Description = "Other note" }, other);
            Stamp(new RoomReservationcs
            {
                ResevationId = otherStay.Id, RoomId = otherRoom.Id, Status = 1,
                CheckInDate = start, CheckOutDate = start.AddDays(2)
            }, other);
            await database.SaveChangesAsync();

            await using (var cancelledScope=provider.CreateAsyncScope())
            {
                var cancelled=Http(member.Id,"/Reserve/Index",firstRoom.Id);
                cancelled.RequestAborted=new CancellationToken(true);
                bool ran=false;
                await new PropertyReservationScopeMiddleware(_=>{ran=true;return Task.CompletedTask;})
                    .InvokeAsync(cancelled,cancelledScope.ServiceProvider.GetRequiredService<RazorPagesMovieContext>());
                Assert.False(ran);
            }

            async Task RequestAsync(string userId, string path,
                Func<RazorPagesMovieContext, DefaultHttpContext, UserManager<ApplicationUser>, Task> run)
            {
                await using var request = provider.CreateAsyncScope();
                var context = request.ServiceProvider.GetRequiredService<RazorPagesMovieContext>();
                var users = request.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                var http = Http(userId, path, firstRoom.Id);
                ((ClaimsIdentity)http.User.Identity!).AddClaim(new Claim("amr", "mfa"));
                var called = false;
                await new PropertyReservationScopeMiddleware(async _ =>
                {
                    called = true;
                    if (path == "/Reserve/Create")
                    {
                        var fields = http.Request.Form.ToDictionary(k => k.Key,k => k.Value);
                        fields[$"version-{firstRoom.Id}"] = (await context.TypeRates.SingleAsync(v => v.Code == "Test")).Id.ToString("N");
                        http.Request.Form = new FormCollection(fields);
                    }
                    await run(context, http, users);
                }).InvokeAsync(http, context);
                Assert.True(called);
            }

            async Task AssertDeniedAsync(string userId, string path)
            {
                await using var context = new RazorPagesMovieContext(
                    new DbContextOptionsBuilder<RazorPagesMovieContext>().UseSqlServer(connection.ConnectionString).Options);
                var http = Http(userId, path, firstRoom.Id);
                http.Request.Method = "POST";
                if (path != "/Billing/Index")
                    ((ClaimsIdentity)http.User.Identity!).AddClaim(new Claim("amr", "mfa"));
                await new PropertyReservationScopeMiddleware(_ => throw new InvalidOperationException("Request was admitted."))
                    .InvokeAsync(http, context);
                Assert.Equal(StatusCodes.Status403Forbidden, http.Response.StatusCode);
            }

            await AssertDeniedAsync(member.Id, "/Reserve/Index");
            foreach (var grantType in new[] { "hotel:desk", "hotel:cashier", "hotel:finance" })
                database.UserClaims.Add(new IdentityUserClaim<string>
                    { UserId = member.Id, ClaimType = grantType, ClaimValue = first.Id.ToString("D") });
            await database.SaveChangesAsync();
            await AssertDeniedAsync(member.Id, "/Billing/Index"); // password alone
            await AssertDeniedAsync(outsider.Id, "/Reserve/Index");
            await AssertDeniedAsync("no-membership", "/Reserve/Index");
            var secondTenant = new Tenant { Code = "second", Name = "Second tenant" };
            database.Add(secondTenant);
            await database.SaveChangesAsync();
            var external = new Hotel { TenantId = secondTenant.Id, Code = "first", Name = "External", TimeZoneId = "UTC" };
            database.Add(external);
            await database.SaveChangesAsync();
            var externalStay = Guest("External guest", start);
            Stamp(externalStay, external);
            await database.SaveChangesAsync();
            await RequestAsync(member.Id, "/Reserve/Index", async (db, _, _) =>
            {
                Assert.False(await db.Reservations.AnyAsync(row => row.Id == externalStay.Id));
                Assert.Equal(0, await db.Reservations.Where(row => row.Id == externalStay.Id)
                    .ExecuteUpdateAsync(update => update.SetProperty(row => row.validity, 2)));
            });
            Assert.Equal(1, await database.Reservations.AsNoTracking().Where(row => row.Id == externalStay.Id)
                .Select(row => row.validity).SingleAsync());
            await RequestAsync(member.Id, "/Reserve/Index", async (db, _, _) =>
            {
                db.Add(new HotelMembership { UserId = outsider.Id, TenantId = tenant.Id, HotelId = first.Id, IsActive = true });
                await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
            });
            await RequestAsync(member.Id, "/Reserve/Index", async (db, _, _) =>
            {
                db.Add(new Hotel { TenantId = tenant.Id, Code = "denied", Name = "Denied", TimeZoneId = "UTC" });
                await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
            });
            await RequestAsync(member.Id, "/Reserve/Index", async (db, _, _) =>
            {
                db.Attach(otherStay);
                otherStay.CustomerName = "Denied edit";
                await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
                otherStay.CustomerName = "Other property guest";
            });
            await AssertDeniedAsync(outsider.Id, "/Reserve/Index");
            await AssertDeniedAsync(member.Id, "/UserManagement/Index");

            await RequestAsync(member.Id, "/Reserve/Index", async (db, _, _) =>
            {
                Assert.Empty(await db.Reservations.ToListAsync());
                var available = await new ReservationService(db).GetAvailableRooms(start, start.AddDays(2));
                Assert.Equal(firstRoom.Id, Assert.Single(available).Id);
            });

            var dates = ReservationBookingGuard.HotelToday().AddDays(21);
            var foreignHold = Guid.NewGuid();
            Stamp(new InventoryHold { Actor = member.Id, Token = foreignHold, RoomId = otherRoom.Id,
                Start = dates, End = dates.AddDays(1), ExpiresUtc = DateTime.UtcNow.AddMinutes(10) }, other);
            var foreignSeason = new Season { RoomId = otherRoom.Id, USD = 10, LKR = 3000,
                Start = dates, End = dates.AddDays(1) };
            Stamp(foreignSeason, other);
            Stamp(new StayRevision { ReservationId = otherStay.Id, Snapshot = "{}", Action = "Create",
                RecordedUtc = DateTime.UtcNow, Actor = outsider.Id }, other);
            await database.SaveChangesAsync();
            await RequestAsync(member.Id, "/Reserve/Create", async (db, _, _) =>
            {
                Assert.Empty(await db.Holds.ToListAsync());
                Assert.Empty(await db.Seasons.ToListAsync());
                Assert.Empty(await db.Revisions.ToListAsync());
                Assert.False(await new RoomHolds(db).Release(foreignHold));
            });
            async Task<Guid?> TryHold()
            {
                Guid? result = null;
                await RequestAsync(member.Id, "/Reserve/Create", async (db, _, _) =>
                {
                    result = await new RoomHolds(db).Acquire([firstRoom.Id], dates, dates.AddDays(2));
                });
                return result;
            }
            if(!legacySchema)
            {
                var supervisor=new ApplicationUser {TwoFactorEnabled=true,UserName="hold-manager",SecondaryUserId=901};
                database.Add(supervisor);
                await database.SaveChangesAsync();
                database.Add(new HotelMembership { UserId=supervisor.Id,TenantId=tenant.Id,HotelId=first.Id,IsActive=true });
                database.UserClaims.Add(new IdentityUserClaim<string>{UserId=supervisor.Id,ClaimType="hotel:manage",ClaimValue=first.Id.ToString("D")});
                await database.SaveChangesAsync();
                var testHold=await TryHold();
                Assert.NotNull(testHold);
                await RequestAsync(supervisor.Id,"/Reserve/Holds",async (db,_,_)=>{
                    var desk=new HoldDesk(db);
                    Assert.Empty(await desk.Cards());
                    var card=Assert.Single(await desk.Cards(true));
                    Assert.Equal(testHold.Value,card.Entry.LinkId);
                    await Assert.ThrowsAsync<PricingUnavailable>(()=>desk.Release(card.Entry.Id,""));
                    await desk.Release(card.Entry.Id,"Duplicate request");
                    Assert.Empty(await desk.Cards(true));
                    Assert.Equal(1,await db.Database.SqlQuery<int>($"SELECT COUNT(*) AS Value FROM dbo.ShortHolds WHERE Id={card.Entry.Id} AND ReleasedBy={supervisor.Id} AND ReleaseReason='Duplicate request'").SingleAsync());
                    await desk.Configure(15);
                    Assert.Equal(15,await desk.Minutes());
                    await desk.Configure(10);
                });
            }
            var contenders = await Task.WhenAll(TryHold(), TryHold());
            var token = Assert.Single(contenders, t => t.HasValue)!.Value;
            await RequestAsync(member.Id, "/Reserve/Create", async (db, _, _) =>
            {
                Assert.Null(await new RoomHolds(db).Acquire([otherRoom.Id], dates, dates.AddDays(1)));
                Assert.Empty(await new ReservationService(db).GetAvailableRooms(dates, dates.AddDays(1)));
                Assert.Single(await new ReservationService(db).GetAvailableRooms(dates.AddDays(2), dates.AddDays(3)));
                Assert.True(await ReservationBookingGuard.HasConflictAsync(db, [firstRoom.Id], dates, dates.AddDays(1)));
                Assert.False(await new RoomHolds(db).Release(Guid.NewGuid()));
            });
            await database.Holds.Where(h => h.Token == token).ExecuteUpdateAsync(
                setters => setters.SetProperty(h => h.ExpiresUtc, DateTime.UtcNow.AddMinutes(-1)));
            await RequestAsync(member.Id, "/Reserve/Create", async (db, _, _) =>
            {
                Assert.Single(await new ReservationService(db).GetAvailableRooms(dates, dates.AddDays(1)));
                await using var tx = await db.Database.BeginTransactionAsync();
                Assert.Null(await new RoomHolds(db).Claim(token, [firstRoom.Id], dates, dates.AddDays(2)));
            });

            await RequestAsync(member.Id, "/Reserve/Create", async (db, http, users) =>
            {
                http.Request.Form = Http(member.Id, "/Reserve/Create", otherRoom.Id).Request.Form;
                var page = new CreateModel(db, new ReservationService(db), users)
                {
                    PageContext = new PageContext { HttpContext = http },
                    Reservations = Guest("Rejected room", start)
                };
                Assert.IsType<PageResult>(await page.OnPostAsync());
                Assert.Empty(await db.Reservations.ToListAsync());
            });

            await RequestAsync(member.Id, "/Reserve/Create", async (db, http, users) =>
            {
                Assert.Empty(await SourcePricing.Labels(db,[otherStay.Id]));
                Assert.Empty(await DepartureSource.Load(db,[otherStay.Id]));
                await Assert.ThrowsAsync<PricingUnavailable>(()=>new SourcePricing(db).Review(
                    new SaleInput(),handler.Id,"FOREIGN",null,"USD",[[new Night(firstRoom.Id,start,50,0,0,null,null,null)]]));
                var guest = Guest("Rejected agency", start);
                guest.ThirdPartyHandlerId = handler.Id;
                var page = new CreateModel(db, new ReservationService(db), users)
                {
                    PageContext = new PageContext { HttpContext = http },
                    Reservations = guest
                };
                Assert.IsType<PageResult>(await page.OnPostAsync());
                Assert.Empty(await db.Reservations.ToListAsync());
            });

            await RequestAsync(member.Id, "/Reserve/Create", async (db, http, users) =>
            {
                var page = new CreateModel(db, new ReservationService(db), users)
                {
                    PageContext = new PageContext { HttpContext = http },
                    Reservations = Guest("First property guest", start)
                };
                Assert.IsType<RedirectToPageResult>(await page.OnPostAsync());
                Assert.Equal(first.Id, await db.Reservations.Select(row => EF.Property<Guid?>(row, "HotelId")).SingleAsync());
                Assert.Equal(first.Id, await db.RoomReservationcs.Select(row => EF.Property<Guid?>(row, "HotelId")).SingleAsync());
                Assert.Empty(await new ReservationService(db).GetAvailableRooms(start, start.AddDays(2)));
            });

            firstRoom.PriceUSD = 80;
            await database.SaveChangesAsync();
            await RequestAsync(member.Id, "/Reserve/Edit", async (db, http, _) =>
            {
                var page = new EditModel(db, new ReservationService(db))
                {
                    PageContext = new PageContext { HttpContext = http },
                    Reservations = Guest("Forged edit", start)
                };
                page.Reservations.Id = otherStay.Id;
                Assert.IsType<NotFoundResult>(await page.OnPostAsync());
                Assert.IsType<NotFoundResult>(await page.OnGetAvailableRoomsAsync(
                    "2035-05-10", "2035-05-12", [], otherStay.Id));
            });

            await RequestAsync(member.Id, "/Reserve/Edit", async (db, http, _) =>
            {
                var own = await db.Reservations.SingleAsync();
                var page = new EditModel(db, new ReservationService(db))
                {
                    PageContext = new PageContext { HttpContext = http },
                    Reservations = Guest("Edited own guest", start)
                };
                page.Reservations.Id = own.Id;
                Assert.IsType<RedirectToPageResult>(await page.OnPostAsync());
                Assert.Equal(50m, await db.RoomReservationcs.Where(r => r.Status == 1).Select(r => r.roomPrice).SingleAsync());
                Assert.Equal(2, await db.Revisions.CountAsync());
                Assert.All(await db.Revisions.ToListAsync(), revision =>
                {
                    Assert.Equal(member.Id, revision.Actor);
                    Assert.DoesNotContain("Edited own guest", revision.Snapshot);
                });
                Assert.Equal("Edited own guest", await db.Reservations.Select(row => row.CustomerName).SingleAsync());
            });

            await RequestAsync(member.Id, "/Billing/Index", async (db, http, users) =>
            {
                var settings = new HotelInfoService(db, new ConfigurationBuilder().Build());
                Assert.Equal("First property name", await settings.GetHotelNameAsync());
                var billPage = new RazorPagesMovie.Pages.Billing.IndexModel(db, new ReservationService(db),
                    new BillingTransactionService(db), NullLogger<RazorPagesMovie.Pages.Billing.IndexModel>.Instance,
                    users, null!, settings)
                {
                    PageContext = new PageContext
                    {
                        HttpContext = http,
                        ViewData = new ViewDataDictionary(new EmptyModelMetadataProvider(), new ModelStateDictionary())
                    }
                };
                var ownId = await db.Reservations.Select(row => row.Id).SingleAsync();
                Assert.IsType<NotFoundObjectResult>(await billPage.OnGetAsync(otherStay.Id));
                Assert.IsType<NotFoundResult>(await billPage.OnGetNotesAsync(otherStay.Id));
                Assert.IsType<NotFoundResult>(await billPage.OnPostDeletedddAsync(otherBill.Id));
                Assert.False(Success(await billPage.OnPostAddAdditionalChargesAsync(
                    otherStay.Id.ToString(), "4", "Rejected charge", 1, 1, "")));
                Assert.False(Success(await billPage.OnPostAddNoteAsync("Rejected note", otherStay.Id)));
                Assert.True(Success(await billPage.OnPostAddAdditionalChargesAsync(
                    ownId.ToString(), "4", "First charge", 25, 2, "")));
                Assert.True(Success(await billPage.OnPostAddNoteAsync("First note", ownId)));
                Assert.Equal(first.Id, await db.BillingTransactions.Select(row => EF.Property<Guid?>(row, "HotelId")).SingleAsync());
                Assert.Equal(first.Id, await db.ReservationNotes.Select(row => EF.Property<Guid?>(row, "HotelId")).SingleAsync());
                Assert.IsType<PageResult>(await billPage.OnGetAsync(ownId));
                Assert.Equal(25m, Assert.Single(billPage.BillingTransactions).ItemPrice);
                Assert.Equal(ReservationBookingGuard.HotelToday(db), billPage.HotelTime.Date);
                Assert.Equal(50m, billPage.PostedTotal);
                Assert.Equal(50m, billPage.FolioTotal);
                if (legacySchema) Assert.False(billPage.CanViewGuestProfiles);
                var catalog = System.Text.Json.JsonSerializer.Serialize((await billPage.OnGetFoodItems("property dish", "LKR")).Value);
                Assert.Contains("First property dish", catalog);
                Assert.DoesNotContain("Other property dish", catalog);
                Assert.Equal(StatusCodes.Status403Forbidden,
                    Assert.IsType<StatusCodeResult>(await billPage.OnPostSendEmailWithPDF(null!, ownId)).StatusCode);
            });

            await RequestAsync(member.Id, "/Calender/CalenderView", async (db, http, _) =>
            {
                var calendar = new RazorPagesMovie.Pages.Calender.CalendarViewModel(db)
                {
                    PageContext = new PageContext { HttpContext = http }
                };
                Assert.IsType<PageResult>(await calendar.OnGetAsync(start, start.AddDays(2)));
                Assert.Equal(firstRoom.Id, Assert.Single(calendar.Rooms).Id);
                Assert.Equal(firstRoom.Id, Assert.Single(calendar.ReservationLookup).RoomId);
            });

            await RequestAsync(member.Id, "/Homepage/Index", async (db, _, _) =>
            {
                var dashboard = await db.GetDashboardValuesAsync();
                Assert.Equal(1, dashboard.TotalRooms);
                Assert.Equal(1, dashboard.TotalReservation);
            });

            // The finalized report must exclude the other property's finalized invoices.
            var ownFinalized = Guest("First finalized", start);
            var otherFinalized = Guest("Other finalized", start);
            ownFinalized.status = ReservationLifecycle.CheckedOut;
            otherFinalized.status = ReservationLifecycle.Finalized;
            otherFinalized.TotalFinalAmount = 90;
            Stamp(ownFinalized, first);
            Stamp(otherFinalized, other);
            await database.SaveChangesAsync();
            Stamp(new Bill { InvoiceNo = ownFinalized.Id, ItemPrice = 25, ItemQty = 2 }, first);
            // A legacy line with the wrong ownership must not enter the scoped total.
            if (legacySchema)
                Stamp(new Bill { InvoiceNo = ownFinalized.Id, ItemPrice = 900, ItemQty = 1 }, other);
            await database.SaveChangesAsync();
            await RequestAsync(member.Id, "/Billing/Index", async (db, _, _) =>
            {
                Assert.NotNull(await new ReservationLifecycle(db).ApplyAsync(ownFinalized.Id, ReservationAction.Finalize));
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT dbo.StayReceipts(TenantId,HotelId,StayId,RequestId,Fingerprint,BusinessDate,Actor,Kind,Currency,Tender,Amount,Memo)
                    VALUES({tenant.Id},{first.Id},{ownFinalized.Id},{Guid.NewGuid()},{new string('a',64)},
                        {start},{member.Id},'Deposit','USD','Cash',50,'Scoped receipt')
                    """);
                Assert.Null(await new ReservationLifecycle(db).ApplyAsync(ownFinalized.Id, ReservationAction.Finalize));
                Assert.Equal(50m, await db.Reservations.Where(row => row.Id == ownFinalized.Id)
                    .Select(row => row.TotalFinalAmount).SingleAsync());
            });
            await RequestAsync(member.Id, "/Finalized/Index", async (db, _, _) =>
            {
                var report = new RazorPagesMovie.Pages.Finalized.IndexModel(db, new PaginationService(), new ReservationService(db));
                await report.OnGetAsync(null, null);
                Assert.Equal(ownFinalized.Id, Assert.Single(report.Reservations).Id);
            });

            await RequestAsync(member.Id, "/Reserve/Delete", async (db, _, _) =>
            {
                var lifecycle = new ReservationLifecycle(db);
                Assert.NotNull(await lifecycle.ApplyAsync(otherStay.Id, ReservationAction.Cancel));
                var ownId = await db.Reservations.Where(row => row.status == 0).Select(row => row.Id).SingleAsync();
                Assert.Null(await lifecycle.ApplyAsync(ownId, ReservationAction.Cancel));
                Assert.Equal(firstRoom.Id, Assert.Single(await new ReservationService(db)
                    .GetAvailableRooms(start, start.AddDays(2))).Id);
            });
            Assert.Equal(1, await database.Reservations.Where(row => row.Id == otherStay.Id)
                .Select(row => row.validity).SingleAsync());
            Assert.Equal(1, await database.BillingTransactions.Where(row => row.Id == otherBill.Id)
                .Select(row => row.tranStatus).SingleAsync());
            Assert.Equal("Other property guest", await database.Reservations.Where(row => row.Id == otherStay.Id)
                .Select(row => row.CustomerName).SingleAsync());

            if (!legacySchema)
            {
                foreach (var path in new[] { "/Accommodation/Edit", "/ThirdParty/Delete", "/FoodData/Index",
                             "/BeverageData/Create", "/RatePlans", "/PropertySettings" })
                    await AssertDeniedAsync(member.Id, path);

                var grant = new IdentityUserClaim<string>
                {
                    UserId = member.Id, ClaimType = "hotel:manage", ClaimValue = other.Id.ToString("D")
                };
                database.UserClaims.Add(grant);
                await database.SaveChangesAsync();
                await AssertDeniedAsync(member.Id, "/Accommodation/Units");
                grant.ClaimValue = first.Id.ToString("D");
                var foreignDrink = new Beverage { BeverageName = "Other drink" };
                Stamp(foreignDrink, other);
                await database.SaveChangesAsync();

                await RequestAsync(member.Id, "/Accommodation/Edit", async (db, _, _) =>
                {
                    var edit = new RazorPagesMovie.Pages.Accommodation.EditModel(db);
                    Assert.IsType<NotFoundResult>(await edit.OnGetAsync(otherRoom.Id));
                    edit.Room = new Room { Id = otherRoom.Id, RoomNo = "Denied" };
                    Assert.IsType<NotFoundResult>(await edit.OnPostAsync());
                    edit.Room = new Room { Id = firstRoom.Id, RoomNo = "102", RoomType = "Test", IsAvailable = 1, BedsCount = 1, PriceUSD = 5 };
                    Assert.IsType<RedirectToPageResult>(await edit.OnPostAsync());
                });
                await RequestAsync(member.Id, "/FoodData/Index", async (db, _, _) =>
                {
                    var list = new RazorPagesMovie.Pages.FoodData.IndexModel(db);
                    await list.OnGetAsync();
                    Assert.Equal(ownFood.Id, Assert.Single(list.Food).Id);
                    Assert.IsType<NotFoundResult>(await new RazorPagesMovie.Pages.FoodData.DeleteModel(db)
                        .OnPostAsync(otherFood.Id));
                });
                await RequestAsync(member.Id, "/BeverageData/Create", async (db, _, _) =>
                {
                    var create = new RazorPagesMovie.Pages.BeverageData.CreateModel(db)
                        { Beverage = new Beverage { BeverageName = "Local drink" } };
                    Assert.IsType<RedirectToPageResult>(await create.OnPostAsync());
                    Assert.Equal("Local drink", (await db.Beverage.SingleAsync()).BeverageName);
                    Assert.IsType<NotFoundResult>(await new RazorPagesMovie.Pages.BeverageData.DeleteModel(db)
                        .OnPostAsync(foreignDrink.Id));
                });
                await RequestAsync(member.Id, "/ThirdParty/Delete", async (db, _, _) =>
                {
                    Assert.IsType<NotFoundResult>(await new RazorPagesMovie.Pages.ThirdParty.DeleteModel(db)
                        .OnPostAsync(handler.Id));
                });
                var otherSetting = await database.SysPara.SingleAsync(row => row.Value == "Other property name");
                await RequestAsync(member.Id, "/PropertySettings", async (db, _, _) =>
                {
                    var page = new RazorPagesMovie.Pages.PropertySettingsModel(db);
                    Assert.IsType<PageResult>(await page.OnGetAsync());
                    Assert.IsType<NotFoundResult>(await page.OnPostAsync(otherSetting.Id, "Denied"));
                    Assert.IsType<RedirectToPageResult>(await page.OnPostAsync(Assert.Single(page.Settings).Id, "Updated"));
                });
                var foreignPlan = new RatePlan { Code = "FLEX", Version = 2, Rules = "{}" };
                Stamp(foreignPlan, other);
                await database.SaveChangesAsync();
                await RequestAsync(member.Id, "/RatePlans", async (db, _, _) =>
                {
                    var pricing = new PlanPricing(db);
                    Assert.Empty(await pricing.Latest().ToListAsync());
                    Assert.Null(await pricing.Resolve(foreignPlan.Id.ToString(), 1, null, start, start.AddDays(1)));
                    var local = new RatePlan { Code = "FLEX", Version = 1, Rules = "{\"PartnerOnly\":true}" };
                    db.RatePlans.Add(local);
                    await db.SaveChangesAsync();
                    Assert.Equal(local.Id, (await pricing.Latest().SingleAsync()).Id);
                    var company=new ThirdPartyHandlers { CompanyName="Trade test",Address="Example",
                        ContactNo="1234567890",Email="test@example.invalid" };
                    db.ThirdPartyHandlers.Add(company);
                    await db.SaveChangesAsync();
                    await RequestAsync(member.Id,"/Reserve/Create",async (voucherDb,http,users)=>{
                        var voucher = new CreateModel(voucherDb,new ReservationService(voucherDb),users) {
                            PageContext=new PageContext {HttpContext=http}};
                        Task<IActionResult> Review(Guid hotel,int partner,Guid? category=null,bool save=false) =>
                            voucher.OnPostVoucherAsync(hotel,partner,"SAMPLE","Twin","BB",null,null,1,
                                category,"BB",0,save);
                        Assert.IsType<ForbidResult>(await Review(other.Id,company.Id));
                        Assert.IsType<BadRequestResult>(await Review(first.Id,handler.Id));
                        Assert.IsType<BadRequestResult>(await Review(first.Id,company.Id,Guid.NewGuid()));
                        Assert.IsType<ForbidResult>(await Review(first.Id,company.Id,save:true));
                        Assert.IsType<JsonResult>(await Review(first.Id,company.Id));
                    });
                    var trade=new TradeTerms(db);
                    Assert.False(await trade.Publish(handler.Id,local.Id,"TEST",start,start.AddDays(3),10));
                    Assert.False(await trade.Publish(company.Id,foreignPlan.Id,"TEST",start,start.AddDays(3),10));
                    Assert.True(await trade.Publish(company.Id,local.Id,"TEST",start,start.AddDays(3),10));
                    var terms=await trade.Current().SingleAsync();
                    Assert.Equal(1.01m,terms.Fee(10.05m));
                    var partnerRequest=new DeskRequest(start,start.AddDays(2),1,[],0,"USD",[],Plan:local.Id,
                        Source:company.Id,Reference:"REF10",AgreementId:terms.Id);
                    Assert.Null(await pricing.Resolve(local.Id.ToString(),1,null,start,start.AddDays(2)));
                    await DeskSearch.Load(db,partnerRequest);
                    await Assert.ThrowsAsync<PricingUnavailable>(()=>DeskSearch.Load(db,partnerRequest with {AgreementId=null}));
                    await Assert.ThrowsAsync<PricingUnavailable>(()=>DeskSearch.Load(db,partnerRequest with {Source=null,Reference=""}));
                    Assert.True(await trade.Retire(terms.Id));
                    Assert.False(await trade.Retire(terms.Id));
                    await Assert.ThrowsAsync<PricingUnavailable>(()=>DeskSearch.Load(db,partnerRequest));
                    local.Closed = true;
                    await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
                    db.Entry(local).State = EntityState.Detached;
                });
                Assert.False((await database.RatePlans.AsNoTracking().SingleAsync(p => p.Id == foreignPlan.Id)).Closed);
                var foreignType = new AccommodationType { Code = "TEST", LegacyKey = "foreign", Adults = 2 };
                Stamp(foreignType, other);
                await database.SaveChangesAsync();
                await RequestAsync(member.Id, "/Catalogue", async (db, _, _) =>
                {
                    Assert.Empty(await db.AccommodationTypes.ToListAsync());
                    var wrong = new AccommodationUnit { TypeId = foreignType.Id, RoomId = firstRoom.Id, Number = "102" };
                    db.AccommodationUnits.Add(wrong);
                    await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
                });
                var spare = new Room { RoomType = "Annex", RoomNo = "001", BedsCount = 2,
                    Price = 100, PriceUSD = 1, IsAvailable = 1 };
                Stamp(spare, first);
                await database.SaveChangesAsync();
                await RequestAsync(member.Id, "/Catalogue", async (db, _, _) =>
                {
                    var catalogue = new AccommodationCatalogue(db, new ConfigurationBuilder().Build());
                    var preview = (await catalogue.Read()).Rows.Single(r => r.Key == "Annex");
                    var create = new CatalogueCommand { Key = preview.Key, Preview = preview.Preview,
                        RequestId = Guid.NewGuid(), Code = "TEST", Adults = 2, Children = 0, Layout = "Twin" };
                    var readOnly = new AccommodationCatalogue(db, new ConfigurationBuilder()
                        .AddInMemoryCollection(new Dictionary<string, string?> { ["Catalogue:WritesEnabled"] = "false" }).Build());
                    Assert.False(readOnly.Writable);
                    await Assert.ThrowsAsync<UnauthorizedAccessException>(() => readOnly.Apply(create));
                    Assert.StartsWith("Saved", await catalogue.Apply(create));
                    Assert.Equal("Already saved.", await catalogue.Apply(create));
                    Assert.Equal(2, await db.PhysicalBeds.CountAsync());
                    Assert.Single(await db.AccommodationTypes.ToListAsync());
                    var current = (await catalogue.Read()).Rows.Single(r => r.Key == "Annex");
                    var retire = new CatalogueCommand { Key = current.Key, Preview = current.Preview,
                        RequestId = Guid.NewGuid(), RoomId = spare.Id, Retire = true };
                    Assert.StartsWith("Retired", await catalogue.Apply(retire));
                    Assert.Equal(0, (await db.Room.SingleAsync(r => r.Id == spare.Id)).IsAvailable);
                    Assert.True((await db.AccommodationUnits.SingleAsync()).Retired);
                    Assert.Equal(2, await db.PhysicalBeds.CountAsync());
                });
                var dorm = new Room { RoomType = "Wing", RoomNo = "W1", BedsCount = 2, IsAvailable = 1, PriceUSD = 50, Price = 500 };
                var single = new Room { RoomType = "Wing", RoomNo = "W2", BedsCount = 1, IsAvailable = 1, PriceUSD = 50, Price = 500 };
                Stamp(RateCalendar.Publish("Wing", 1, new() { Base = new() { USD = 50, LKR = 500 }, Bed = new() { USD = 10, LKR = 100 } }, "fixture"), first);
                Stamp(dorm, first);
                Stamp(single, first);
                var foreign = new InventoryProduct { Name = "Hidden" };
                Stamp(foreign, other);
                await database.SaveChangesAsync();
                Guid villa = default, bedOne = default, bedTwo = default;
                await RequestAsync(member.Id, "/Inventory", async (db, _, _) =>
                {
                    var catalogue = new AccommodationCatalogue(db, new ConfigurationBuilder().Build());
                    var preview = (await catalogue.Read()).Rows.Single(r => r.Key == "Wing");
                    Assert.StartsWith("Saved", await catalogue.Apply(new CatalogueCommand { Key = "Wing",
                        Preview = preview.Preview, RequestId = Guid.NewGuid(), Code = "WING",
                        Adults = 2, Children = 0, Layout = "Single beds" }));
                    var stock = new LinkedInventory(db);
                    var mapped = (await catalogue.Read()).Units;
                    var w1 = mapped[dorm.Id].Id;
                    var w2 = mapped[single.Id].Id;
                    var beds = await db.PhysicalBeds.Where(b => b.UnitId == w1).OrderBy(b => b.Position).ToListAsync();
                    var care = new Housekeeping(db);
                    Assert.True(await care.Change(dorm.Id,0,"Clean",beds[0].Id));
                    Assert.False(await care.Change(dorm.Id,0,"Clean",beds[0].Id));
                    var inspectedBed=(await care.Current(true)).Single(x=>x.BedId==beds[0].Id);
                    Assert.True(await care.Change(dorm.Id,inspectedBed.Version,"Inspected",beds[0].Id));
                    Assert.False(await care.Change(dorm.Id,0,"Clean"));
                    Assert.False(await care.Change(single.Id,0,"Clean",beds[1].Id));
                    Assert.DoesNotContain(await care.Current(true),x=>x.BedId==beds[1].Id);
                    Assert.Null(await stock.Resolve(foreign.Id, [dorm.Id]));
                    Assert.Empty(await db.InventoryProducts.ToListAsync());
                    Assert.StartsWith("Select distinct", await stock.Manage("bundle", "Repeat", [w1, w1]));
                    Assert.StartsWith("Inventory updated", await stock.Manage("bundle", "Villa", [w1, w2]));
                    villa = (await db.InventoryProducts.SingleAsync()).Id;
                    Assert.StartsWith("Select distinct", await stock.Manage("bundle", "Nested", [w1, villa]));
                    Assert.StartsWith("Inventory updated", await stock.Manage("bed", "First", bed: beds[0].Id));
                    Assert.StartsWith("Inventory updated", await stock.Manage("bed", "Second", bed: beds[1].Id));
                    bedOne = (await db.InventoryProducts.SingleAsync(p => p.Name == "First")).Id;
                    bedTwo = (await db.InventoryProducts.SingleAsync(p => p.Name == "Second")).Id;
                    Assert.Null(await stock.Resolve(villa, [dorm.Id]));
                    Assert.Null(await stock.Resolve(bedOne, [single.Id]));
                    Assert.StartsWith("Check room", await stock.Manage("block", "Outage", roomId: otherRoom.Id, start: dates, end: dates.AddDays(1)));
                });
                if(splitOnly)
                {
                    var from=dates.AddDays(150);
                    var move=from.AddDays(5);
                    var until=from.AddDays(8);
                    var fields=new Dictionary<string,StringValues>{
                        ["checkInDate"]=from.ToString("yyyy-MM-dd"),["checkOutDate"]=until.ToString("yyyy-MM-dd"),
                        ["splitMove"]=move.ToString("yyyy-MM-dd"),["guestAccepted"]="yes",
                        ["SelectedRoomIds"]=$"{dorm.Id},{single.Id}"};
                    async Task<bool> SubmitSplit(bool preview)
                    {
                        bool saved=false;
                        await RequestAsync(member.Id,"/Reserve/Create",async(db,http,users)=>{
                            db.Staff=new StaffStore(db);
                            db.Staff.State.SmartRooms="same";
                            if(preview){
                                await Assert.ThrowsAsync<PricingUnavailable>(()=>SplitStay.Review(db,[dorm.Id,otherRoom.Id],from,move,until,1));
                                var route=await SplitStay.Review(db,[dorm.Id,single.Id],from,move,until,1);
                                fields["splitDescription"]=route.Description;
                            }
                            http.Request.Form=new FormCollection(new Dictionary<string,StringValues>(fields));
                            var page=new CreateModel(db,new ReservationService(db),users){
                                PageContext=new PageContext{HttpContext=http},Reservations=Guest("Synthetic split",from)};
                            if(preview){
                                var json=Assert.IsType<JsonResult>(await page.OnPostPriceAsync());
                                var data=System.Text.Json.JsonSerializer.SerializeToElement(json.Value);
                                Assert.Equal(400m,data.GetProperty("total").GetDecimal());
                                fields["saleStamp"]=data.GetProperty("stamp").GetString();
                            }
                            else
                            {
                                var result=await page.OnPostAsync();
                                saved=result is RedirectToPageResult;
                                if(!saved)
                                {
                                    Assert.IsType<PageResult>(result);
                                    Assert.Contains(page.ModelState.Values.SelectMany(x=>x.Errors),
                                        error=>error.ErrorMessage.Contains("no longer available"));
                                }
                            }
                        });
                        return saved;
                    }
                    await SubmitSplit(true);
                    if(compete)
                        Assert.Single(await Task.WhenAll(SubmitSplit(false),SubmitSplit(false)),success=>success);
                    else
                        Assert.True(await SubmitSplit(false));
                    await RequestAsync(member.Id,"/Reserve/Create",async(db,_,_)=>{
                        var stay=await db.Reservations.SingleAsync(x=>x.CustomerName=="Synthetic split");
                        var parts=await db.RoomReservationcs.Where(x=>x.ResevationId==stay.Id).ToListAsync();
                        var guestDates=await db.Database.SqlQuery<DateTime>($"""
                            SELECT ServiceDate AS [Value] FROM dbo.ReservationGuestNights
                            WHERE TenantId={db.ActiveTenantId} AND HotelId={db.ActiveHotelId}
                                AND ReservationId={stay.Id} AND Slot=1 ORDER BY ServiceDate
                            """).ToListAsync();
                        Assert.Equal(Enumerable.Range(0,8).Select(day=>from.Date.AddDays(day)),guestDates);
                        Assert.Equal(400m,(await SplitStay.Locked(db,stay,parts)).Sum(n=>n.Gross));
                        Assert.False(await ReservationBookingGuard.HasConflictAsync(db,[dorm.Id],move,until));
                        Assert.False(await ReservationBookingGuard.HasConflictAsync(db,[single.Id],from,move));
                        Assert.True(await ReservationBookingGuard.HasConflictAsync(db,[single.Id],move,until));
                        Assert.False(await SplitStay.Exists(db,otherStay.Id));
                    });
                    return;
                }
                async Task<Guid?> HoldSelection(Guid? sale, int[] rooms, int offset)
                {
                    Guid? held = null;
                    await RequestAsync(member.Id, "/Reserve/Create", async (db, _, _) =>
                    {
                        held = await new RoomHolds(db).Acquire(rooms.ToList(), dates.AddDays(offset), dates.AddDays(offset+1), sale);
                    });
                    return held;
                }
                Assert.NotNull(await HoldSelection(bedOne, [dorm.Id], 0));
                Assert.NotNull(await HoldSelection(bedTwo, [dorm.Id], 0));
                Assert.Null(await HoldSelection(bedOne, [dorm.Id], 0));
                Assert.Null(await HoldSelection(null, [dorm.Id], 0));
                Assert.Null(await HoldSelection(villa, [dorm.Id, single.Id], 0));
                Assert.NotNull(await HoldSelection(null, [single.Id], 0));
                Assert.NotNull(await HoldSelection(villa, [dorm.Id, single.Id], 1));
                Assert.Null(await HoldSelection(bedTwo, [dorm.Id], 1));
                Assert.Null(await HoldSelection(null, [single.Id], 1));
                Assert.NotNull(await HoldSelection(null, [dorm.Id], 2));
                Assert.Null(await HoldSelection(bedOne, [dorm.Id], 2));
                var groupRace = await Task.WhenAll(HoldSelection(villa, [dorm.Id, single.Id], 3),
                    HoldSelection(null, [single.Id], 3));
                Assert.Single(groupRace, t => t.HasValue);
                var bedRace = await Task.WhenAll(HoldSelection(bedOne, [dorm.Id], 4),
                    HoldSelection(null, [dorm.Id], 4));
                Assert.Single(bedRace, t => t.HasValue);
                // Exercise the real reservation writer on separate SQL connections as well as holds.
                async Task<bool> Sell(Guid? selection, int[] roomIds, int offset, string total)
                {
                    bool saved = false;
                    var arrival = dates.AddDays(offset);
                    await RequestAsync(member.Id, "/Reserve/Create", async (db, http, users) =>
                    {
                        var fields = new Dictionary<string, StringValues>
                        {
                            ["checkInDate"] = arrival.ToString("yyyy-MM-dd"),
                            ["checkOutDate"] = arrival.AddDays(1).ToString("yyyy-MM-dd")
                        };
                        if (selection is Guid offer)
                        {
                            fields["linkedOffer"] = offer.ToString();
                            fields[$"members-{offer}"] = string.Join(",", roomIds);
                            fields[$"offer-USD-{offer}"] = total;
                        }
                        else
                        {
                            fields["SelectedRoomIds"] = roomIds.Single().ToString();
                            fields[$"preview-USD-{roomIds.Single()}"] = total;
                        }
                        var selectionKey = selection?.ToString() ?? roomIds.Single().ToString();
                        fields[$"version-{selectionKey}"] = (await db.TypeRates.SingleAsync(v => v.Code == "Wing")).Id.ToString("N");
                        http.Request.Form = new FormCollection(fields);
                        var page = new CreateModel(db, new ReservationService(db), users)
                        {
                            PageContext = new PageContext { HttpContext = http },
                            Reservations = Guest("Linked sale", arrival)
                        };
                        saved = await page.OnPostAsync() is RedirectToPageResult;
                    });
                    return saved;
                }
                Assert.False(await Sell(villa, [dorm.Id], 6, "50"));
                Assert.False(await Sell(bedOne, [dorm.Id], 6, "0.01"));
                Assert.Single(await Task.WhenAll(Sell(villa, [dorm.Id, single.Id], 6, "100"),
                    Sell(null, [single.Id], 6, "50")), saved => saved);
                Assert.Single(await Task.WhenAll(Sell(bedOne, [dorm.Id], 7, "10"),
                    Sell(null, [dorm.Id], 7, "50")), saved => saved);
                Assert.True(await Sell(bedOne, [dorm.Id], 8, "10"));
                Assert.True(await Sell(bedTwo, [dorm.Id], 8, "10"));
                Assert.False(await Sell(bedTwo, [dorm.Id], 8, "10"));
                Assert.False(await Sell(villa, [dorm.Id, single.Id], 8, "100"));
                await RequestAsync(member.Id, "/Reserve/Delete", async (db, _, _) =>
                {
                    var linked = await db.LinkedClaims.Where(c => c.ProductId == bedOne && c.ReservationId.HasValue)
                        .Join(db.Reservations, c => c.ReservationId, s => (int?)s.Id, (c, s) => s)
                        .SingleAsync(s => s.CheckInDate == dates.AddDays(8));
                    Assert.Null(await new ReservationLifecycle(db).ApplyAsync(linked.Id, ReservationAction.Cancel));
                });
                Assert.True(await Sell(bedOne, [dorm.Id], 8, "10"));
                Assert.False(await Sell(null, [dorm.Id], 8, "50"));
                await RequestAsync(member.Id,"/Reserve/Mixed",async(db,_,_)=>{
                    var orders=new MixedOrder(db);
                    await Assert.ThrowsAsync<PricingUnavailable>(()=>orders.Hold(dates.AddDays(10),dates.AddDays(11),"USD",
                        [new(0,bedOne,1),new(0,villa,2)]));
                });
                await RequestAsync(member.Id,"/Reserve/Mixed",async(db,_,_)=>{
                    var orders=new MixedOrder(db);
                    var basket=await orders.Hold(dates.AddDays(10),dates.AddDays(11),"USD",
                        [new(0,bedOne,1),new(0,bedTwo,1),new(single.Id,null,1,Departure:dates.AddDays(12))]);
                    var lead=new Contact("Shared party","TEST1","1 Road","LK","1234567890",null);
                    var receipt=await orders.Complete(basket,lead);
                    Assert.True(await db.Reservations.AnyAsync(x=>x.CustomerName=="Shared party" &&
                        x.SelectedRooms==single.Id.ToString() && x.ExpectedCheckOutDate==dates.AddDays(12)));
                    Assert.Equal(3,receipt.Split(',').Length);
                    Assert.Equal(receipt,await orders.Complete(basket,lead));
                    Assert.Equal(3,await db.Reservations.CountAsync(x=>x.CustomerName=="Shared party"));
                });
                Assert.True(await Sell(null, [single.Id], 12, "50"));
                await RequestAsync(member.Id, "/Reserve/Edit", async (db, _, _) =>
                {
                    var date = dates.AddDays(12);
                    var stay = await db.Reservations.SingleAsync(r => r.CheckInDate == date && r.CustomerName == "Linked sale");
                    var revision = await db.Revisions.SingleAsync(v => v.ReservationId == stay.Id);
                    var pricing = new TypePricing(db);
                    Assert.Equal(50m,(await pricing.QuoteType("Wing",date,date.AddDays(1),"USD")).Single().Gross);
                    Assert.Null(await new PlanPricing(db).Resolve(foreignPlan.Id.ToString(),1,null,date,date.AddDays(1)));
                    await Assert.ThrowsAsync<PricingUnavailable>(() => pricing.QuoteType("foreign",date,date.AddDays(1),"USD"));
                    db.TypeRates.Add(RateCalendar.Publish("Wing",2,new() { Base = new() { USD = 90, LKR = 900 } },db.Actor));
                    await db.SaveChangesAsync();
                    var future = await new StayBook(db).Quote(0,[dorm.Id,single.Id],date,date.AddDays(1),"USD");
                    Assert.Equal(2,future.Count);
                    Assert.All(future,n => Assert.Equal(90m,n.Gross));
                    var transfer = new UnitTransfer(db);
                    Assert.NotNull(await transfer.Move(stay.Id,single.Id,otherRoom.Id,revision.Id));
                    Assert.Null(await transfer.Move(stay.Id,single.Id,dorm.Id,revision.Id));
                    Assert.NotNull(await transfer.Move(stay.Id,single.Id,dorm.Id,revision.Id));
                    var old = await db.RoomReservationcs.SingleAsync(a => a.ResevationId == stay.Id && a.Status == 2);
                    Assert.Equal(single.Id,old.RoomId);
                    var moved = await db.RoomReservationcs.SingleAsync(a => a.ResevationId == stay.Id && a.Status == 1);
                    Assert.Equal(dorm.Id,moved.RoomId);
                    var lineIds = await db.Database.SqlQuery<Guid>($"""
                        SELECT LineId AS [Value] FROM dbo.ReservationLineAssignments
                        WHERE TenantId={first.TenantId} AND HotelId={first.Id} AND ReservationId={stay.Id}
                        """).ToListAsync();
                    Assert.Equal(2,lineIds.Count);
                    Assert.Single(lineIds.Distinct());
                    Assert.Equal(0,await db.Database.SqlQuery<int>($"""
                        SELECT COUNT(*) AS [Value] FROM dbo.ReservationLines
                        WHERE TenantId={other.TenantId} AND HotelId={other.Id} AND ReservationId={stay.Id}
                        """).SingleAsync());
                    var wrongRoom = await Assert.ThrowsAsync<SqlException>(() =>
                        db.Database.ExecuteSqlInterpolatedAsync($"""
                            INSERT dbo.ReservationLineAssignments(TenantId,HotelId,ReservationId,RevisionId,LineId,RoomId)
                            VALUES({first.TenantId},{first.Id},{stay.Id},{revision.Id},{lineIds[0]},{otherRoom.Id})
                            """));
                    Assert.Equal(547,wrongRoom.Number);
                    var duplicate = await Assert.ThrowsAsync<SqlException>(() =>
                        db.Database.ExecuteSqlInterpolatedAsync($"""
                            INSERT dbo.ReservationGuestNights(TenantId,HotelId,ReservationId,RevisionId,LineId,ServiceDate,Slot)
                            VALUES({first.TenantId},{first.Id},{stay.Id},{revision.Id},{lineIds[0]},{date},1)
                            """));
                    Assert.Equal(2627,duplicate.Number);
                    Assert.Equal(50m,(await new StayBook(db).ForStay(stay,[moved])).Single().Gross);
                });
                await DirectTests.Exercise(database,connection.ConnectionString,first,other,member.Id,dates.AddDays(36));
                var tickets=new List<Guid>();
                await RequestAsync(member.Id,"/Reserve/Builder",async (db,_,_)=>{
                    var type=await db.AccommodationTypes.SingleAsync(t=>t.LegacyKey=="Wing");
                    var desk=new DeskBooking(db);
                    var search=new DeskRequest(dates.AddDays(42),dates.AddDays(44),4,[],0,"USD",[],2,type.Id);
                    await Assert.ThrowsAsync<PricingUnavailable>(()=>DeskSearch.Load(db,search with {Source=int.MaxValue}));
                    var suggested=Assert.Single((await DeskSearch.Load(db,search)).Recommend().Choices);
                    Assert.Equal(360m,suggested.Total);
                    var manual=search with {Lines=[new(type.Id,dorm.Id,null,[1,2]),new(type.Id,null,null,[3,4])]};
                    var hotelDay=ReservationBookingGuard.HotelToday(db);
                    var moveQuote=await desk.Quote(new DeskRequest(hotelDay,hotelDay.AddDays(2),2,[],0,"USD",
                        [new(type.Id,single.Id,null,[1,2])],1,type.Id));
                    var pendingService=new TentativeStays(db);
                    var localNow=DateTime.SpecifyKind(ReservationBookingGuard.HotelLocalTime(DateTime.UtcNow,db.HotelTimeZoneId),DateTimeKind.Unspecified);
                    var trial=await desk.Quote(manual);
                    await Assert.ThrowsAsync<PricingUnavailable>(()=>desk.Execute(trial.Id,"tentative",
                        tentative:new("Trial","123456789","Phone",localNow.AddDays(3))));
                    await desk.Execute(trial.Id,"tentative",tentative:new("Trial","123456789","Phone",localNow.AddMinutes(15)));
                    await desk.Execute(trial.Id,"extend",extendTo:localNow.AddMinutes(30));
                    Assert.Equal(2,await pendingService.History().CountAsync(x=>x.QuoteId==trial.Id));
                    await desk.Execute(trial.Id,"release");
                    Assert.Equal("Released",(await pendingService.Mine().SingleAsync(x=>x.QuoteId==trial.Id)).State);
                    await desk.Execute(moveQuote.Id,"hold");
                    var inHouse=(await desk.Execute(moveQuote.Id,"confirm",new Contact("Transfer test","ID123","1 Road","LK","1234567890",null))).ReservationId!.Value;
                    var lifecycle=new ReservationLifecycle(db);
                    var inspections=new Housekeeping(db);
                    foreach(var unitId in new[]{single.Id,dorm.Id})
                    {
                        var initial=Housekeeping.RoomStatus(await inspections.Current(true),unitId);
                        Assert.True(await inspections.Change(unitId,initial.Version,"Clean"));
                        var inspected=(await inspections.Current()).Single(x=>x.RoomId==unitId);
                        Assert.True(await inspections.Change(unitId,inspected.Version,"Inspected"));
                    }
                    Assert.Null(await lifecycle.ApplyAsync(inHouse,ReservationAction.CheckIn));
                    var startVersion=await db.Revisions.Where(x=>x.ReservationId==inHouse).MaxAsync(x=>x.Id);
                    var mover=new UnitTransfer(db);
                    Assert.Null(await mover.Move(inHouse,single.Id,dorm.Id,startVersion,transfer:true));
                    Assert.NotNull(await mover.Move(inHouse,single.Id,dorm.Id,startVersion,transfer:true));
                    Assert.Equal("Dirty",(await inspections.Current()).Single(x=>x.RoomId==single.Id).State);
                    var afterTransfer=await db.Revisions.SingleAsync(x=>x.ReservationId==inHouse && x.Action=="InHouseTransfer");
                    Assert.Equal(moveQuote.Quote.Total,System.Text.Json.JsonSerializer.Deserialize<StaySnapshot>(afterTransfer.Snapshot)!.Nights.Sum(n=>n.Gross));
                    Assert.Null(await lifecycle.ApplyAsync(inHouse,ReservationAction.CheckOut));
                    var splitQuote=await desk.Quote(manual with {Arrival=dates.AddDays(46),Departure=dates.AddDays(48)});
                    await desk.Execute(splitQuote.Id,"hold");
                    var receipt=await desk.Execute(splitQuote.Id,"confirm",new Contact("Split test","ID123","1 Road","LK","1234567890",null));
                    var parentId=receipt.ReservationId!.Value;
                    var prior=await db.Revisions.SingleAsync(x=>x.ReservationId==parentId);
                    var originalSale=System.Text.Json.JsonSerializer.Deserialize<StaySnapshot>(prior.Snapshot)!;
                    var lineGross=originalSale.Nights.Where(n=>n.RoomId==single.Id).Sum(n=>n.Gross);
                    var separation=new UnitTransfer(db);
                    Assert.Null(await separation.ReleaseLine(parentId,single.Id,prior.Id,lineGross,true));
                    var childId=separation.SeparatedReservation!.Value;
                    var childSnapshot=await db.Revisions.SingleAsync(x=>x.ReservationId==childId);
                    Assert.Equal(lineGross,System.Text.Json.JsonSerializer.Deserialize<StaySnapshot>(childSnapshot.Snapshot)!.Nights.Sum(n=>n.Gross));
                    Assert.Null(await new ReservationLifecycle(db).ApplyAsync(parentId,ReservationAction.Cancel));
                    var independent=new StayAmendment(db);
                    var shorter=await independent.Review(childId,childSnapshot.Id,dates.AddDays(47));
                    await independent.Review(childId,childSnapshot.Id,shorter.Departure,shorter.Stamp);
                    Assert.Null(await new ReservationLifecycle(db).ApplyAsync(childId,ReservationAction.Cancel));
                    var firstQuote=await desk.Quote(manual);
                    var secondQuote=await desk.Quote(manual);
                    tickets.Add(firstQuote.Id);
                    tickets.Add(secondQuote.Id);
                    var indicative=await desk.Quote(manual with {CommercialOnly=true});
                    await Assert.ThrowsAsync<PricingUnavailable>(()=>desk.Execute(indicative.Id,"hold"));
                });
                var wins=new System.Collections.Concurrent.ConcurrentBag<Guid>();
                await Task.WhenAll(tickets.Select(key=>RequestAsync(member.Id,"/Reserve/Builder",async (db,_,_)=>{
                    try {
                        var result=await new DeskBooking(db).Execute(key,"hold");
                        Assert.Equal("Held",result.State);
                        wins.Add(key);
                    } catch(PricingUnavailable) { }
                })));
                var winner=Assert.Single(wins);
                await RequestAsync(member.Id,"/Reserve/Builder",async (db,_,_)=>{
                    var desk=new DeskBooking(db);
                    var lead=new Contact("Desk Group","ID123","1 Road","Sri Lanka","1234567890",null);
                    var result=await desk.Execute(winner,"confirm",lead);
                    Assert.Equal("Confirmed",result.State);
                    Assert.Equal(result,await desk.Execute(winner,"confirm",lead));
                    await Assert.ThrowsAsync<PricingUnavailable>(()=>desk.Execute(winner,"confirm",lead with {Name="Changed"}));
                    Assert.Equal(2,await db.RoomReservationcs.CountAsync(x=>x.ResevationId==result.ReservationId));
                    Assert.Equal(8,await db.Database.SqlQuery<int>($"""
                        SELECT COUNT(*) AS [Value] FROM dbo.ReservationGuestNights
                        WHERE TenantId={first.TenantId} AND HotelId={first.Id} AND ReservationId={result.ReservationId}
                        """).SingleAsync());
                });
                await RequestAsync(member.Id,"/Reserve/Edit",async(db,_,_)=>{
                    var group=await db.Reservations.SingleAsync(x=>x.CustomerName=="Desk Group");
                    var revision=await db.Revisions.Where(x=>x.ReservationId==group.Id).MaxAsync(x=>x.Id);
                    var service=new UnitTransfer(db);
                    Assert.NotNull(await service.Move(group.Id,dorm.Id,dorm.Id,revision,true));
                    Assert.NotNull(await service.Move(group.Id,single.Id,0,revision,optimize:true));
                    Assert.Null(await service.Move(group.Id,single.Id,single.Id,revision,true));
                    Assert.NotNull(await service.Move(group.Id,single.Id,single.Id,revision,true));
                    var latest=await db.Revisions.Where(x=>x.ReservationId==group.Id).OrderByDescending(x=>x.Id).FirstAsync();
                    var accepted=System.Text.Json.JsonSerializer.Deserialize<StaySnapshot>(latest.Snapshot)!;
                    Assert.All(accepted.Nights,n=>Assert.True(n.Allocation!.Exact));
                    Assert.Equal(360m,accepted.Nights.Sum(n=>n.Gross));
                    var type=await db.AccommodationTypes.SingleAsync(t=>t.LegacyKey=="Wing");
                    var busy=new DeskRequest(dates.AddDays(42),dates.AddDays(44),2,[],0,"USD",[],1,type.Id);
                    Assert.Empty((await DeskSearch.Load(db,busy)).Recommend().Choices);
                    var removedGross=accepted.Nights.Where(n=>n.RoomId==single.Id).Sum(n=>n.Gross);
                    Assert.NotNull(await service.ReleaseLine(group.Id,single.Id,latest.Id,removedGross+1));
                    Assert.Null(await service.ReleaseLine(group.Id,single.Id,latest.Id,removedGross));
                    Assert.NotNull(await service.ReleaseLine(group.Id,single.Id,latest.Id,removedGross));
                    Assert.Equal(2,group.GuestCount);
                    var reduced=await db.Revisions.SingleAsync(x=>x.ReservationId==group.Id && x.Action=="CancelLine");
                    var remainder=System.Text.Json.JsonSerializer.Deserialize<StaySnapshot>(reduced.Snapshot)!;
                    Assert.Equal(360m-removedGross,remainder.Nights.Sum(x=>x.Gross));
                    Assert.All(remainder.Nights,n=>Assert.Equal(dorm.Id,n.RoomId));
                    Assert.NotEmpty((await DeskSearch.Load(db,busy)).Recommend().Choices);
                    var change=new StayAmendment(db);
                    var extension=await change.Review(group.Id,reduced.Id,busy.Departure.AddDays(1));
                    await Assert.ThrowsAsync<PricingUnavailable>(()=>change.Review(group.Id,reduced.Id,extension.Departure,payer:"Partner"));
                    await Assert.ThrowsAsync<PricingUnavailable>(()=>change.Review(group.Id,reduced.Id,extension.Departure,payer:"Free"));
                    Assert.Equal(remainder.Nights.Sum(x=>x.Gross),extension.Before);
                    Assert.Equal(3,extension.Nights.Count);
                    await Assert.ThrowsAsync<PricingUnavailable>(()=>change.Review(group.Id,reduced.Id,extension.Departure,"stale"));
                    await change.Review(group.Id,reduced.Id,extension.Departure,extension.Stamp);
                    var extended=await db.Revisions.Where(x=>x.ReservationId==group.Id).MaxAsync(x=>x.Id);
                    var shorten=await change.Review(group.Id,extended,busy.Departure);
                    await change.Review(group.Id,extended,busy.Departure,shorten.Stamp);
                    Assert.Equal(extension.Before,shorten.Nights.Sum(x=>x.Gross));
                    Assert.Null(await new ReservationLifecycle(db).ApplyAsync(group.Id,ReservationAction.Cancel));
                    Assert.NotEmpty((await DeskSearch.Load(db,busy)).Recommend().Choices);
                    var groupDesk=new DeskBooking(db);
                    var block=await groupDesk.Block("Synthetic group",busy.Arrival,busy.Departure,
                        DateTime.UtcNow.AddHours(1),"USD",2,[single.Id,dorm.Id]);
                    Assert.Empty((await DeskSearch.Load(db,busy)).Recommend().Choices);
                    var ticketsForBlock=await db.Database.SqlQuery<Guid>($"""
                        SELECT QuoteId AS [Value] FROM dbo.GroupPicks
                        WHERE TenantId={first.TenantId} AND HotelId={first.Id} AND BlockId={block}
                        """).ToArrayAsync();
                    Assert.Equal(2,ticketsForBlock.Length);
                    var person=new RazorPagesMovie.Services.Contact("Synthetic visitor","TEST1","Example","LK","1234567890",null);
                    var receipt=await groupDesk.Execute(ticketsForBlock[0],"confirm",person);
                    Assert.Equal("Confirmed",receipt.State);
                    Assert.Equal(receipt,await groupDesk.Execute(ticketsForBlock[0],"confirm",person));
                    await groupDesk.Execute(ticketsForBlock[1],"release");
                    Assert.NotEmpty((await DeskSearch.Load(db,busy)).Recommend().Choices);
                });
                await RequestAsync(member.Id,"/Reserve/Day",async(db,_,_)=>{
                    var review=new DayReview(db);
                    var past=ReservationBookingGuard.HotelToday(db).AddDays(-7);
                    await using var seed=await db.Database.BeginTransactionAsync();
                    var missed=Guest("Overdue",past);
                    db.Reservations.Add(missed);
                    await db.SaveChangesAsync();
                    var assignment=new RoomReservationcs {RoomId=single.Id,ResevationId=missed.Id,
                        Status=1,CheckInDate=past,CheckOutDate=past.AddDays(2),roomPrice=100};
                    db.RoomReservationcs.Add(assignment);
                    await new StayBook(db).SaveRecord(missed,"Create",[
                        new Night(single.Id,past,50,0,0,null,null,null,"Wing"),
                        new Night(single.Id,past.AddDays(1),50,0,0,null,null,null,"Wing")]);
                    await seed.CommitAsync();
                    var guests=new GuestDirectory(db);
                    var card=new GuestDirectory.Card { FullName="Test Person", Contact="synthetic@example.invalid", ContactConsent=true };
                    var primary=(await guests.Save(card,false))!.Value;
                    Assert.Null(await guests.Save(card,false));
                    var duplicate=(await guests.Save(card,true))!.Value;
                    Assert.Equal(2,(await guests.Search("Test Person")).Count);
                    Assert.False(await guests.Register(primary,1,otherStay.Id,1));
                    Assert.False(await guests.Register(primary,1,missed.Id,2));
                    Assert.True(await guests.Register(primary,1,missed.Id,1));
                    Assert.False(await guests.Register(duplicate,1,missed.Id,1));
                    Assert.False(await guests.Merge(primary,2,duplicate,1));
                    Assert.True(await guests.Merge(primary,1,duplicate,1));
                    Assert.Null(await guests.Find(primary));
                    Assert.False((await guests.Find(duplicate))!.ContactConsent);
                    Assert.Equal(duplicate,(await guests.Registrations().SingleAsync(x=>x.ReservationId==missed.Id)).GuestId);
                    var row=(await review.Read(past)).Single(x=>x.Id==missed.Id);
                    Assert.True(row.Arrival && row.Overdue);
                    Assert.Equal(50m,row.Gross);
                    await db.Database.ExecuteSqlInterpolatedAsync($"""
                        UPDATE dbo.ReservationLineNights SET Gross=51 WHERE TenantId={first.TenantId}
                            AND HotelId={first.Id} AND ReservationId={missed.Id} AND ServiceDate={past}
                        """);
                    var discrepancy=(await review.Read(past)).Single(x=>x.Id==missed.Id);
                    Assert.Null(discrepancy.Gross);
                    Assert.Contains("Sold line",discrepancy.Warning);
                    await db.Database.ExecuteSqlInterpolatedAsync($"""
                        UPDATE dbo.ReservationLineNights SET Gross=50 WHERE TenantId={first.TenantId}
                            AND HotelId={first.Id} AND ReservationId={missed.Id} AND ServiceDate={past}
                        """);
                    Assert.Equal(0,(await review.Read(past.AddDays(2))).Single(x=>x.Id==missed.Id).Nights);
                    Assert.NotNull(await review.NoShow(missed.Id,row.Revision+1));
                    Assert.Equal(1,assignment.Status);
                    Assert.Null(await review.NoShow(missed.Id,row.Revision));
                    Assert.NotNull(await review.NoShow(missed.Id,row.Revision));
                    Assert.Equal(2,assignment.Status);
                    Assert.DoesNotContain(await review.Read(past),x=>x.Id==missed.Id);
                    Assert.Single(await db.Revisions.Where(x=>x.ReservationId==missed.Id && x.Action=="NoShow").ToListAsync());
                });
                Guid pending=Guid.Empty,line=Guid.Empty;
                await RequestAsync(member.Id,"/Reserve/Builder",async (db,_,_)=>{
                    var type=await db.AccommodationTypes.SingleAsync(t=>t.LegacyKey=="Wing");
                    var policy=new OccupancyRules {Normal=2,Physical=3,ExtraBeds=1,Extra=new(){USD=10,LKR=100},
                        OccupancyApproval=true,Evidence="Synthetic permit"};
                    await new DeskPolicy(db).Publish(type.Id,policy);
                    await Assert.ThrowsAsync<PricingUnavailable>(()=>new DeskPolicy(db).Publish(type.Id,policy));
                    var desk=new DeskBooking(db);
                    var request=new DeskRequest(dates.AddDays(50),dates.AddDays(52),3,[],0,"USD",
                        [new(type.Id,null,null,[1,2,3],1)]);
                    var quote=await desk.Quote(request);
                    Assert.Equal(200m,quote.Quote.Total);
                    pending=quote.Id;
                    line=quote.Quote.Lines.Single().LineId;
                    await Assert.ThrowsAsync<PricingUnavailable>(()=>desk.Execute(pending,"hold"));
                    await Assert.ThrowsAsync<PricingUnavailable>(()=>desk.Decide(pending,line,"Occupancy","Requested"," "));
                    await desk.Decide(pending,line,"Occupancy","Requested","One approved extra bed");
                    await desk.Decide(pending,line,"Occupancy","Approved","Verified permit");
                    Assert.Equal(2,(await desk.Audit(pending)).Length);
                    Assert.Equal("Held",(await desk.Execute(pending,"hold")).State);
                    Assert.Equal("Released",(await desk.Execute(pending,"release")).State);
                    var stale=await desk.Quote(request);
                    await new DeskPolicy(db).Publish(type.Id,policy with {Version=1,SeparateApprover=true});
                    await Assert.ThrowsAsync<PricingUnavailable>(()=>desk.Execute(stale.Id,"hold"));
                    var separate=await desk.Quote(request);
                    pending=separate.Id;
                    line=separate.Quote.Lines.Single().LineId;
                    await desk.Decide(pending,line,"Occupancy","Requested","Review this permit independently");
                    await Assert.ThrowsAsync<PricingUnavailable>(()=>desk.Decide(pending,line,"Occupancy","Approved","Self"));
                    var plain=request with {Adults=2,Lines=[new(type.Id,null,null,[1,2])]};
                    var held=await desk.Quote(plain);
                    await desk.Execute(held.Id,"hold");
                    await db.Database.ExecuteSqlInterpolatedAsync($"""
                        UPDATE dbo.DeskQuotes SET ExpiresUtc=DATEADD(minute,-1,SYSUTCDATETIME())
                        WHERE Id={held.Id} AND HotelId={first.Id} AND TenantId={first.TenantId}
                        """);
                    await db.Holds.Where(x=>x.Start==plain.Arrival && x.ReleasedUtc==null)
                        .ExecuteUpdateAsync(set=>set.SetProperty(x=>x.ExpiresUtc,DateTime.UtcNow.AddMinutes(-1)));
                    await Assert.ThrowsAsync<PricingUnavailable>(()=>desk.Execute(held.Id,"confirm",new("Test","Doc","1","LK","12345678",null)));
                    var next=await desk.Quote(plain);
                    await desk.Execute(next.Id,"hold");
                    await desk.Execute(next.Id,"release");
                });
                // Independent SQL contexts, each with verified membership and a scoped desk query.
                var sampleRooms=Enumerable.Range(1,200).Select(i=>new Room {
                    RoomType="Wing",RoomNo=$"P{i:000}",BedsCount=2,IsAvailable=1 }).ToArray();
                foreach(var room in sampleRooms) Stamp(room,first);
                await database.SaveChangesAsync();
                var wing=await database.AccommodationTypes.AsNoTracking().SingleAsync(t=>t.LegacyKey=="Wing" &&
                    EF.Property<Guid?>(t,"HotelId")==first.Id);
                foreach(var room in sampleRooms)
                    Stamp(new AccommodationUnit { TypeId=wing.Id, RoomId=room.Id, Number=room.RoomNo! },first);
                await database.SaveChangesAsync();
                var timings=new System.Collections.Concurrent.ConcurrentBag<double>();
                await Task.WhenAll(Enumerable.Range(0,8).Select(async clerk=>{
                    for(int run=0;run<5;run++)
                    {
                        var clock=System.Diagnostics.Stopwatch.StartNew();
                        await RequestAsync(member.Id,"/Reserve/Builder",async(db,_,_)=>{
                            var day=dates.AddDays(65+clerk+run);
                            var search=new DeskRequest(day,day.AddDays(3),4,[],0,"USD",[],2,wing.Id);
                            var result=(await DeskSearch.Load(db,search)).Recommend();
                            Assert.NotEmpty(result.Choices);
                            Assert.All(result.Choices,x=>Assert.Equal(2,x.Lines.Select(y=>y.Physical).Distinct().Count()));
                        });
                        timings.Add(clock.Elapsed.TotalMilliseconds);
                    }
                }));
                Assert.Equal(40,timings.Count);
                if(Environment.GetEnvironmentVariable("RUNNER_TEMP") is string temp && Environment.GetEnvironmentVariable("GITHUB_ACTIONS")=="true")
                {
                    var times=timings.Order().ToArray();
                    await File.WriteAllTextAsync(Path.Combine(temp,"keeper-search-sample.txt"),
                        $"LocalDB 200 extra rooms, 8 workers, 40 requests, ms p50={times[19]:F1} p95={times[37]:F1} max={times[39]:F1}");
                }
                database.UserClaims.Remove(grant);
                await database.SaveChangesAsync();
                await AssertDeniedAsync(member.Id, "/PropertySettings");
                await RequestAsync(member.Id,"/Reserve/Builder",async(db,_,_)=>{
                    await Assert.ThrowsAsync<PricingUnavailable>(()=>new DeskBooking(db).Decide(pending,line,"Occupancy","Approved","Denied"));
                });
                Assert.Equal("Other property name", (await database.SysPara.AsNoTracking()
                    .SingleAsync(row => row.Id == otherSetting.Id)).Value);

                async Task RunRateAsync(Guid? tenantId, Guid? hotelId, string currency, decimal rate)
                {
                    await using var job = provider.CreateAsyncScope();
                    var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["ExchangeRates:TenantId"] = tenantId?.ToString(),
                        ["ExchangeRates:HotelId"] = hotelId?.ToString()
                    }).Build();
                    await new PropertyRateJob(job.ServiceProvider.GetRequiredService<RazorPagesMovieContext>(), config)
                        .ApplyAsync(currency, rate);
                }
                await Assert.ThrowsAsync<InvalidOperationException>(() => RunRateAsync(null, null, "USD", 300));
                await Assert.ThrowsAsync<InvalidOperationException>(() => RunRateAsync(secondTenant.Id, first.Id, "USD", 300));
                await RunRateAsync(first.TenantId, first.Id, "USD", 300);
                await RunRateAsync(first.TenantId, first.Id, "LKR", 0.005m);
                Assert.Equal(0m, (await database.Room.AsNoTracking().SingleAsync(r => r.Id == firstRoom.Id)).Price);
                Assert.Equal(0.10m, (await database.Food.AsNoTracking().SingleAsync(r => r.Id == ownFood.Id)).PriceUSD);
                Assert.Equal(0m, (await database.Food.AsNoTracking().SingleAsync(r => r.Id == otherFood.Id)).PriceUSD);
                Assert.Equal("101", (await database.Room.AsNoTracking().SingleAsync(r => r.Id == otherRoom.Id)).RoomNo);
                Assert.Equal(2, await database.ExchangeRate.CountAsync());
                Assert.Equal(2, await database.ExchangeRate.CountAsync(r => EF.Property<Guid?>(r, "HotelId") == first.Id));
            }

            if(!legacySchema)
            {
                var recoveryHotel=new Hotel { TenantId=tenant.Id,Code="audit",Name="Audit",TimeZoneId="UTC" };
                var auditor=new ApplicationUser {TwoFactorEnabled=true,UserName="audit-manager",SecondaryUserId=902};
                database.AddRange(recoveryHotel,auditor);
                await database.SaveChangesAsync();
                var operatorId=auditor.Id;
                database.Add(new HotelMembership {UserId=operatorId,TenantId=tenant.Id,HotelId=recoveryHotel.Id,IsActive=true});
                database.UserClaims.Add(new IdentityUserClaim<string>{UserId=operatorId,ClaimType="hotel:manage",ClaimValue=recoveryHotel.Id.ToString("D")});
                var recoveryStay=Guest("Recovery fixture",DateTime.UtcNow.Date.AddDays(3));
                recoveryStay.validity=1;
                recoveryStay.status=ReservationLifecycle.Booked;
                Stamp(recoveryStay,recoveryHotel);
                var auditRoom=new Room { RoomNo="A01",RoomType="Test",PriceUSD=50,BedsCount=1,IsAvailable=1 };
                Stamp(auditRoom,recoveryHotel);
                var occupied=Guest("Audit night",DateTime.UtcNow.Date.AddDays(-1));
                occupied.status=ReservationLifecycle.CheckedIn;
                occupied.validity=1;
                Stamp(occupied,recoveryHotel);
                await database.SaveChangesAsync();
                Stamp(new RoomReservationcs {RoomId=auditRoom.Id,ResevationId=occupied.Id,Status=1,
                    CheckInDate=occupied.CheckInDate,CheckOutDate=occupied.ExpectedCheckOutDate,roomPrice=50},recoveryHotel);
                await database.SaveChangesAsync();
                MoneyRequest Command(string action,long version,decimal value) => new()
                {
                    RequestId=Guid.NewGuid(),TenantId=tenant.Id,HotelId=recoveryHotel.Id,Kind=action,
                    Currency="USD",Amount=value,Version=version,Memo="Synthetic recovery exercise"
                };
                async Task<string> Send(MoneyRequest command)
                {
                    string result="";
                    await RequestAsync(operatorId,"/Finance",async (db,_,_)=>
                        { result=await new FinancialDesk(db).Execute(command); });
                    return result;
                }
                async Task<List<JournalRow>> Journal()
                {
                    List<JournalRow> result=[];
                    await RequestAsync(operatorId,"/Finance",async (db,_,_)=>
                    {
                        var desk=new FinancialDesk(db);
                        await desk.Read();
                        result=desk.Rows;
                    });
                    return result;
                }
                await database.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT dbo.FinancialJournal(TenantId,HotelId,RequestId,Fingerprint,BusinessDate,Actor,Kind,Currency,Rate,Memo,Entries)
                    VALUES({tenant.Id},{recoveryHotel.Id},NEWID(),REPLICATE('0',64),DATEADD(day,-1,CONVERT(date,SYSUTCDATETIME())),
                        {operatorId},'Open','USD',1,'Synthetic prior day','[]')
                    """);
                var opening=Command("CarryForward",(await Journal()).Last().Id,100);
                opening.OpeningLines="-,Safe,100\n-,Opening equity,-100";
                await Send(opening);
                Assert.StartsWith("Already recorded",await Send(opening));
                Assert.Equal(100m,JournalRules.Net(await Journal(),"Safe"));
                await Send(Command("Float",(await Journal()).Last().Id,100));
                var spend=Command("Expense",(await Journal()).Last().Id,70);
                async Task Interrupt(MoneyRequest attempt)
                {
                    // Abort after INSERT in the disposable fixture. Retrying must not debit twice.
                    await database.Database.ExecuteSqlRawAsync("""
                        CREATE TRIGGER dbo.FailSyntheticPosting ON dbo.FinancialJournal AFTER INSERT AS
                        BEGIN
                            IF EXISTS(SELECT 1 FROM inserted WHERE Kind IN ('Expense','RefundDeposit','Close'))
                            BEGIN
                                THROW 51042, 'Injected posting failure', 1;
                            END
                        END
                        """);
                    try
                    {
                        var error=await Assert.ThrowsAsync<SqlException>(()=>Send(attempt));
                        Assert.Contains("Injected posting failure",error.Message);
                        Assert.Equal(attempt.Version,(await Journal()).Last().Id);
                    }
                    finally { await database.Database.ExecuteSqlRawAsync("DROP TRIGGER dbo.FailSyntheticPosting"); }
                }
                await Interrupt(spend);
                var replies=await Task.WhenAll(Send(spend),Send(spend));
                Assert.Single(replies,x=>x.StartsWith("Already recorded"));
                var ledger=await Journal();
                Assert.Single(ledger,x=>x.Kind=="Expense");
                Assert.Equal(30m,JournalRules.Net(ledger,"Cash"));
                await Assert.ThrowsAsync<FinanceError>(()=>Send(Command("Expense",spend.Version,10)));
                await Assert.ThrowsAsync<FinanceError>(()=>Send(Command("Expense",ledger.Last().Id,31)));
                var advance=Command("Deposit",ledger.Last().Id,15);
                advance.StayId=recoveryStay.Id;
                await Send(advance);
                var refund=Command("RefundDeposit",(await Journal()).Last().Id,15);
                refund.StayId=recoveryStay.Id;
                refund.Original=(await Journal()).Last().Id;
                await Interrupt(refund);
                await Send(refund);
                Assert.StartsWith("Already recorded",await Send(refund));
                Assert.Equal(0m,JournalRules.Net(await Journal(),"Deposit"));
                async Task<bool> AutomaticClose(MoneyRequest request)
                {
                    var success=false;
                    await RequestAsync(operatorId,"/Finance",async (db,http,_)=>{
                        var page=new RazorPagesMovie.Pages.FinanceModel(db,null!) {
                            Entry=request,PageContext=new PageContext {
                                HttpContext=http,ViewData=new ViewDataDictionary(new EmptyModelMetadataProvider(),new ModelStateDictionary())
                            }
                        };
                        var response=Assert.IsType<JsonResult>(await page.OnPostAsync(autoClose:true));
                        success=System.Text.Json.JsonSerializer.SerializeToElement(response.Value).GetProperty("closed").GetBoolean();
                    });
                    return success;
                }
                var pendingDay=Command("Close",(await Journal()).Last().Id,0);
                pendingDay.ExpectedDay=(await Journal()).First().BusinessDate;
                Assert.False(await AutomaticClose(pendingDay)); // Never invent a closing cash count.
                var unattended=new Hotel { TenantId=secondTenant.Id,Code="auto",Name="Scheduled",TimeZoneId="UTC" };
                database.Add(unattended);
                await database.SaveChangesAsync();
                Stamp(new Room { RoomNo="S01",RoomType="Test",PriceUSD=50,BedsCount=1,IsAvailable=1 },unattended);
                await database.SaveChangesAsync();
                await database.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT dbo.FinancialJournal(TenantId,HotelId,RequestId,Fingerprint,BusinessDate,Actor,Kind,Currency,Rate,Memo,Entries)
                    VALUES({secondTenant.Id},{unattended.Id},NEWID(),REPLICATE('0',64),DATEADD(day,-1,CONVERT(date,SYSUTCDATETIME())),
                        {"fixture"},'Open','USD',1,'Synthetic prior day','[]')
                    """);
                var autoDesk=new Hotel { TenantId=secondTenant.Id,Code="auto-drawer",Name="Overnight drawer",TimeZoneId="UTC" };
                database.Add(autoDesk);
                await database.SaveChangesAsync();
                Stamp(new Room { RoomNo="S02",RoomType="Test",PriceUSD=50,BedsCount=1,IsAvailable=1 },autoDesk);
                await database.SaveChangesAsync();
                var shiftPolicy=System.Text.Json.JsonSerializer.Serialize(new StaffDirectory{AutomaticShifts=true});
                await database.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT dbo.StaffControl(TenantId,HotelId,Revision,Document) VALUES({secondTenant.Id},{autoDesk.Id},1,{shiftPolicy});
                    INSERT dbo.FinancialJournal(TenantId,HotelId,RequestId,Fingerprint,BusinessDate,Actor,Kind,Currency,Rate,Memo,Entries)
                    VALUES({secondTenant.Id},{autoDesk.Id},NEWID(),REPLICATE('0',64),DATEADD(day,-2,CONVERT(date,SYSUTCDATETIME())),
                        {"fixture"},'Open','USD',1,'Prior day','[]'),
                        ({secondTenant.Id},{autoDesk.Id},NEWID(),REPLICATE('0',64),DATEADD(day,-2,CONVERT(date,SYSUTCDATETIME())),
                        {"fixture"},'Float','USD',1,'Uncounted drawer','[]')
                    """);
                var liveStay=Guest("Open audit advance",DateTime.UtcNow.Date.AddDays(2));
                liveStay.validity=1;
                liveStay.status=ReservationLifecycle.Booked;
                Stamp(liveStay,autoDesk);
                await database.SaveChangesAsync();
                var receipt=new MoneyRequest {Kind="Deposit",TenantId=secondTenant.Id,HotelId=autoDesk.Id,
                    RequestId=Guid.NewGuid(),StayId=liveStay.Id,Currency="USD",Amount=15,
                    ExpectedDay=DateTime.UtcNow.Date,Memo="Current day during catch-up"};
                async Task VerifyPayment(bool replay)
                {
                    await using var services=provider.CreateAsyncScope();
                    var cashier=services.ServiceProvider.GetRequiredService<RazorPagesMovieContext>();
                    await cashier.BindJobAsync(secondTenant.Id,autoDesk.Id,default);
                    cashier.Actor=operatorId;
                    cashier.Access=StaffAccess.Manager;
                    var desk=new FinancialDesk(cashier);
                    await desk.Read(invoiceStay:liveStay.Id);
                    Assert.Equal(DateTime.UtcNow.Date,desk.Day);
                    Assert.Equal(DateTime.UtcNow.Date.AddDays(replay?0:-2),desk.AuditDate);
                    if(!replay)receipt.Version=desk.Version;
                    else Assert.True(desk.ShiftOpen("USD"));
                    var result=await desk.Execute(receipt);
                    if(replay)Assert.StartsWith("Already recorded",result);
                    await desk.Read(invoiceStay:liveStay.Id);
                    var posted=Assert.Single(desk.Rows.Where(x=>x.Kind=="Deposit"));
                    Assert.Equal(DateTime.UtcNow.Date,posted.BusinessDate);
                    Assert.Equal(15m,JournalRules.Net([posted],"Cash"));
                }
                await VerifyPayment(false);
                var worker=new NightAuditWorker(provider.GetRequiredService<IServiceScopeFactory>(),NullLogger<NightAuditWorker>.Instance);
                await Task.WhenAll(worker.Sweep(default),worker.Sweep(default));
                await worker.Sweep(default);
                await VerifyPayment(true);
                var closes=await database.Database.SqlQuery<string>($"""
                    SELECT Kind AS [Value] FROM dbo.FinancialJournal WHERE TenantId={secondTenant.Id} AND HotelId={autoDesk.Id}
                        AND Kind IN ('Close','Count')
                    """).ToListAsync();
                Assert.Equal(new[]{"Close","Close"},closes);
                Assert.Equal(1,await database.Database.SqlQuery<int>($"""
                    SELECT COUNT(*) AS [Value] FROM dbo.FinancialJournal WHERE TenantId={secondTenant.Id}
                        AND HotelId={unattended.Id} AND Kind='Close' AND Actor='system:night-audit'
                    """).SingleAsync());
                Assert.DoesNotContain(await Journal(),x=>x.Kind=="Close");
                await Send(Command("Count",(await Journal()).Last().Id,30));
                await Send(Command("Reconcile",(await Journal()).Last().Id,29));
                await Assert.ThrowsAsync<FinanceError>(async ()=>await Send(Command("Close",(await Journal()).Last().Id,0)));
                Assert.DoesNotContain(await Journal(),x=>x.Kind=="Night");
                await Send(Command("Reconcile",(await Journal()).Last().Id,30));
                var close=Command("Close",(await Journal()).Last().Id,0);
                close.RoomsAvailable=close.RoomsOccupied=close.RoomsSold=0;
                close.BedsAvailable=close.BedsOccupied=close.BedsSold=0;
                await Interrupt(close);
                Assert.DoesNotContain(await Journal(),x=>x.Kind=="Night");
                var automatic=Command("Close",close.Version,0);
                automatic.ExpectedDay=pendingDay.ExpectedDay;
                automatic.Memo="Automatic night audit";
                Assert.False(await AutomaticClose(pendingDay)); // stale version
                Assert.True(await AutomaticClose(automatic));
                Assert.False(await AutomaticClose(automatic)); // no second day
                Assert.StartsWith("Already recorded",await Send(automatic));
                var closed=Assert.Single((await Journal()),x=>x.Kind=="Close");
                var metrics=System.Text.Json.JsonSerializer.Deserialize<CloseSummary>(closed.Statistics!)!;
                Assert.Equal(50m,metrics.Rooms.Revenue);
                Assert.Equal(1,metrics.Rooms.Sold);
                Assert.Single((await Journal()),x=>x.Kind=="Night");
                Assert.Single((await Journal()),x=>x.Kind=="RefundDeposit");
                Assert.Equal(0m,JournalRules.Net(await Journal(),"Variance"));
                var checkout=Guest("Concurrent invoice",DateTime.UtcNow.Date);
                checkout.RealCheckOutDate=DateTime.UtcNow.Date;
                checkout.SelectedCurrency="LKR";
                checkout.status=ReservationLifecycle.CheckedOut;
                checkout.validity=1;
                Stamp(checkout,recoveryHotel);
                await database.SaveChangesAsync();
                Stamp(new Bill { InvoiceNo=checkout.Id,Category="1",ItemPrice=10,ItemQty=1,tranStatus=1 },recoveryHotel);
                Stamp(new Bill { InvoiceNo=checkout.Id,Category="2",BillingItem="Test tea",ItemPrice=5,ItemQty=1,tranStatus=1 },recoveryHotel);
                Stamp(new Bill { InvoiceNo=checkout.Id,Category="1",ItemPrice=99,ItemQty=1,tranStatus=0 },recoveryHotel);
                await database.SaveChangesAsync();
                async Task<string?> FinalizeOnce()
                {
                    string? result=null;
                    await RequestAsync(operatorId,"/Billing/Index",async (db,_,_)=>
                    {
                        result=await new ReservationLifecycle(db).ApplyAsync(checkout.Id,ReservationAction.Finalize);
                    });
                    return result;
                }
                Assert.NotNull(await FinalizeOnce());
                Assert.DoesNotContain(await Journal(),x=>x.Kind=="Invoice" && x.StayId==checkout.Id);
                Assert.Equal(ReservationLifecycle.CheckedOut,await database.Reservations.AsNoTracking()
                    .Where(x=>x.Id==checkout.Id).Select(x=>x.status).SingleAsync());
                var fxRate=Command("Rate",(await Journal()).Last().Id,0);
                fxRate.Currency="LKR";
                fxRate.Rate=0.00325m;
                await Send(fxRate);
                var foreignShift=Command("Float",(await Journal()).Last().Id,0);
                foreignShift.Currency="LKR";
                await Send(foreignShift);
                var deposit=Command("Deposit",(await Journal()).Last().Id,4);
                deposit.Currency="LKR";
                deposit.Tender="Card";
                deposit.StayId=checkout.Id;
                await Send(deposit);
                Assert.StartsWith("Already recorded",await Send(deposit));
                Assert.Contains("11.00",await FinalizeOnce());
                await RequestAsync(operatorId,"/Billing/Index",async (db,http,_)=>{
                    var desk=new FinancialDesk(db);
                    await desk.LoadPayments(checkout.Id);
                    var tea=await db.BillingTransactions.SingleAsync(b=>b.InvoiceNo==checkout.Id && b.Category=="2");
                    var page=new RazorPagesMovie.Pages.Billing.IndexModel(db,new ReservationService(db),
                        new BillingTransactionService(db),NullLogger<RazorPagesMovie.Pages.Billing.IndexModel>.Instance,
                        null!,null!,null!) {
                        PageContext=new PageContext {HttpContext=http,
                            ViewData=new ViewDataDictionary(new EmptyModelMetadataProvider(),new ModelStateDictionary())},
                        Reservation=checkout,
                        Collection=new() { Tenant=tenant.Id,Hotel=recoveryHotel.Id,Token=Guid.NewGuid(),Version=desk.PaymentVersion,
                            Currency="LKR",Method="Card",Expected=5,Day=desk.Day }
                    };
                    await page.OnPostAsync(0,0,tea.Id);
                    await desk.LoadPayments(checkout.Id);
                    Assert.Equal(5m,new PaymentStatement(desk,checkout,15m).ItemPaid(tea.Id));
                });
                Assert.Contains("6.00",await FinalizeOnce());
                var balanceReceipt=Command("Deposit",(await Journal()).Last().Id,6);
                balanceReceipt.Currency="LKR";
                balanceReceipt.Tender="Card";
                balanceReceipt.StayId=checkout.Id;
                await Send(balanceReceipt);
                var outcomes=await Task.WhenAll(FinalizeOnce(),FinalizeOnce());
                Assert.Single(outcomes,x=>x==null);
                Assert.Single((await Journal()),x=>x.Kind=="Invoice" && x.StayId==checkout.Id);
                async Task<MoneyRequest> Foreign(string kind,decimal amount)
                {
                    var action=Command(kind,(await Journal()).Last().Id,amount);
                    action.Currency="LKR";
                    if(kind is "Pay" or "Refund") action.StayId=checkout.Id;
                    action.Tender="Card";
                    return action;
                }
                var settled=(await Journal()).Where(x=>x.StayId==checkout.Id).ToList();
                Assert.Single(settled,x=>x.Kind=="Apply");
                Assert.All(FinancialDesk.JournalReceipts(settled),r=>Assert.StartsWith("Payment",r.Label));
                Assert.Equal(0m,JournalRules.Net(settled,"Deposit"));
                Assert.Equal(0m,JournalRules.Net(settled,"Guest"));
                await Assert.ThrowsAsync<FinanceError>(async ()=>{await Send(await Foreign("Pay",11));});
                var partial=await Foreign("Refund",5);
                partial.Window="Auto";
                partial.Original=settled.Single(x=>x.RequestId==balanceReceipt.RequestId).Id;
                await Send(partial);
                Assert.StartsWith("Already recorded",await Send(partial));
                var afterRefund=(await Journal()).Where(x=>x.StayId==checkout.Id).ToList();
                Assert.Equal(5m,JournalRules.Net(afterRefund,"Guest"));
                Assert.Equal(10m,JournalRules.Net(afterRefund,"Card"));
                await Send(await Foreign("Count",0));
                await RequestAsync(operatorId,"/Finance",async (db,_,_)=>
                {
                    var report=new FinancialDesk(db);
                    await report.Read();
                    var movements=await report.Balances(report.Day);
                    var card=Assert.Single(movements,x=>x.Currency=="LKR" && x.Method=="Card");
                    Assert.Equal(0m,card.Opening);
                    Assert.Equal(10m,card.Change);
                });

                await RequestAsync(operatorId,"/Reports",async (db,http,_)=>
                {
                    var hms=new RazorPagesMovie.Pages.ReportsModel(db){PageContext=new PageContext{HttpContext=http}};
                    Assert.IsType<PageResult>(await hms.OnGetAsync(null,null,default));
                    var total=Assert.Single(hms.Totals);
                    Assert.Equal(15m,total.Total);
                    Assert.Equal(10m,total.Food);
                    Assert.Equal(5m,total.Drinks);
                    Assert.Equal(0m,total.Room);
                });
                await RequestAsync(operatorId,"/Transactions",async (db,http,_)=>
                {
                    var view=new RazorPagesMovie.Pages.TransactionsModel(db){PageContext=new PageContext{HttpContext=http}};
                    Assert.IsType<PageResult>(await view.OnGetAsync(null,null,"Beverages"));
                    Assert.Equal(5m,Assert.Single(view.Lines).Value);
                    Assert.Equal(10m,Assert.Single(view.Totals,t=>t.Category=="Food").Value);
                    Assert.Equal(-5m,Assert.Single(view.Totals,t=>t.Category=="Refunds").Value);
                });

                // An independent hotel can pause while the first ledger stays active.
                var managerId=await database.Users.Where(u=>u.UserName=="hold-manager").Select(u=>u.Id).SingleAsync();
                var standalone=Guest("Standalone billing",DateTime.UtcNow.Date);
                standalone.SelectedCurrency="LKR";
                standalone.status=ReservationLifecycle.CheckedOut;
                standalone.validity=1;
                Stamp(standalone,first);
                await database.SaveChangesAsync();
                Stamp(new Bill {InvoiceNo=standalone.Id,ItemPrice=25,ItemQty=1,tranStatus=1},first);
                await database.SaveChangesAsync();
                await RequestAsync(managerId,"/Finance",async (db,_,_)=>
                {
                    var book=new FinancialDesk(db);
                    await book.Read();
                    Assert.Empty(book.Rows);
                    var start=Command("Open",0,0);
                    start.HotelId=first.Id;
                    await Assert.ThrowsAsync<FinanceError>(()=>book.Execute(start));
                    await book.Execute(start,allowOpening:true);
                    await book.Read();
                    var pause=Command("Pause",book.Version,0);
                    await Assert.ThrowsAsync<FinanceError>(()=>book.Execute(pause));
                    pause.HotelId=first.Id;
                    await book.Execute(pause);
                    Assert.StartsWith("Already recorded",await book.Execute(pause));
                });
                await RequestAsync(managerId,"/Transactions",async (db,http,_)=>
                {
                    var view=new RazorPagesMovie.Pages.TransactionsModel(db){PageContext=new PageContext{HttpContext=http}};
                    await view.OnGetAsync(null,null,null);
                    Assert.Empty(view.Lines);
                });
                await RequestAsync(managerId,"/Billing/Index",async (db,_,_)=>
                {
                    Assert.NotNull(await new ReservationLifecycle(db).ApplyAsync(standalone.Id,ReservationAction.Finalize));
                    var desk=new FinancialDesk(db);
                    await desk.LoadPayments(standalone.Id);
                    var tender=Command("Deposit",desk.PaymentVersion,25);
                    tender.Currency="LKR";
                    tender.HotelId=first.Id;
                    tender.StayId=standalone.Id;
                    await desk.Execute(tender);
                    Assert.Null(await new ReservationLifecycle(db).ApplyAsync(standalone.Id,ReservationAction.Finalize));
                    var saved=await db.Reservations.AsNoTracking().SingleAsync(r=>r.Id==standalone.Id);
                    Assert.Equal(ReservationLifecycle.Finalized,saved.status);
                    Assert.Equal(25m,saved.TotalFinalAmount);
                });
                await RequestAsync(managerId,"/Finance",async (db,_,_)=>
                {
                    var book=new FinancialDesk(db);
                    await book.Read();
                    Assert.True(book.IsPaused);
                    await book.LoadPayments(standalone.Id);
                    var payment=Command("Refund",book.PaymentVersion,20);
                    payment.Original=Assert.Single(book.Receipts).Id;
                    payment.Currency="LKR";
                    payment.HotelId=first.Id;
                    payment.StayId=otherStay.Id;
                    await Assert.ThrowsAsync<FinanceError>(()=>book.Execute(payment));
                    payment.StayId=standalone.Id;
                    payment.HotelId=other.Id;
                    await Assert.ThrowsAsync<FinanceError>(()=>book.Execute(payment));
                    payment.HotelId=first.Id;
                    await book.Execute(payment);
                    Assert.StartsWith("Already recorded",await book.Execute(payment));
                    payment.Amount=1;
                    await Assert.ThrowsAsync<FinanceError>(()=>book.Execute(payment));
                    payment.RequestId=Guid.NewGuid();
                    await Assert.ThrowsAsync<FinanceError>(()=>book.Execute(payment)); // stale version
                    await book.LoadPayments(standalone.Id);
                    Assert.Single(book.Receipts,x=>x.Amount>0);
                    payment.Version=book.PaymentVersion;
                    payment.Amount=21;
                    await Assert.ThrowsAsync<FinanceError>(()=>book.Execute(payment));
                    payment.Kind="Pay";
                    payment.Amount=9;
                    payment.Original=null;
                    payment.Tender="Invalid";
                    await Assert.ThrowsAsync<FinanceError>(()=>book.Execute(payment));
                    payment.Tender="Cash";
                    await book.Execute(payment);
                    await book.LoadPayments(standalone.Id);
                    Assert.Equal(11m,new PaymentStatement(book,standalone,25).Due);
                    Assert.Empty(await book.Balances(book.Day));
                    var resume=Command("Resume",book.Version,0);
                    resume.HotelId=first.Id;
                    await Assert.ThrowsAsync<FinanceError>(()=>book.Execute(resume));
                    await book.Execute(resume,allowOpening:true);
                    await book.Read();
                    Assert.False(book.IsPaused);
                    Assert.DoesNotContain(book.Rows,x=>x.Kind=="Invoice");
                });
                await RequestAsync(operatorId,"/Finance",async (db,_,_)=>
                {
                    var otherDesk=new FinancialDesk(db);
                    await otherDesk.LoadPayments(standalone.Id);
                    Assert.Empty(otherDesk.Receipts);
                });
                Assert.DoesNotContain(await Journal(),x=>x.Kind is "Pause" or "Resume");
                var oldBooking=Guest("Transfer source",DateTime.UtcNow.Date.AddDays(60));
                var newBooking=Guest("Transfer target",DateTime.UtcNow.Date.AddDays(63));
                oldBooking.validity=newBooking.validity=1;
                oldBooking.status=newBooking.status=ReservationLifecycle.Booked;
                Stamp(oldBooking,first);
                Stamp(newBooking,first);
                await database.SaveChangesAsync();
                await RequestAsync(managerId,"/Finance",async (db,_,_)=>
                {
                    var people=new GuestDirectory(db);
                    var guestId=(await people.Save(new GuestDirectory.Card {FullName="Transfer Person",Contact="move@example.invalid"},true))!.Value;
                    Assert.True(await people.Register(guestId,1,oldBooking.Id,1));
                    var desk=new FinancialDesk(db);
                    await desk.Read();
                    var pauseForTransfer=Command("Pause",desk.Version,0);
                    pauseForTransfer.HotelId=first.Id;
                    await desk.Execute(pauseForTransfer);
                    await desk.LoadPayments(oldBooking.Id);
                    Assert.True(desk.Standalone);
                    var cmd=Command("Deposit",desk.PaymentVersion,30);
                    cmd.HotelId=first.Id;
                    cmd.StayId=oldBooking.Id;
                    await desk.Execute(cmd);
                    await desk.LoadPayments(oldBooking.Id);
                    var receipt=Assert.Single(desk.Receipts);
                    var version=desk.PaymentVersion;
                    var cancelled=await db.Reservations.SingleAsync(x=>x.Id==oldBooking.Id);
                    cancelled.validity=2;
                    await db.SaveChangesAsync();
                    Task Move()=>desk.ReassignReceipt(oldBooking.Id,newBooking.Id,receipt.Id,version,Guid.NewGuid());
                    await Assert.ThrowsAsync<FinanceError>(Move);
                    Assert.True(await people.Register(guestId,1,newBooking.Id,1));
                    await Move();
                    await Assert.ThrowsAsync<FinanceError>(Move);
                    await desk.LoadPayments(oldBooking.Id);
                    Assert.Equal(0m,desk.Receipts.Sum(x=>x.Amount));
                    await desk.LoadPayments(newBooking.Id);
                    Assert.Equal(30m,desk.Receipts.Sum(x=>x.Amount));
                    var refund=Command("RefundDeposit",desk.PaymentVersion,10);
                    refund.HotelId=first.Id;
                    refund.StayId=newBooking.Id;
                    refund.Original=receipt.Id;
                    await desk.Execute(refund);
                    await desk.LoadPayments(newBooking.Id);
                    Assert.Equal(20m,desk.Receipts.Sum(x=>x.Amount));
                    await desk.LoadPayments(oldBooking.Id);
                    Assert.Equal(0m,desk.Receipts.Sum(x=>x.Amount));
                });
            }

            database.Add(new HotelMembership
            {
                UserId = member.Id, TenantId = tenant.Id, HotelId = other.Id, IsActive = true
            });
            await database.SaveChangesAsync();
            await AssertDeniedAsync(member.Id, "/Reserve/Index");
            var memberships = database.Set<HotelMembership>().Where(row => row.UserId == member.Id);
            await memberships.ExecuteUpdateAsync(update => update.SetProperty(row => row.IsActive, false));
            await AssertDeniedAsync(member.Id, "/Reserve/Index");
        }
        finally
        {
            await database.Database.EnsureDeletedAsync();
        }

        void Stamp(object entity, Hotel hotel)
        {
            var entry = database.Add(entity);
            entry.Property("TenantId").CurrentValue = hotel.TenantId;
            entry.Property("HotelId").CurrentValue = hotel.Id;
        }

        static DefaultHttpContext Http(string userId, string path, int roomId)
        {
            var http = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId)], "test"))
            };
            http.Request.RouteValues["page"] = path;
            http.Request.Form = new FormCollection(new Dictionary<string, StringValues>
            {
                ["checkInDate"] = "2035-05-10", ["checkOutDate"] = "2035-05-12", [$"preview-USD-{roomId}"] = "100", ["SelectedRoomIds"] = roomId.ToString()
            });
            return http;
        }
    }

    private static bool Success(IActionResult result)
    {
        var payload = Assert.IsType<JsonResult>(result).Value;
        Assert.NotNull(payload);
        return Assert.IsType<bool>(payload.GetType().GetProperty("success")?.GetValue(payload));
    }

    private static Reservations Guest(string name, DateTime start) => new()
    {
        CustomerName = name, NIN = "SCOPE-001", Address = "Example", Country = "Example",
        Mobile = "+1 202-555-0100", SelectedCurrency = "USD", GuestCount = 1, CheckInDate = start, ExpectedCheckOutDate = start.AddDays(2)
    };
}
