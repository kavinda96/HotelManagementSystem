using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;

namespace RazorPagesMovie.Services;

public sealed record CostInput(string Action, string? Name=null, string? Category=null, string? Supplier=null,
    string? Reference=null, decimal Amount=0, string Currency="LKR", DateTime? Date=null, DateTime? Due=null,
    string? Method=null, Guid Target=default, decimal OwnerLimit=0, bool Review=false, bool StockPurchase=false);
public sealed record CostEvent(Guid Id, CostInput Data, string Actor, DateTime At, DateTime Day, string Review, bool File, decimal FloatReturned=0);
public sealed class ExpenseBill(CostEvent source)
{
    public CostEvent Source=>source;
    public CostInput Data=>source.Data;
    public string Review=source.Review;
    // Approval clears the outstanding review, but the original authority still governs reversals.
    public bool CanReverse(bool manager,bool owner)=>owner||manager&&Source.Review!="Owner";
    public bool Void;
    public decimal Paid;
    public decimal Balance=>Void?0:Data.Amount-Paid;
    public string Status=>Void?"Reversed":Review!=""?Review+" approval":Balance==0?"Paid":Paid>0?"Part paid":"Unpaid";
}
public sealed class ExpenseBook
{
    public List<string> Categories=["Utilities","Salaries","Housekeeping","Food","Maintenance","Marketing","Commissions","Transportation","Administration","Rent","Other"];
    public List<string> Suppliers=[];
    public Dictionary<Guid,ExpenseBill> Bills=[];
    public Dictionary<Guid,CostInput> Templates=[];
    public Dictionary<string,CostInput> Rules=[];
    public List<CostEvent> History=[];
    public decimal Float(string currency)=>History.Where(e=>e.Data.Currency==currency).Sum(FloatChange);
    public static decimal FloatChange(CostEvent e)=>e.Data.Action=="Undo"?e.FloatReturned:e.Data.Action=="Fund"?e.Data.Amount:e.Data.Method=="Petty cash"&&e.Data.Action=="Pay"?-e.Data.Amount:0;
    static void Require(bool valid,string reason="Check the expense details.") {
        if(!valid)throw new AccessConflict(reason);
    }
    public void Apply(CostEvent e){
        History.Add(e);
        var x=e.Data;
        switch(x.Action){
            case "Policy":Rules[x.Currency]=x;break;
            case "Rename":
                Categories[Categories.IndexOf(x.Category!)]=x.Name!;
                foreach(var id in Templates.Keys.ToList())
                    if(Templates[id].Category==x.Category)Templates[id]=Templates[id] with {Category=x.Name};
                break;
            case "Category":Categories.Add(x.Name!);break;
            case "Supplier":Suppliers.Add(x.Name!);break;
            case "Monthly":Templates.Add(e.Id,x);break;
            case "Stop":Templates.Remove(x.Target);break;
            case "Bill":Bills.Add(e.Id,new(e));break;
            case "Approve":Bills[x.Target].Review="";break;
            case "Reverse":Bills[x.Target].Void=true;break;
            case "Pay":Bills[x.Target].Paid+=x.Amount;break;
            case "Undo":Bills[x.Target].Paid=0;break;
        }
    }
    public CostEvent Create(Guid id,CostInput input,string actor,DateTime day,bool manager,bool owner,bool file=false,bool scheduled=false){
        var x=input with {Name=input.Name?.Trim(),Reference=input.Reference?.Trim(),Date=input.Date?.Date,Due=input.Due?.Date};
        Require(id!=Guid.Empty && x.Currency is "LKR" or "USD" && !string.IsNullOrWhiteSpace(actor));
        Require((x.Category?.Length??0)<=160 && (x.Supplier?.Length??0)<=160 && (x.Method?.Length??0)<=24);
        Require(x.Target==Guid.Empty || scheduled || x.Action is "Approve" or "Reverse" or "Undo" or "Pay" or "Stop");
        if(x.Action!="Pay")x=x with {Method=null};
        if(x.Action is not ("Bill" or "Monthly" or "Policy" or "Fund" or "Pay"))x=x with {Amount=0};
        Require(x.Name is {Length:>0 and <=160} && (x.Reference?.Length??0)<=80,"Enter a description or reason (up to 160 characters).");
        Require(!file||x.Action is "Pay" or "Bill");
        static bool Money(decimal n)=>n>=0&&n<=999999999.99m&&decimal.Round(n,2)==n;
        Require(Money(x.Amount)&&Money(x.OwnerLimit),"Use positive amounts with up to two decimal places.");
        decimal returned=0; string review="";
        if(x.Action is "Pay" or "Approve" or "Reverse" or "Undo"){
            Require(Bills.ContainsKey(x.Target),"Bill not found.");
            var bill=Bills[x.Target];
            if(x.Action=="Approve" && bill.Data.Target!=Guid.Empty)Require(History.First(e=>e.Id==bill.Data.Target).Actor!=actor,"A different reviewer must approve scheduled bills.");
            Require(!bill.Void && x.Currency==bill.Data.Currency,"Refresh the bill.");
            switch(x.Action){
                case "Approve":
                    Require(bill.Review!="" && (owner||manager&&bill.Review=="Manager") && actor!=bill.Source.Actor,
                        "A different authorized reviewer must approve this bill.");
                    break;
                case "Reverse":
                    Require(bill.CanReverse(manager,owner)&&bill.Paid==0,"Reverse payments first or ask an authorized reviewer.");
                    break;
                case "Pay":
                    Require(bill.Review==""&&x.Amount>0&&x.Amount<=bill.Balance,"Check approval and outstanding amount.");
                    Require(x.Method is "Bank" or "Card" or "Petty cash" or "External cash");
                    Require(x.Method!="Petty cash"||Float(x.Currency)>=x.Amount,"Insufficient petty cash.");
                    break;
                case "Undo":
                    Require(bill.CanReverse(manager,owner)&&bill.Paid>0,"The original approval level is required to reverse payments.");
                    returned=History.AsEnumerable().Reverse().Where(e=>e.Data.Target==x.Target).TakeWhile(e=>e.Data.Action!="Undo").Where(e=>e.Data.Action=="Pay"&&e.Data.Method=="Petty cash").Sum(e=>e.Data.Amount);
                    x=x with {Amount=bill.Paid,Method=null};
                    break;
            }
        } else switch(x.Action){
            case "Policy":Require(owner&&(!x.Review||x.OwnerLimit>x.Amount),"Owner limit must exceed the automatic limit.");break;
            case "Rename":
                Require((manager||owner)&&Categories.Contains(x.Category!)&&!Categories.Contains(x.Name!,StringComparer.OrdinalIgnoreCase),"Choose an existing category and a unique new name.");
                break;
            case "Category":case "Supplier":
                Require(manager||owner,"Reviewer access required.");
                Require(!(x.Action=="Category"?Categories:Suppliers).Contains(x.Name!,StringComparer.OrdinalIgnoreCase),"Already registered.");
                break;
            case "Fund":Require((manager||owner)&&x.Amount>0,"A reviewer must enter a positive float.");break;
            case "Stop":Require((manager||owner)&&Templates.ContainsKey(x.Target));break;
            case "Monthly":case "Bill":
                Require(x.Amount>0 && Categories.Contains(x.Category!) && (string.IsNullOrEmpty(x.Supplier)||Suppliers.Contains(x.Supplier)));
                Require(x.Date.HasValue && x.Date>=day.AddYears(-10)&&x.Date<=day.AddYears(5)&&(!x.Due.HasValue||x.Due>=x.Date&&x.Due<=day.AddYears(6)),"Check bill and due dates.");
                if(x.Action=="Monthly"){
                    Require((manager||owner)&&x.Date>=day&&x.Date<=day.AddYears(4),"Choose today or later for the first monthly bill.");
                    break;
                }
                Require(x.Date<=day && (scheduled||x.Target==Guid.Empty),"Future charges must use a schedule.");
                if(!string.IsNullOrEmpty(x.Reference))
                    Require(!Bills.Values.Any(b=>!b.Void&&b.Data.Supplier==x.Supplier&&string.Equals(b.Data.Reference,x.Reference,StringComparison.OrdinalIgnoreCase)),"Duplicate supplier reference.");
                if(Rules.TryGetValue(x.Currency,out var p)&&p.Review)
                    review=x.Amount>=p.OwnerLimit?"Owner":x.Amount>p.Amount?"Manager":"";
                break;
            default:throw new AccessConflict("Unknown expense action.");
        }
        return new(id,x,actor,DateTime.UtcNow,day,review,file,returned);
    }
    public IEnumerable<CostInput> Due(DateTime today){
        var generated=Bills.Values.Select(b=>(b.Data.Target,b.Data.Date)).ToHashSet();
        foreach(var (id,t) in Templates){
            var first=t.Date!.Value;
            for(int i=0;first.AddMonths(i)<=today;i++){
                var d=first.AddMonths(i);
                if(!generated.Contains((id,d)))
                    yield return t with {Action="Bill",Target=id,Date=d,Due=t.Due.HasValue?d.AddDays((t.Due.Value-first).Days):d,Reference=null};
            }
        }
    }
}

