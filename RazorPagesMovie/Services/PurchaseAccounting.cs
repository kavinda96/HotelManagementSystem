using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using static RazorPagesMovie.Services.JournalRules;

namespace RazorPagesMovie.Services;

// The same signed native amounts drive both management reports and the journal.
internal sealed record PurchaseLine(Guid Source,string Action,DateTime Date,string Actor,string Currency,
    string Category,string Supplier,string Reference,decimal Paid,(string Account,decimal Amount)[] Legs)
{
    public Guid Key => new(SHA256.HashData(Encoding.UTF8.GetBytes($"purchase/{Action}/{Source:N}")).AsSpan(0,16));
    public decimal Cost => Legs.Where(x=>IsCost(x.Account)).Sum(x=>x.Amount);
    public static bool IsCost(string account)=>account is "Operating expense" or "COGS" or "Waste" or "Stock variance";
    const string AP="Accounts payable";


    public static IEnumerable<PurchaseLine> Project(ExpenseBook book,StockBook stock)
    {
        // Older receipts could be created while their auto-bill still needed approval.
        // A manually linked bill always had approval before its first receipt.
        var approvals=book.History.Where(e=>e.Data.Action=="Approve").ToDictionary(e=>e.Data.Target,e=>e.At);
        var early=stock.Lots.Values.Where(e=>book.Bills[e.Input.Bill].Source.Review!="" &&
            (!approvals.TryGetValue(e.Input.Bill,out var at)||e.Utc<at)).Select(e=>e.Input.Bill).ToHashSet();
        string Debit(Guid id)=>book.Bills[id].Data.StockPurchase||early.Contains(id)?"Stock clearing":"Operating expense";
        var approved=new HashSet<Guid>();
        var payments=new Dictionary<Guid,Dictionary<string,decimal>>();
        foreach(var e in book.History){
            var x=e.Data;
            if(x.Action=="Fund"){
                yield return new(e.Id,x.Action,e.Day,e.Actor,x.Currency,"Float","—",x.Name!,0,
                    [("Petty cash",x.Amount),("External cash",-x.Amount)]);
                continue;
            }
            if(x.Action is not ("Bill" or "Approve" or "Reverse" or "Pay" or "Undo"))continue;
            var id=x.Action=="Bill"?e.Id:x.Target;
            var bill=book.Bills[id].Data;
            decimal paid=0;
            (string Account,decimal Amount)[] legs;
            switch(x.Action){
                case "Pay":
                    var account=x.Method=="Card"?"Card payable":x.Method!;
                    if(!payments.TryGetValue(id,out var amounts))payments[id]=amounts=new();
                    amounts[account]=amounts.GetValueOrDefault(account)+x.Amount;
                    paid=x.Amount;
                    legs=[(AP,paid),(account,-paid)];
                    break;
                case "Undo":
                    paid=-x.Amount;
                    legs=[(AP,paid),..payments[id].Select(p=>(p.Key,p.Value))];
                    payments.Remove(id);
                    break;
                case "Reverse":
                    if(!approved.Remove(id))continue;
                    legs=[(AP,bill.Amount),(Debit(id),-bill.Amount)];
                    break;
                default:
                    if(e.Review!="")continue;
                    approved.Add(id);
                    legs=[(Debit(id),bill.Amount),(AP,-bill.Amount)];
                    break;
            }
            yield return new(e.Id,x.Action,e.Day,e.Actor,x.Currency,bill.Category!,bill.Supplier??"—",
                bill.Reference??bill.Name!,paid,legs);
        }
        foreach(var e in stock.History){
            var x=e.Input;
            if(e.Value==0||x.Action is not ("Receive" or "Return" or "Issue" or "Waste" or "Count"))continue;
            var bill=book.Bills[x.Action is "Receive" or "Return"?x.Bill:stock.Lots[x.Target].Input.Bill].Data;
            var offset=x.Action switch{"Issue"=>"COGS","Waste"=>"Waste","Count"=>"Stock variance",_=>Debit(x.Bill)};
            yield return new(e.Id,x.Action,e.Day,e.Actor,e.Currency,
                x.Action is "Receive" or "Return"?bill.Category!:offset+" · "+bill.Category,
                bill.Supplier??"—",$"ST-{e.Number} · {bill.Reference??bill.Name}",0,
                [("Inventory",e.Value),(offset,-e.Value)]);
        }
    }
}

