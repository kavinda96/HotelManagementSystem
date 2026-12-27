using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using System.Text.Json;

namespace RazorPagesMovie.Services;

public sealed record StockInput(string Action, string? Name=null, string? Category=null, string? Unit=null,
    string? Supplier=null, Guid Target=default, decimal Quantity=0, decimal Price=0,
    string? Currency=null, Guid Bill=default, DateTime? Expiry=null, string? Location=null,
    string? Destination=null, string? Note=null);

public sealed record DeliveryBill(string? InvoiceNumber=null,DateTime? InvoiceDate=null,DateTime? DueDate=null,
    string? ExpenseCategory=null,decimal? InvoiceTotal=null,string? Settlement=null,decimal? PaidNow=null,string? Tender=null);

public sealed record StockEntry(Guid Id,int Number,DateTime Day,DateTime Utc,string Actor,
    StockInput Input,Guid Product,decimal Delta,decimal Value,string Currency);
public sealed record StockBalance(decimal Quantity,decimal Value);
public sealed class StockBook
{
    public List<string> Categories=["Housekeeping","Toiletries","Food","Beverages","Cleaning","Maintenance","Other"];
    public List<string> Units=["each","kg","g","L","ml","pack","box"];
    public List<string> Locations=["Main store","Kitchen","Housekeeping","Bar","Maintenance"];
    public Dictionary<Guid,StockEntry> Products=[];
    public Dictionary<Guid,StockEntry> Orders=[];
    public Dictionary<Guid,StockEntry> Lots=[];
    public Dictionary<(Guid Lot,string Location),StockBalance> Balances=[];
    public List<StockEntry> History=[];
    readonly Dictionary<Guid,decimal> allocations=[];
    readonly Dictionary<Guid,decimal> received=[];
    readonly Dictionary<Guid,decimal> receivedCost=[];
    readonly HashSet<Guid> closed=[];
    readonly HashSet<Guid> moved=[];
    public decimal Allocated(Guid bill)=>allocations.GetValueOrDefault(bill);
    public decimal Remaining(Guid order)=>closed.Contains(order)?0:Orders[order].Input.Quantity-received.GetValueOrDefault(order);
    public string OrderState(Guid id)=>closed.Contains(id)?"Closed":Remaining(id)==0?"Received":received.GetValueOrDefault(id)>0?"Part received":"Open";
    public IEnumerable<KeyValuePair<(Guid Lot,string Location),StockBalance>> Active=>Balances.Where(p=>p.Value.Quantity>0);
    public Dictionary<Guid,decimal> Available(DateTime day)=>Active.Where(p=>!(Lots[p.Key.Lot].Input.Expiry<day))
        .GroupBy(p=>Lots[p.Key.Lot].Product).ToDictionary(g=>g.Key,g=>g.Sum(x=>x.Value.Quantity));
    public IEnumerable<StockEntry> Low(DateTime day){
        var available=Available(day);
        return Products.Values.Where(p=>available.GetValueOrDefault(p.Id)<=p.Input.Quantity);
    }
    public IEnumerable<StockEntry> Expiring(DateTime day)=>Active.Select(x=>x.Key.Lot).Distinct().Select(id=>Lots[id])
        .Where(e=>e.Input.Expiry<=day.AddDays(30)).OrderBy(e=>e.Input.Expiry);
    public bool Returnable(Guid id)=>!moved.Contains(id)&&Balances[(id,"Main store")].Quantity>0;
    public static string Right(string action)=>action switch{
        "Issue" or "Transfer"=>"stock.move",
        "Order" or "Receive" or "Close" or "Return"=>"stock.buy",
        _=>"stock.manage"
    };
    public static bool Allowed(HotelRights rights,string action)=>rights.Page("/Stock")&&rights.Has(Right(action))
        &&(Right(action)!="stock.buy"||rights.Page("/Expenses"));
    static void Check(bool valid,string reason="Check the selected stock record and quantity."){
        if(!valid)throw new AccessConflict(reason);
    }
    public static decimal Round(decimal n)=>decimal.Round(n,2,MidpointRounding.AwayFromZero);
    public decimal ReceiptValue(Guid orderId,decimal quantity){
        Check(Orders.ContainsKey(orderId)&&quantity>0&&quantity<=Remaining(orderId)&&decimal.Round(quantity,3)==quantity,
            "Check the quantity still outstanding on this order.");
        return Round((received.GetValueOrDefault(orderId)+quantity)*Orders[orderId].Input.Price)-receivedCost.GetValueOrDefault(orderId);
    }
    public decimal ReceivedCost(Guid orderId)=>receivedCost.GetValueOrDefault(orderId);
    public bool CanLink(Guid id,ExpenseBill bill)=>!bill.Void&&(bill.Review==""||Lots.Values.Any(l=>l.Input.Bill==id));
    public StockEntry Create(Guid id,StockInput raw,ExpenseBook costs,DateTime day,string actor,bool newInvoice=false){
        var x=raw with{Name=raw.Name?.Trim(),Note=raw.Note?.Trim(),Expiry=raw.Expiry?.Date};
        Check(id!=Guid.Empty&&!History.Any(h=>h.Id==id)&&!string.IsNullOrWhiteSpace(actor));
        Check(new[]{x.Name,x.Note,x.Category,x.Unit,x.Supplier,x.Location,x.Destination,x.Currency}.All(v=>v==null||v.Length<=160));
        Check(x.Quantity>=0 && x.Quantity<=1000000 && decimal.Round(x.Quantity,3)==x.Quantity,"Use up to three decimals for quantity.");
        Check(x.Price>=0 && x.Price<=1000000 && decimal.Round(x.Price,4)==x.Price,"Use up to four decimals for unit cost.");
        Guid product=default;
        decimal delta=0,value=0;
        string currency="";
        switch(x.Action){
            case "Category":case "Location":case "Unit":case "Item":
                Check(!string.IsNullOrWhiteSpace(x.Name),"Enter a name.");
                IEnumerable<string> names=x.Action switch{
                    "Category"=>Categories,"Location"=>Locations,"Unit"=>Units,_=>Products.Values.Select(p=>p.Input.Name!)
                };
                Check(!names.Contains(x.Name!,StringComparer.OrdinalIgnoreCase),"This name already exists.");
                if(x.Action=="Item"){
                    Check(Categories.Contains(x.Category!)&&Units.Contains(x.Unit!),"Select a category and unit.");
                    product=id;
                }
                break;
            case "Minimum":
                Check(Products.ContainsKey(x.Target));
                product=x.Target;
                break;
            case "Order":
                Check(Products.ContainsKey(x.Target)&&costs.Suppliers.Contains(x.Supplier!),"Select an item and a registered supplier.");
                Check(x.Currency is "USD" or "LKR" && x.Quantity>0 && Round(x.Quantity*x.Price) is >0 and <=999999999.99m,"Check order currency, quantity and price.");
                product=x.Target;
                currency=x.Currency!;
                break;
            case "Close":case "Receive":
                Check(Orders.ContainsKey(x.Target)&&Remaining(x.Target)>0,"Order already completed.");
                var order=Orders[x.Target];
                product=order.Product;
                currency=order.Currency;
                if(x.Action=="Close"){Check(!string.IsNullOrWhiteSpace(x.Note),"Explain why the balance is cancelled.");break;}
                Check(x.Quantity>0&&x.Quantity<=Remaining(order.Id),"Quantity exceeds the outstanding order.");
                Check(!(x.Expiry<day),"Expired goods cannot be received.");
                Check(costs.Bills.ContainsKey(x.Bill),"Choose an approved purchase bill.");
                var bill=costs.Bills[x.Bill];
                Check(!bill.Void&&(newInvoice||CanLink(x.Bill,bill))&&bill.Data.Supplier==order.Input.Supplier&&bill.Data.Currency==currency,
                    "Use an approved bill from the same supplier and currency.");
                value=ReceiptValue(order.Id,x.Quantity);
                Check(value>0&&Allocated(x.Bill)+value<=bill.Data.Amount,"Receipt must have positive value within the unallocated bill amount.");
                delta=x.Quantity;
                x=x with{Location="Main store",Price=order.Input.Price,Supplier=order.Input.Supplier};
                break;
            case "Return":case "Transfer":case "Issue":case "Waste":case "Count":
                Check(Lots.ContainsKey(x.Target));
                var lot=Lots[x.Target];
                product=lot.Product;
                currency=lot.Currency;
                Check(!string.IsNullOrWhiteSpace(x.Note),"Enter a movement reference or reason.");
                if(x.Action=="Return"){
                    Check(Returnable(lot.Id),"Only an untouched receipt can be returned.");
                    x=x with{Location="Main store",Bill=lot.Input.Bill,Quantity=lot.Delta};
                }
                Check(Balances.TryGetValue((lot.Id,x.Location!),out var current)&&current.Quantity>0,"Select a location with stock in that lot.");
                if(x.Action=="Transfer")Check(Locations.Contains(x.Destination!)&&x.Location!=x.Destination,"Choose a different department.");
                if(x.Action is "Transfer" or "Issue")Check(!(lot.Input.Expiry<day),"Expired stock can only be counted, returned or written off.");
                delta=x.Action=="Count"?x.Quantity-current!.Quantity:-x.Quantity;
                Check(delta>=-current!.Quantity&&(x.Action=="Count"||delta<0),"Insufficient stock or invalid quantity.");
                value=delta==-current.Quantity?-current.Value:delta>0?Round(delta*lot.Input.Price):Round(current.Value*delta/current.Quantity);
                break;
            default:throw new AccessConflict("Unknown stock action.");
        }
        return new(id,History.Count+1,day,DateTime.UtcNow,actor,x,product,delta,value,currency);
    }
    public void Apply(StockEntry e){
        History.Add(e);
        var x=e.Input;
        void Adjust(Guid lot,string location,decimal qty,decimal amount){
            var key=(lot,location);
            var old=Balances.GetValueOrDefault(key)??new(0,0);
            Balances[key]=new(old.Quantity+qty,old.Value+amount);
        }
        switch(x.Action){
            case "Category":Categories.Add(x.Name!);break;
            case "Unit":Units.Add(x.Name!);break;
            case "Location":Locations.Add(x.Name!);break;
            case "Item":Products.Add(e.Id,e);break;
            case "Minimum":
                var original=Products[e.Product];
                Products[e.Product]=original with{Input=original.Input with{Quantity=x.Quantity}};
                break;
            case "Order":Orders.Add(e.Id,e);break;
            case "Close":closed.Add(x.Target);break;
            case "Receive":case "Return":
                Guid order=x.Action=="Receive"?x.Target:Lots[x.Target].Input.Target;
                if(x.Action=="Receive")Lots.Add(e.Id,e);
                received[order]=received.GetValueOrDefault(order)+e.Delta;
                receivedCost[order]=receivedCost.GetValueOrDefault(order)+e.Value;
                allocations[x.Bill]=Allocated(x.Bill)+e.Value;
                Adjust(x.Action=="Receive"?e.Id:x.Target,"Main store",e.Delta,e.Value);
                break;
            default:
                moved.Add(x.Target);
                Adjust(x.Target,x.Location!,e.Delta,e.Value);
                if(x.Action=="Transfer")Adjust(x.Target,x.Destination!,-e.Delta,-e.Value);
                break;
        }
    }
}