public sealed class ExpenseStore(RazorPagesMovieContext db)
{
    Guid T=>db.ActiveTenantId??throw new UnauthorizedAccessException();
    Guid H=>db.ActiveHotelId??throw new UnauthorizedAccessException();
    public async Task<(int Pending,int Late,long Version)> Attention(DateTime today,Microsoft.Extensions.Caching.Memory.IMemoryCache? cache){
        var last=await db.Database.SqlQuery<long>($"SELECT COALESCE(MAX(Seq),0) AS [Value] FROM dbo.ExpenseEvents WHERE TenantId={T} AND HotelId={H}").SingleAsync();
        if(last==0)return default;
        var key=(T,H,today,last);
        if(cache?.TryGetValue(key,out var cached)==true && cached is ValueTuple<int,int,long> found)return found;
        var bills=(await Load()).Bills.Values.Where(b=>!b.Void&&b.Balance>0).ToList();
        var result=(bills.Count(b=>b.Review!=""),bills.Count(b=>b.Review==""&&b.Data.Due<today),last);
        if(cache!=null){
            using var entry=cache.CreateEntry(key);
            entry.AbsoluteExpirationRelativeToNow=TimeSpan.FromMinutes(10);
            entry.Value=result;
        }
        return result;
    }
    public async Task<ExpenseBook> Load(){
        var rows=await db.Database.SqlQuery<string>($"SELECT Payload AS [Value] FROM dbo.ExpenseEvents WHERE TenantId={T} AND HotelId={H} ORDER BY Seq").ToListAsync();
        var book=new ExpenseBook();
        foreach(var line in rows)book.Apply(JsonSerializer.Deserialize<CostEvent>(line)!);
        return book;
    }
    public async Task<byte[]?> File(Guid id)=>await db.Database.SqlQuery<byte[]>($"SELECT Receipt AS [Value] FROM dbo.ExpenseEvents WHERE TenantId={T} AND HotelId={H} AND CommandId={id} AND Receipt IS NOT NULL").SingleOrDefaultAsync();
    internal async Task Lock(bool reading=false){
        var mode=reading?"Shared":"Exclusive";
        var key=$"Costs/{T}/{H}";
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @rc int;
            EXEC @rc=sys.sp_getapplock @Resource={key},@LockMode={mode},@LockOwner='Transaction',@LockTimeout=5000;
            IF @rc<0 THROW 51000,'Expenses busy.',1;
            """);
    }
    // A GRN can commit an invoice and a receipt together. Keep the two reads
    // consistent without blocking other readers or locking the whole report.
    internal async Task<(StockBook Stock,ExpenseBook Expenses)> ReadRegisters(CancellationToken ct){
        await using var tx=db.Database.CurrentTransaction==null
            ?await db.Database.BeginTransactionAsync(ct):null;
        await Lock(reading:true);
        var stock=await new StockStore(db).Load();
        var expenses=await Load();
        if(tx!=null)await tx.CommitAsync(ct);
        return (stock,expenses);
    }
    async Task Append(CostEvent item,byte[]? receipt){
        var json=JsonSerializer.Serialize(item);
        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT dbo.ExpenseEvents(TenantId,HotelId,CommandId,Payload,Receipt) VALUES({T},{H},{item.Id},{json},CONVERT(varbinary(max),{receipt}))");
    }
    public async Task Save(Guid id,int version,CostInput input,byte[]? receipt){
        await using var tx=await db.Database.BeginTransactionAsync();
        var finance=input.Action is "Bill" or "Approve" or "Reverse" or "Fund" or "Pay" or "Undo"
            ?await FinancialDesk.Purchases(db):null;
        var staff=db.Staff??throw new UnauthorizedAccessException();
        await staff.Load(true);
        var rights=await staff.Resolve(db.Actor);
        if(rights?.Page("/Expenses")!=true||!await staff.Authorized(db.Actor,"expense"))throw new AccessConflict("Expense access required.");
        await Lock();
        var book=await Load();
        if(book.History.Any(e=>e.Id==id))return;
        if(version!=book.History.Count)throw new AccessConflict("Expenses changed. Review the latest balances and try again.");
        if(input.Action=="Reverse" && (await new StockStore(db).Load()).Allocated(input.Target)>0)
            throw new AccessConflict("Return linked goods in Inventory before reversing this bill.");
        await RecordLocked(book,id,input with {StockPurchase=false},receipt,rights);
        if(finance!=null){
            var stock=await new StockStore(db).Load();
            await finance.PostPurchases(book,stock,version,stock.History.Count);
        }
        await tx.CommitAsync();
    }

    // The caller holds the staff and expense locks in the same property transaction.
    internal async Task RecordLocked(ExpenseBook book,Guid id,CostInput input,byte[]? receipt,HotelRights rights){
        if(db.Database.CurrentTransaction==null||db.Staff==null||!rights.Page("/Expenses"))
            throw new UnauthorizedAccessException();
        var item=book.Create(id,input,db.Actor,ReservationBookingGuard.HotelToday(db).Date,rights.Has("approve"),rights.Owner,receipt!=null);
        if(!rights.Owner && (input.Currency!=rights.Profile.Currency||input.Amount>rights.Profile.Expense)){
            if(input.Action=="Bill"&&item.Review=="")item=item with {Review="Manager"};
            if(input.Action=="Monthly")throw new AccessConflict("Ask the owner to schedule a bill above your spending limit.");
        }
        await Append(item,receipt);
        await db.Staff.Save("Expenses · "+input.Action,id.ToString(),input.Currency+" "+item.Data.Amount,false);
        book.Apply(item);
    }
    public async Task Generate(){
        var today=ReservationBookingGuard.HotelToday(db).Date;
        if(!(await Load()).Due(today).Any())return;
        await using var tx=await db.Database.BeginTransactionAsync();
        if(string.IsNullOrWhiteSpace(db.Actor))db.Actor="system:expenses";
        var finance=await FinancialDesk.Purchases(db);
        await Lock();
        var book=await Load();
        var version=book.History.Count;
        foreach(var input in book.Due(today).ToArray()){
            var item=book.Create(Guid.NewGuid(),input,"Scheduler",today,false,false,scheduled:true);
            await Append(item,null);
            book.Apply(item);
        }
        if(finance!=null && book.History.Count>version){
            var stock=await new StockStore(db).Load();
            await finance.PostPurchases(book,stock,version,stock.History.Count);
        }
        await tx.CommitAsync();
    }
}
public sealed class ExpenseWorker(IServiceScopeFactory scopes, ILogger<ExpenseWorker> log):BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop){
        while(!stop.IsCancellationRequested){
            try{
                await using var all=scopes.CreateAsyncScope();
                var root=all.ServiceProvider.GetRequiredService<RazorPagesMovieContext>();
                foreach(var h in await root.Set<Hotel>().AsNoTracking().Select(h=>new{h.Id,h.TenantId}).ToListAsync(stop)){
                    try{
                        await using var scope=scopes.CreateAsyncScope();
                        var db=scope.ServiceProvider.GetRequiredService<RazorPagesMovieContext>();
                        await db.BindJobAsync(h.TenantId,h.Id,stop);
                        await new ExpenseStore(db).Generate();
                    }catch(Exception ex) when(!stop.IsCancellationRequested){log.LogWarning("Expense generation delayed ({Type})",ex.GetType().Name);}
                }
                StaffProduction.Beat(nameof(ExpenseWorker));
            }catch(Exception ex) when(!stop.IsCancellationRequested){log.LogWarning("Expense discovery delayed ({Type})",ex.GetType().Name);}
            await Task.Delay(TimeSpan.FromMinutes(15),stop);
        }
    }
}
