using RazorPagesMovie.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using System.Security.Claims;
using Xunit;

namespace HotelManagementSystem.Tests;

public sealed class StaffStoreTests
{
    [Fact]
    public void VoucherReviewRequiresBothCreateAndExternalPriceRights()
    {
        bool Allowed(params string[] denied) => new HotelRights(new StaffDirectory(),
            new StaffProfile("Manager",[],denied),false,DateTime.UtcNow,12)
            .Handler("/Reserve/Create","OnPostVoucherAsync",false);
        Assert.True(Allowed());
        Assert.False(Allowed("price.external"));
        Assert.False(Allowed("create"));
    }

    [Phase05LocalDbFact]
    public async Task StaffPilotRequiresAnMfaOwnerBoundToEachHotel()
    {
        var sql=new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable(LocalSqlServerFactAttribute.ConnectionVariable))
        {InitialCatalog=$"HotelPhase05Tenancy_{Guid.NewGuid():N}",Pooling=false};
        var options=new DbContextOptionsBuilder<RazorPagesMovieContext>().UseSqlServer(sql.ConnectionString).Options;
        await using var db=new RazorPagesMovieContext(options);
        try{
            await db.Database.MigrateAsync();
            var tenant=new Tenant{Code="pilot",Name="Synthetic"};
            var owner=new ApplicationUser{UserName="owner",SecondaryUserId=1,TwoFactorEnabled=false};
            db.AddRange(tenant,owner);
            await db.SaveChangesAsync();
            var hotel=new Hotel{TenantId=tenant.Id,Code="A",Name="A",TimeZoneId="UTC"};
            db.Add(hotel);
            await db.SaveChangesAsync();
            db.Add(new HotelMembership{TenantId=tenant.Id,HotelId=hotel.Id,UserId=owner.Id,IsActive=true});
            db.UserClaims.Add(new IdentityUserClaim<string>{UserId=owner.Id,ClaimType="hotel:owner",ClaimValue=hotel.Id.ToString("D")});
            await db.SaveChangesAsync();
            await Assert.ThrowsAsync<InvalidOperationException>(()=>StaffProduction.CheckDirectory(db));
            owner.TwoFactorEnabled=true;
            await db.SaveChangesAsync();
            await StaffProduction.CheckDirectory(db);
            var other=new Hotel{TenantId=tenant.Id,Code="B",Name="B",TimeZoneId="UTC"};
            db.Add(other);
            await db.SaveChangesAsync();
            await Assert.ThrowsAsync<InvalidOperationException>(()=>StaffProduction.CheckDirectory(db));
            db.Add(new HotelMembership{TenantId=tenant.Id,HotelId=other.Id,UserId=owner.Id,IsActive=true});
            db.UserClaims.Add(new IdentityUserClaim<string>{UserId=owner.Id,ClaimType="hotel:owner",ClaimValue=other.Id.ToString("D")});
            await db.SaveChangesAsync();
            await Assert.ThrowsAsync<InvalidOperationException>(()=>StaffProduction.CheckDirectory(db));
        }finally{await db.Database.EnsureDeletedAsync();}
    }

    [Phase05LocalDbFact]
    public async Task PropertySessionAndIndependentApproval()
    {
        var sql=new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable(LocalSqlServerFactAttribute.ConnectionVariable))
        {InitialCatalog=$"HotelPhase05Tenancy_{Guid.NewGuid():N}",Pooling=false};
        var options=new DbContextOptionsBuilder<RazorPagesMovieContext>().UseSqlServer(sql.ConnectionString).Options;
        await using var db=new RazorPagesMovieContext(options);
        await using var services=new ServiceCollection().AddSingleton<IConfiguration>(new ConfigurationBuilder().Build()).BuildServiceProvider();
        var tenant=new Tenant{Code="team",Name="Synthetic"};
        var foreign=new Tenant{Code="outside",Name="Outside"};
        var owner=new ApplicationUser{UserName="owner",SecondaryUserId=1,TwoFactorEnabled=true};
        var desk=new ApplicationUser{UserName="desk",SecondaryUserId=2,TwoFactorEnabled=true};
        var session=Guid.NewGuid();
        async Task<int> Send(ApplicationUser user, string path,Func<StaffStore,Task>? work=null)
        {
            await using var context=new RazorPagesMovieContext(options);
            var http=new DefaultHttpContext{RequestServices=services,User=new ClaimsPrincipal(new ClaimsIdentity(new[]{
                new Claim(ClaimTypes.NameIdentifier,user.Id),new Claim("amr","mfa"),
                new Claim("keeper.session",user==desk?session.ToString():Guid.NewGuid().ToString())},"test"))};
            http.Request.RouteValues["page"]=path;
            http.Request.Method="GET";
            await new PropertyReservationScopeMiddleware(async _=>{
                if(work==null)return;
                await using var tx=await context.Database.BeginTransactionAsync();
                var store=new StaffStore(context);
                await store.Load(true);
                await work(store);
                await tx.CommitAsync();
            }).InvokeAsync(http,context);
            return http.Response.StatusCode;
        }
        try
        {
            await db.Database.MigrateAsync();
            db.AddRange(tenant,foreign,owner,desk);
            await db.SaveChangesAsync();
            var hotel=new Hotel{TenantId=tenant.Id,Code="A",Name="A",TimeZoneId="UTC"};
            var other=new Hotel{TenantId=tenant.Id,Code="B",Name="B",TimeZoneId="UTC"};
            var outside=new Hotel{TenantId=foreign.Id,Code="C",Name="C",TimeZoneId="UTC"};
            db.AddRange(hotel,other,outside);
            await db.SaveChangesAsync();
            foreach(var u in new[]{owner,desk})db.Add(new HotelMembership{TenantId=tenant.Id,HotelId=hotel.Id,UserId=u.Id,IsActive=true});
            foreach(var h in new[]{other,outside})db.UserClaims.Add(new IdentityUserClaim<string>{UserId=desk.Id,ClaimType="hotel:owner",ClaimValue=h.Id.ToString("D")});
            db.UserClaims.Add(new IdentityUserClaim<string>{UserId=owner.Id,ClaimType="hotel:owner",ClaimValue=hotel.Id.ToString("D")});
            await db.SaveChangesAsync();
            Assert.Equal(403,await Send(desk,"/Staff"));
            async Task<RazorPagesMovieContext> Expenses(Hotel property){
                var ctx=new RazorPagesMovieContext(options);
                await ctx.BindJobAsync(property.TenantId,property.Id,CancellationToken.None);
                ctx.Actor=owner.Id;
                ctx.Staff=new StaffStore(ctx);
                return ctx;
            }
            await using(var training=await Expenses(hotel))
            await using(var foreignHotel=await Expenses(other)) {
                training.Access=StaffAccess.Manager;
                await training.Staff!.Load();
                training.Rights=await training.Staff.Resolve(owner.Id);
                await TestStayVoidTests.Exercise(training,foreignHotel);
            }
            await using(var left=await Expenses(hotel))
            await using(var right=await Expenses(hotel))
            await using(var second=await Expenses(other)){
                left.Access=StaffAccess.Manager;
                await left.Staff!.Load();
                left.Rights=await left.Staff.Resolve(owner.Id);
                var partner=new ThirdPartyHandlers {CompanyName="Test Travel",Address="Example",
                    ContactNo="1234567890",Email="test@example.invalid"};
                var category=new AccommodationType {Code="EX",LegacyKey="Example",Adults=2};
                left.AddRange(partner,category);
                await left.SaveChangesAsync();
                var voucher=new RazorPagesMovie.Pages.Reserve.CreateModel(left,new ReservationService(left),null!) {
                    PageContext=new Microsoft.AspNetCore.Mvc.RazorPages.PageContext {HttpContext=new DefaultHttpContext()}};
                var result=await voucher.OnPostVoucherAsync(hotel.Id,partner.Id,"TEST","Twin","Breakfast",
                    null,null,2,category.Id,"BB",left.Staff.Version,true);
                Assert.IsType<Microsoft.AspNetCore.Mvc.JsonResult>(result);
                await right.Staff!.Load();
                await second.Staff!.Load();
                Assert.Equal(category.Id,Assert.Single(right.Staff.State.VoucherRules).Category);
                Assert.Empty(second.Staff.State.VoucherRules);
                var a=new ExpenseStore(left);
                var b=new ExpenseStore(right);
                var c=new ExpenseStore(second);
                var command=Guid.NewGuid();
                var start=DateTime.UtcNow.Date;
                var template=new CostInput("Monthly","Rent","Rent",Amount:500,Date:start);
                await Task.WhenAll(a.Save(command,0,template,null),b.Save(command,0,template,null));
                await Task.WhenAll(a.Generate(),b.Generate());
                var ledger=await a.Load();
                var row=Assert.Single(ledger.Bills);
                Assert.Equal(2,ledger.History.Count);
                var payment=new CostInput("Pay","Test",Amount:320,Target:row.Key,Method:"Bank");
                async Task<bool> Pay(ExpenseStore connection){
                    try{await connection.Save(Guid.NewGuid(),2,payment,new byte[]{255,216,255,0});return true;}
                    catch(AccessConflict){return false;}
                }
                var results=await Task.WhenAll(Pay(a),Pay(b));
                Assert.Single(results.Where(ok=>ok));
                var latest=await b.Load();
                Assert.Equal(180,latest.Bills[row.Key].Balance);
                Assert.NotNull(await b.File(latest.History.Last().Id));
                Assert.Null(await c.File(latest.History.Last().Id));
                Assert.Empty((await c.Load()).History);
                var stock=new StockStore(left);
                var parallel=new StockStore(right);
                var isolated=new StockStore(second);
                var item=Guid.NewGuid();
                var input=new StockInput("Item","Rice","Food","kg");
                await Task.WhenAll(stock.Save(item,0,input),parallel.Save(item,0,input));
                Assert.Single((await stock.Load()).Products);
                Assert.Empty((await isolated.Load()).Products);
                await Assert.ThrowsAsync<AccessConflict>(()=>isolated.Save(Guid.NewGuid(),0,input));
                await a.Save(Guid.NewGuid(),3,new("Supplier","Rice supplier"),null);
                var invoice=Guid.NewGuid();
                await a.Save(invoice,4,new("Bill","Rice","Food","Rice supplier",Amount:10,Date:start),null);
                var order=Guid.NewGuid();
                await stock.Save(order,1,new("Order",Supplier:"Rice supplier",Target:item,Quantity:1,Price:10,Currency:"LKR"));
                var lot=Guid.NewGuid();
                await stock.Save(lot,2,new("Receive",Target:order,Quantity:1,Bill:invoice,Note:"Fixture"));
                await Assert.ThrowsAsync<AccessConflict>(()=>a.Save(Guid.NewGuid(),5,new("Reverse","Correction",Target:invoice),null));
                async Task<bool> Issue(StockStore store){
                    try{await store.Save(Guid.NewGuid(),3,new("Issue",Target:lot,Location:"Main store",Quantity:1,Note:"Kitchen"));return true;}
                    catch(AccessConflict){return false;}
                }
                Assert.Single((await Task.WhenAll(Issue(stock),Issue(parallel))).Where(ok=>ok));
                Assert.Empty((await stock.Load()).Active);
                Assert.Empty((await isolated.Load()).History);
                await left.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT dbo.FinancialJournal(TenantId,HotelId,RequestId,Fingerprint,BusinessDate,Actor,Kind,Currency,Rate,Memo,Entries)
                    VALUES({tenant.Id},{hotel.Id},{Guid.NewGuid()},REPLICATE('a',64),{start},{owner.Id},'Open','LKR',1,'','[]')
                    """);
                var next=Guid.NewGuid();
                await stock.Save(next,4,new("Order",Supplier:"Rice supplier",Target:item,Quantity:4,Price:10,Currency:"LKR"));
                var delivery=new StockInput("Receive",Target:next,Quantity:2,Note:"Delivery");
                var request=new DeliveryBill("AUTO-01",start,ExpenseCategory:"Food",InvoiceTotal:40,Settlement:"Partial",PaidNow:15,Tender:"Bank");
                await Assert.ThrowsAsync<AccessConflict>(()=>stock.Save(Guid.NewGuid(),5,delivery,request with{Tender="Petty cash"}));
                Assert.Equal(5,(await a.Load()).History.Count);
                var nonce=Guid.NewGuid();
                await Task.WhenAll(stock.Save(nonce,5,delivery,request),parallel.Save(nonce,5,delivery,request));
                var linked=(await stock.Load()).Lots[nonce].Input.Bill;
                Assert.Equal(25,(await a.Load()).Bills[linked].Balance);
                await Assert.ThrowsAsync<AccessConflict>(()=>stock.Save(Guid.NewGuid(),6,delivery,request));
                await stock.Save(Guid.NewGuid(),6,delivery with{Bill=linked});
                Assert.Equal(40,(await stock.Load()).Allocated(linked));
                await using(var readTx=await left.Database.BeginTransactionAsync()){
                    var snapshot=await a.ReadRegisters(CancellationToken.None);
                    Assert.Equal(40m,snapshot.Stock.Allocated(linked));
                    Assert.Equal(25m,snapshot.Expenses.Bills[linked].Balance);
                    var otherReader=await b.ReadRegisters(CancellationToken.None);
                    Assert.Equal(40m,otherReader.Stock.Allocated(linked));
                    var resource=$"Costs/{tenant.Id}/{hotel.Id}";
                    var available=await right.Database.SqlQuery<int>($"""
                        SELECT APPLOCK_TEST('public',{resource},'Exclusive','Session') AS [Value]
                        """).SingleAsync();
                    Assert.Equal(0,available);
                    await readTx.CommitAsync();
                }
                Assert.Equal(7,(await a.Load()).History.Count);
                await a.Save(Guid.NewGuid(),7,new("Policy","Set",Amount:5,OwnerLimit:100,Review:true),null);
                var lastOrder=Guid.NewGuid();
                await stock.Save(lastOrder,7,new("Order",Supplier:"Rice supplier",Target:item,Quantity:2,Price:10,Currency:"LKR"));
                var pendingInput=delivery with{Target=lastOrder};
                var pendingBill=request with{InvoiceNumber="AUTO-02",InvoiceTotal=null};
                await Assert.ThrowsAsync<AccessConflict>(()=>stock.Save(Guid.NewGuid(),8,pendingInput,pendingBill));
                Assert.Equal(8,(await a.Load()).History.Count);
                await stock.Save(Guid.NewGuid(),8,pendingInput,pendingBill with{Settlement="Unpaid",PaidNow=null});
                Assert.Equal("Manager",(await a.Load()).Bills.Values.Single(v=>v.Data.Reference=="AUTO-02").Review);
                await stock.Save(Guid.NewGuid(),9,new("Issue",Target:nonce,Location:"Main store",Quantity:1,Note:"Kitchen"));
                await stock.Save(Guid.NewGuid(),10,new("Waste",Target:nonce,Location:"Main store",Quantity:1,Note:"Damaged"));
                // Missing daily FX must roll back the bill as well as the journal.
                var currentCount=(await a.Load()).History.Count;
                var foreignBill=new CostInput("Bill","Foreign sample","Food",Amount:2,Currency:"USD",Date:start);
                var missing=await Assert.ThrowsAsync<AccessConflict>(()=>a.Save(Guid.NewGuid(),currentCount,foreignBill,null));
                Assert.Contains("rate",missing.Message);
                Assert.Equal(currentCount,(await a.Load()).History.Count);
                var rows=await left.Database.SqlQuery<JournalRow>($"""
                    SELECT Id,RequestId,Fingerprint,BusinessDate,RecordedUtc,Actor,Kind,StayId,Original,Currency,Rate,Memo,[Statistics],Entries
                    FROM dbo.FinancialJournal WHERE TenantId={tenant.Id} AND HotelId={hotel.Id} AND Kind LIKE 'Supply%'
                    """).ToListAsync();
                Assert.Single(rows.Where(r=>r.Kind=="SupplyPay"));
                Assert.Equal(-15m,JournalRules.Net(rows,"Bank"));
                Assert.Equal(40m,JournalRules.Net(rows,"Inventory"));
                Assert.Equal(-20m,JournalRules.Net(rows,"Stock clearing"));
                Assert.Equal(10m,JournalRules.Net(rows,"COGS"));
                Assert.Equal(10m,JournalRules.Net(rows,"Waste"));
                Assert.Equal(0m,JournalRules.Net(rows,"Operating expense"));
                Assert.Equal(-(await a.Load()).Bills.Values.Where(bill=>bill.Review==""&&!bill.Void).Sum(bill=>bill.Balance),
                    JournalRules.Net(rows,"Accounts payable"));
                Assert.All(rows,row=>{
                    Assert.Equal(0m,row.Read().Sum(l=>l.Amount));
                    Assert.Equal(0m,row.Read().Sum(l=>l.Functional));
                });
            }
            Assert.Equal(200,await Send(owner,"/Staff",async s=>{
                s.State.Profiles[desk.Id]=new("Manager",[],[],Discount:5,Refund:100);
                await s.Save("Assigned",desk.Id,"Fixture");
            }));
            string key="";
            Assert.Equal(200,await Send(desk,"/Finance",async s=>{
                Assert.True(await s.Permit("discount",5,"%","discount",1));
                Assert.True(await s.Permit("refund",100,"LKR","refund",1));
                Assert.False(await s.Permit("refund",101,"LKR","refund",1));
                key=Assert.Single(s.State.Decisions).Key;
                await Assert.ThrowsAsync<AccessConflict>(()=>s.Review(key,"self",true));
            }));
            Assert.Equal(200,await Send(owner,"/Staff",async s=>{
                await s.Review(key,"review",true);
                await Assert.ThrowsAsync<AccessConflict>(()=>s.Review(key,"duplicate",true));
            }));
            Assert.Equal(200,await Send(desk,"/Finance",async s=>{
                Assert.False(await s.Permit("refund",101,"USD","refund",1));
                Assert.False(await s.Permit("refund",101,"LKR","refund",2));
                Assert.True(await s.Permit("refund",101,"LKR","refund",1));
                Assert.False(await s.Permit("refund",101,"LKR","refund",1));
            }));
            Assert.Equal(200,await Send(owner,"/Staff",async s=>{
                await s.Revoke(desk.Id);
                Assert.Contains(await s.History(),x=>x.EventName=="Approval used");
                for(var i=0;i<=100;i++) await s.Audit("Synthetic",i.ToString(),"Paging test");
                var request=new DefaultHttpContext().Request;
                request.QueryString=new QueryString("?pageIndex=5&pageSize=25");
                var pager=new HistoryPager(request.Query);
                var older=await s.History(pager);
                Assert.True(pager.Total>100);
                Assert.Equal("0",older.First().Subject);
            }));
            Assert.Equal(403,await Send(desk,"/Finance"));
            session=Guid.NewGuid();
            Assert.Equal(200,await Send(desk,"/Finance"));
            db.Add(new HotelMembership{TenantId=tenant.Id,HotelId=other.Id,UserId=desk.Id,IsActive=true});
            await db.SaveChangesAsync();
            Assert.Equal(403,await Send(desk,"/Finance"));
        }
        finally {await db.Database.EnsureDeletedAsync();}
    }
}