public sealed class StockStore(RazorPagesMovieContext db)
{
    Guid T=>db.ActiveTenantId??throw new UnauthorizedAccessException();
    Guid H=>db.ActiveHotelId??throw new UnauthorizedAccessException();
    public async Task<StockBook> Load(){
        var payloads=await db.Database.SqlQuery<string>($"SELECT Payload AS [Value] FROM dbo.StockEvents WHERE TenantId={T} AND HotelId={H} ORDER BY Revision").ToListAsync();
        var book=new StockBook();
        foreach(var line in payloads)book.Apply(JsonSerializer.Deserialize<StockEntry>(line)!);
        return book;
    }
    public async Task<(int Low,int Due,int Version)> Alerts(DateTime day,Microsoft.Extensions.Caching.Memory.IMemoryCache? cache){
        var last=await db.Database.SqlQuery<int>($"SELECT COALESCE(MAX(Revision),0) AS [Value] FROM dbo.StockEvents WHERE TenantId={T} AND HotelId={H}").SingleAsync();
        if(last==0)return default;
        var key=("stock",T,H,day,last);
        if(cache?.TryGetValue(key,out var data)==true&&data is ValueTuple<int,int,int> hit)return hit;
        var book=await Load();
        var result=(book.Low(day).Count(),book.Expiring(day).Count(),last);
        if(cache!=null){
            using var entry=cache.CreateEntry(key);
            entry.AbsoluteExpirationRelativeToNow=TimeSpan.FromMinutes(10);
            entry.Value=result;
        }
        return result;
    }
    public string? Confirmation {get;private set;}
    public async Task Save(Guid command,int revision,StockInput input,DeliveryBill? invoice=null,byte[]? attachment=null){
        await using var tx=await db.Database.BeginTransactionAsync();
        var finance=input.Action is "Receive" or "Return" or "Issue" or "Waste" or "Count"
            ?await FinancialDesk.Purchases(db):null;
        var staff=db.Staff??throw new UnauthorizedAccessException();
        await staff.Load(true);
        var rights=await staff.Resolve(db.Actor);
        if(rights==null||!StockBook.Allowed(rights,input.Action)||!await staff.Authorized(db.Actor,StockBook.Right(input.Action)))
            throw new AccessConflict("Stock access required.");
        var costs=new ExpenseStore(db);
        // Same lock order as bill reversal. Never create a duplicate expense on receipt.
        await costs.Lock();
        var book=await Load();
        if(book.History.Any(e=>e.Id==command))return;
        if(book.History.Count!=revision)throw new AccessConflict("Stock changed. Review the latest balances and retry.");
        var expenses=finance!=null || input.Action is "Order" or "Receive"?await costs.Load():new ExpenseBook();
        int version=expenses.History.Count;
        var day=ReservationBookingGuard.HotelToday(db).Date;
        bool automatic=input.Action=="Receive"&&input.Bill==Guid.Empty;
        if(input.Action=="Receive"){
            if(!await staff.Authorized(db.Actor,"expense"))throw new AccessConflict("Expense access is required.");
            if(automatic){
                if(invoice==null||string.IsNullOrWhiteSpace(invoice.InvoiceNumber))
                    throw new AccessConflict("Enter the supplier invoice number or select an existing bill.");
                var amount=book.ReceiptValue(input.Target,input.Quantity);
                var order=book.Orders[input.Target];
                var total=invoice.InvoiceTotal??amount;
                if(total<amount)throw new AccessConflict("The invoice total must cover this delivery.");
                var description=book.Products[order.Product].Input.Name!;
                var billInput=new CostInput("Bill",description,invoice.ExpenseCategory,order.Input.Supplier,
                    invoice.InvoiceNumber,total,order.Currency,invoice.InvoiceDate??day,invoice.DueDate,StockPurchase:true);
                input=input with{Bill=Guid.NewGuid()};
                await costs.RecordLocked(expenses,input.Bill,billInput,attachment,rights);
                if(invoice.Settlement is not (null or "Unpaid" or "Partial" or "Full"))
                    throw new AccessConflict("Choose a payment status.");
                if(invoice.Settlement is "Full" or "Partial"){
                    if(expenses.Bills[input.Bill].Review!="")
                        throw new AccessConflict("Payment needs approval. Choose Unpaid to receive this delivery and submit the bill for review.");
                    decimal paid=invoice.Settlement=="Full"?total:invoice.PaidNow??0;
                    if(paid<=0||invoice.Settlement=="Partial"&&paid>=total)
                        throw new AccessConflict("Enter a partial payment above zero and below the invoice total.");
                    await costs.RecordLocked(expenses,Guid.NewGuid(),new("Pay","Payment at goods receipt",
                        Amount:paid,Currency:order.Currency,Method:invoice.Tender,Target:input.Bill),null,rights);
                }
            }else if(attachment!=null||invoice?.Settlement is "Full" or "Partial")
                throw new AccessConflict("Use Expenses for payments and documents on an existing bill.");
        }
        var e=book.Create(command,input,expenses,day,db.Actor,automatic);
        if(input.Action=="Receive"){
            var linked=expenses.Bills[input.Bill];
            Confirmation=$"GRN-{e.Number} saved · {e.Currency} {e.Value:N2} received · Bill {linked.Data.Reference??linked.Data.Name} · {linked.Status}";
        }
        var json=JsonSerializer.Serialize(e);
        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT dbo.StockEvents(TenantId,HotelId,Revision,CommandId,Payload) VALUES({T},{H},{e.Number},{command},{json})");
        await staff.Save("Stock · "+input.Action,"ST-"+e.Number,input.Note??input.Name??("Stock entry "+e.Number),false);
        if(finance!=null && (e.Value!=0 && input.Action!="Transfer" || expenses.History.Count>version)){
            book.Apply(e);
            await finance.PostPurchases(expenses,book,version,revision);
        }
        await tx.CommitAsync();
    }
}
