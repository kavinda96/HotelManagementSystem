using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using static RazorPagesMovie.Services.JournalRules;

namespace RazorPagesMovie.Services;

public sealed class StayReceipt
{
    public long Id {get;set;}
    public long? Original {get;set;}
    public Guid RequestId {get;set;}
    public string Fingerprint {get;set;}="";
    public string Currency {get;set;}="";
    public string Tender {get;set;}="";
    public string Kind {get;set;}="";
    public decimal Amount {get;set;}
    public DateTime RecordedUtc {get;set;}
    public string Memo {get;set;}="";
    public string Actor {get;set;}="";
    // Reserved reference on immutable receipts. Never parse free-form guest text.
    internal const string ExtraPrefix="KEEPER/extra/v1/";
    public int? ChargeId => Kind is "Deposit" or "Pay" && Memo?.StartsWith(ExtraPrefix,StringComparison.Ordinal)==true
        && int.TryParse(Memo[ExtraPrefix.Length..],out var id) && id>0 ? id : null;
    public string Label => ChargeId.HasValue ? $"Payment · item #{ChargeId}" : Kind switch {
        "Deposit"=>"Advance", "RefundDeposit" or "Refund"=>"Refund", "Reverse"=>"Reversal",
        "ReceiveDeposit"=>"Advance transferred in", "MoveDeposit"=>"Advance transferred out",
        "OpeningLine"=>"Opening credit", _=>"Payment"
    };
}

public sealed partial class FinancialDesk
{
    public List<StayReceipt> Receipts {get;private set;}=[];
    public bool Standalone => Base=="" || IsPaused;
    public long PaymentVersion => Standalone ? ReceiptVersion(Receipts) : Version;
    // Separate version namespaces so a stale form cannot cross an accounting mode change.
    private static long ReceiptVersion(IEnumerable<StayReceipt> list) => -1-list.Select(x=>x.Id).DefaultIfEmpty().Max();

    private async Task<List<StayReceipt>> LoadReceipts(int id, Guid token) =>
        await db.Database.SqlQuery<StayReceipt>($"""
            SELECT Id,Original,RequestId,Fingerprint,Currency,Tender,Kind,Amount,RecordedUtc,Memo,Actor
            FROM dbo.StayReceipts WHERE TenantId={db.ActiveTenantId} AND HotelId={db.ActiveHotelId}
              AND (StayId={id} OR RequestId={token}) ORDER BY Id
            """).ToListAsync();

    public static IEnumerable<StayReceipt> JournalReceipts(IEnumerable<JournalRow> rows)
    {
        foreach(var row in rows)
        {
            var lines=row.Read();
            var tender=lines.FirstOrDefault(x=>x.Account is "Cash" or "Card" or "Bank");
            var amount=tender?.Amount??0;
            if(row.Kind is "MoveDeposit" or "ReceiveDeposit" or "OpeningLine")
                amount=-Net([row],"Deposit");
            if(amount==0) continue;
            yield return new StayReceipt {Id=row.Id, Original=row.Original, RecordedUtc=row.RecordedUtc,
                Kind=row.Kind=="Deposit" && row.Statistics!=null &&
                    System.Text.Json.JsonSerializer.Deserialize<StayReference>(row.Statistics)?.CheckoutPayment==true
                    ? "Pay" : row.Kind, Tender=tender?.Account??"Credit", Currency=row.Currency,
                Amount=amount, Actor=row.Actor, Memo=row.Memo};
        }
    }

    public async Task LoadPayments(int id)
    {
        await Read(invoiceStay:id);
        Receipts=await LoadReceipts(id,Guid.Empty);
    }