public sealed partial class FinancialDesk
{
    // Acquire the mode and journal locks before staff and register locks.
    internal static async Task<FinancialDesk?> Purchases(RazorPagesMovieContext context)
    {
        var desk=new FinancialDesk(context);
        await desk.LockMode(false);
        if(!await desk.IsEnabledAsync())return null;
        await desk.ReadCore(true,null,null,null,true);
        desk.Day=PostingDate(desk.AuditDate,ReservationBookingGuard.HotelToday(context),desk.AutomaticShifts,false);
        return desk;
    }

    internal async Task PostPurchases(ExpenseBook book,StockBook stock,int firstCost,int firstStock)
    {
        var keys=book.History.Skip(firstCost).Select(e=>(e.Id,e.Data.Action))
            .Concat(stock.History.Skip(firstStock).Select(e=>(e.Id,e.Input.Action))).ToHashSet();
        var all=PurchaseLine.Project(book,stock).ToArray();
        bool Fresh(PurchaseLine line)=>keys.Contains((line.Source,line.Action));
        foreach(var group in all.Where(Fresh).GroupBy(p=>p.Currency)){
            var currency=group.Key;
            var rate=Rate(currency);
            if(rate<=0)throw new AccessConflict(RateHint(currency));
            if(AutomaticShifts&&Day.Date!=ReservationBookingGuard.HotelToday(db).Date)
                throw new AccessConflict("Check the accounting date in Finance before posting.");
            // Bring forward only register balances predating activation or accumulated during pause.
            // Never replay historical payments or reopen closed dates.
            var posted=await db.Database.SqlQuery<Posting>($"""
                SELECT l.Account, SUM(l.Amount) AS Amount, SUM(l.Functional) AS Functional
                FROM dbo.FinancialJournal j
                CROSS APPLY OPENJSON(j.Entries) WITH(
                    Account nvarchar(100) '$.Account',Amount decimal(28,2) '$.Amount',
                    Functional decimal(28,2) '$.Functional') l
                WHERE j.TenantId={db.ActiveTenantId} AND j.HotelId={db.ActiveHotelId}
                    AND j.Kind LIKE 'Supply%' AND j.Currency={currency}
                    AND l.Account IN ('Accounts payable','Inventory','Stock clearing','Petty cash')
                GROUP BY l.Account
                """).ToListAsync();
            var before=all.Where(p=>!Fresh(p)&&p.Currency==currency).SelectMany(p=>p.Legs).ToList();
            var opening=new List<(string Account,decimal Amount)>();
            string[] controls=["Accounts payable","Inventory","Stock clearing","Petty cash"];
            foreach(var account in controls){
                var delta=before.Where(l=>l.Account==account).Sum(l=>l.Amount)
                    -posted.Where(l=>l.Account==account).Sum(l=>l.Amount);
                if(delta!=0)opening.Add((account,delta));
            }
            async Task Post(string kind,Guid key,string memo,Posting[] entries){
                var lines=entries.ToList();
                if(currency!=Base){
                    foreach(var account in controls.Where(a=>entries.Any(l=>l.Account==a))){
                        var balance=posted.Concat(entries).Where(l=>l.Account==account).ToList();
                        var fx=balance.Sum(l=>l.Functional);
                        if(balance.Sum(l=>l.Amount)==0&&fx!=0){
                            lines.Add(new(account,0,-fx));
                            lines.Add(new("FX gain/loss",0,fx));
                        }
                    }
                }
                await Write(new(){Kind=kind,RequestId=key,Currency=currency,Memo=memo},rate,lines.ToArray());
                posted.AddRange(lines);
            }
            if(opening.Count>0){
                opening.Add(("Opening equity",-opening.Sum(l=>l.Amount)));
                await Post("SupplyOpening",Guid.NewGuid(),"Prior register balances",Balance(rate,opening.ToArray()));
            }
            foreach(var p in group)
                await Post("Supply"+p.Action,p.Key,p.Reference,Balance(rate,p.Legs));
        }
    }
}