    internal async Task<decimal> CheckoutDue(Reservations stay, decimal? total=null)
    {
        // Keep the exclusive journal snapshot acquired by PrepareInvoice.
        var snapshot=this;
        if(Standalone)
        {
            snapshot=new FinancialDesk(db);
            snapshot.Rows=await db.Database.SqlQuery<JournalRow>($"""
                SELECT Id,RequestId,Fingerprint,BusinessDate,RecordedUtc,Actor,Kind,StayId,Original,Currency,Rate,Memo,[Statistics],Entries
                FROM dbo.FinancialJournal WHERE TenantId={db.ActiveTenantId} AND HotelId={db.ActiveHotelId}
                  AND StayId={stay.Id}
                """).ToListAsync();
        }
        snapshot.Receipts=await LoadReceipts(stay.Id,Guid.Empty);
        var charges=total ?? (await db.BillingTransactions
            .Where(b=>b.InvoiceNo==stay.Id && b.tranStatus==1)
            .SumAsync(b=>b.ItemPrice*b.ItemQty) ?? 0m);
        var statement=new PaymentStatement(snapshot,stay,charges);
        Require(!statement.Lines.GroupBy(x=>x.Row.Currency)
            .Any(g=>g.Key!=stay.SelectedCurrency && g.Sum(x=>x.Row.Amount)!=0),
            "Resolve payments in the original currency first.");
        return statement.Due;
    }

    private async Task<string?> OperationalPayment(MoneyRequest cmd,bool newBooking)
    {
        Require(cmd.StayId>0 && cmd.Currency is "USD" or "LKR","Verify reservation and currency.");
        var list=await LoadReceipts(cmd.StayId!.Value,cmd.RequestId);
        var prior=list.SingleOrDefault(x=>x.RequestId==cmd.RequestId);
        if(prior!=null)
        {
            Require(prior.Fingerprint==cmd.Hash(db.Actor),"Request reused with different details.");
            return $"Already recorded as R{prior.Id}.";
        }
        if(!Standalone) return null;
        Require(!cmd.ExpectedDay.HasValue && !cmd.StartShift && cmd.Rate==0,"Accounting mode changed. Refresh before recording money.");
        Require(newBooking || cmd.Version==ReceiptVersion(list),"Payments changed. Refresh and check the balance.");
        var stay=await db.Reservations.SingleOrDefaultAsync(x=>x.Id==cmd.StayId);
        if(stay==null || stay.SelectedCurrency!=cmd.Currency && cmd.Kind!="RefundDeposit")
            throw new FinanceError("Verify reservation and currency.");
        Require(cmd.Tender is "Cash" or "Card" or "Bank" && cmd.Memo?.Length<=200,"Check method and reference.");
        Require(cmd.Amount>0 && cmd.Amount<=999999999 && Round(cmd.Amount)==cmd.Amount,"Enter a positive amount with up to two decimals.");
        var refund=cmd.Kind is "Refund" or "RefundDeposit";
        var same=list.Where(x=>x.Currency==cmd.Currency).ToList();
        if(refund)
        {
            var source=same.SingleOrDefault(x=>x.Id==cmd.Original);
            Require(source!=null && source.Kind==(cmd.Kind=="Refund"?"Pay":"Deposit")
                && source.Tender==cmd.Tender && cmd.Amount<=source.Amount+same.Where(x=>x.Original==source.Id).Sum(x=>x.Amount),
                "Check the original receipt, payment method and refundable amount.");
            if(!await ApproveMoney(cmd)) return PendingPayment;
        }
        else
        {
            Require(stay.validity==1 && cmd.Original==null,"Use an active reservation.");
            if(cmd.Kind=="Deposit")
            {
                Require(stay.status<3,"Use a payment after finalization.");
                if(stay.status==ReservationLifecycle.CheckedOut)
                    Require(cmd.Amount<=await CheckoutDue(stay),"Payment exceeds the remaining balance.");
            }
            else
            {
                Require(stay.status==ReservationLifecycle.Finalized,"Record an advance before finalization.");
                var history=Rows.Where(r=>r.StayId==stay.Id && r.Currency==cmd.Currency).ToList();
                Require(!history.Any(r=>r.Kind is "Invoice" or "OpeningLine"),"This invoice was settled before accounting was paused.");
                var paid=same.Sum(x=>x.Amount)+JournalReceipts(history).Sum(x=>x.Amount);
                Require(cmd.Amount<=stay.TotalFinalAmount-paid,"Payment exceeds the remaining balance.");
            }
        }
        var receiptKind=cmd.Kind=="Deposit" && stay.status==ReservationLifecycle.CheckedOut ? "Pay" : cmd.Kind;
        var signed=refund?-cmd.Amount:cmd.Amount;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT dbo.StayReceipts(TenantId,HotelId,StayId,RequestId,Fingerprint,BusinessDate,Actor,Kind,Original,Currency,Tender,Amount,Memo)
            VALUES({db.ActiveTenantId},{db.ActiveHotelId},{stay.Id},{cmd.RequestId},{cmd.Hash(db.Actor)},
              {ReservationBookingGuard.HotelToday(db)},{db.Actor},{receiptKind},{cmd.Original},{cmd.Currency},{cmd.Tender},{signed},{cmd.Memo})
            """);
        return refund?"Refund recorded.":receiptKind=="Deposit"?"Advance recorded.":"Payment recorded.";
    }

    private const string PendingPayment="Pending independent approval. Repeat the same details after approval within 30 minutes.";
    private async Task<bool> ApproveMoney(MoneyRequest cmd)
    {
        if(db.Staff is not { } staff) return true;
        var action=cmd.Kind=="Expense"?"expense":"refund";
        var summary=$"{cmd.Kind} {cmd.Currency} {cmd.Amount} · stay {cmd.StayId} · source {cmd.Original} · {cmd.Tender}";
        var retry=System.Text.Json.JsonSerializer.SerializeToNode(cmd)!.AsObject();
        retry.Remove(nameof(cmd.RequestId));
        return await staff.Permit(action,cmd.Amount,cmd.Currency,summary,retry);
    }
}

public sealed record PaymentStatement(FinancialDesk Desk, Reservations Stay, decimal Charges)
{
    public List<JournalRow> History {get;}=Desk.Rows.Where(r=>r.StayId==Stay.Id && r.Currency==Stay.SelectedCurrency).ToList();
    public bool CheckedOut => Stay.status==ReservationLifecycle.CheckedOut;
    public static string Method(string tender) => tender=="Bank"?"Bank transfer":tender;
    public IEnumerable<(string Name,decimal Net)> Methods => Lines
        .Where(x=>x.Row.Currency==Stay.SelectedCurrency)
        .GroupBy(x=>x.Row.Tender).Select(g=>(Method(g.Key),g.Sum(x=>x.Row.Amount)));
    public bool Final => Stay.status==ReservationLifecycle.Finalized;
    public bool Tracked => History.Any(r=>r.Kind is "Invoice" or "OpeningLine");
    public IReadOnlyList<(string Number,StayReceipt Row)> Lines {get;}=
        Desk.Receipts.Select(r=>($"R{r.Id}",r))
        .Concat(FinancialDesk.JournalReceipts(Desk.Rows.Where(r=>r.StayId==Stay.Id)).Select(r=>($"J{r.Id}",r)))
        .OrderBy(x=>x.r.RecordedUtc).ToArray();
    public decimal ItemPaid(int id)
    {
        var receipts=Lines.Where(x=>x.Row.ChargeId==id && x.Row.Currency==Stay.SelectedCurrency).ToList();
        return receipts.Sum(x=>x.Row.Amount)+Lines.Where(x=>x.Row.Original.HasValue &&
            receipts.Any(r=>r.Number[0]==x.Number[0] && r.Row.Id==x.Row.Original)).Sum(x=>x.Row.Amount);
    }
    public decimal ExtrasPaid => Lines.Where(x=>x.Row.ChargeId.HasValue).Select(x=>x.Row.ChargeId!.Value).Distinct().Sum(ItemPaid);
    public decimal Received => Lines.Where(x=>x.Row.Currency==Stay.SelectedCurrency).Sum(x=>x.Row.Amount);
    public decimal OnAccount => History.SelectMany(x=>x.Read()).Where(x=>x.Account.StartsWith("AR|")).Sum(x=>x.Amount);
    public decimal Due => Final && Tracked
        ? Net(History,"Room")+Net(History,"Guest")+Net(History,"Company")+Net(History,"Deposit")
        : Charges-Received;
    public string Status => !Final ? "Draft" : Due<0 ? "Credit" : Due==0 ? OnAccount>0 ? "On account" : "Paid"
        : Received>0 ? "Partly paid" : "Unpaid";
}

public sealed record PaymentAction(PaymentStatement Statement,
    (string Kind,string Label,string Window,long? Source,string? Tender,decimal Limit) Option,
    bool Shift,bool NeedsRate,bool Warning);
