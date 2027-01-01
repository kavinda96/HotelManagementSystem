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
    internal const string Correction="Correction · ";
    internal static bool Corrected(string kind,string? memo) =>
        kind is "Refund" or "RefundDeposit" && memo?.StartsWith(Correction,StringComparison.Ordinal)==true;
    public bool IsRefund => Amount<0 && (Kind is "Refund" or "RefundDeposit") && !Corrected(Kind,Memo);
    public string Label => Corrected(Kind,Memo)
        ? "Payment correction" : ChargeId.HasValue ? $"Payment · item #{ChargeId}" : Kind switch {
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
    private static long ReceiptVersion(IEnumerable<StayReceipt> list) => -1-list.Select(x=>x.Id).DefaultIfEmpty().Max()-list.Count(x=>x.Kind is "MoveDeposit" or "ReceiveDeposit");

    private async Task<List<StayReceipt>> LoadReceipts(int id, Guid token) =>
        await db.Database.SqlQuery<StayReceipt>($"""
            SELECT Id,Original,RequestId,Fingerprint,Currency,Tender,Kind,Amount,RecordedUtc,Memo,Actor
            FROM dbo.EffectiveStayReceipts WHERE TenantId={db.ActiveTenantId} AND HotelId={db.ActiveHotelId}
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

    public async Task ReassignReceipt(int id,int target,long source,long version,Guid request)
    {
        Require(db.RequiresPropertyScope && (db.Rights is {} rights ?
            rights.Has("approve") && rights.Money("MoveDeposit") : db.CanManageProperty),"Transfer approval required.");
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        await Read(true,invoiceStay:id);
        var receipts=await LoadReceipts(id,Guid.Empty);
        Require(Standalone && version==ReceiptVersion(receipts),"Payments changed. Review the advance again.");
        var original=receipts.SingleOrDefault(x=>x.Id==source);
        Require(original is {Kind:"Deposit",ChargeId:null,Amount:>0} && !receipts.Any(x=>x.Original==source),
            "Choose an untouched advance. Split or previously transferred receipts are not eligible.");
        var currency=original!.Currency;
        Require(id!=target && await db.Reservations.AnyAsync(x=>x.Id==id && x.validity==2 && x.status==0 && x.SelectedCurrency==currency)
            && await db.Reservations.AnyAsync(x=>x.Id==target && x.validity==1 && x.status==0 && x.SelectedCurrency==currency),
            "Use a cancelled stay and an active replacement in the same currency.");
        var matched=await db.Database.SqlQuery<int>($"""
            SELECT COUNT(*) AS [Value] FROM dbo.GuestRegistration a JOIN dbo.GuestRegistration b
            ON a.TenantId=b.TenantId AND a.HotelId=b.HotelId AND a.GuestId=b.GuestId
            WHERE a.TenantId={db.ActiveTenantId} AND a.HotelId={db.ActiveHotelId}
            AND a.ReservationId={id} AND b.ReservationId={target} AND a.Slot=1 AND b.Slot=1
            """).SingleAsync();
        Require(matched==1,"Register the same lead guest on both reservations first.");
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT dbo.AdvanceAssignments(TenantId,HotelId,ReceiptId,SourceStay,TargetStay,Actor,RequestId)
            VALUES({db.ActiveTenantId},{db.ActiveHotelId},{source},{id},{target},{db.Actor},{request})
            """);
        ActivityCommit.Add(db,"Advance transferred",$"Reservation #{id} to #{target} · Receipt R{source}");
        await tx.CommitAsync();
    }

    internal async Task LockForTestVoid(int id)
    {
        await LockMode(false);
        await Read(true,invoiceStay:id);
        Receipts=await LoadReceipts(id,Guid.Empty);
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
            Require(source!=null && (cmd.Kind=="Refund"?source.Kind=="Pay":source.Kind is "Deposit" or "ReceiveDeposit")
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
        // The immutable receipt FK keeps refunds on the physical original.
        // EffectiveStayReceipts allocates those refunds to the replacement.
        var origin=stay.Id;
        if(refund && same.Any(r=>r.Id==cmd.Original && r.Kind=="ReceiveDeposit"))
            origin=await db.Database.SqlQuery<int>($"""
                SELECT SourceStay AS [Value] FROM dbo.AdvanceAssignments
                WHERE TenantId={db.ActiveTenantId} AND HotelId={db.ActiveHotelId}
                  AND TargetStay={stay.Id} AND ReceiptId={cmd.Original}
                """).SingleAsync();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT dbo.StayReceipts(TenantId,HotelId,StayId,RequestId,Fingerprint,BusinessDate,Actor,Kind,Original,Currency,Tender,Amount,Memo)
            VALUES({db.ActiveTenantId},{db.ActiveHotelId},{origin},{cmd.RequestId},{cmd.Hash(db.Actor)},
              {ReservationBookingGuard.HotelToday(db)},{db.Actor},{receiptKind},{cmd.Original},{cmd.Currency},{cmd.Tender},{signed},{cmd.Memo})
            """);
        ActivityCommit.Add(db,ActivityCommit.Money(receiptKind,cmd.Memo),$"Reservation #{stay.Id} · Entry {cmd.RequestId:N}");
        return StayReceipt.Corrected(receiptKind,cmd.Memo)?"Correction recorded.":refund?"Refund recorded.":receiptKind=="Deposit"?"Advance recorded.":"Payment recorded.";
    }

    // A single settlement can have up to three tenders. Reuse the normal
    // posting rules and locks, including the stay balance check for every leg.
    internal async Task<string> Split(MoneyRequest cmd, string? second, decimal amount2, string? third, decimal amount3)
    {
        Require(StaffPolicy.Allows(db.Access,"/Finance") && cmd.Kind is "Deposit" or "Pay" &&
            cmd.StayId>0 && cmd.Original==null && cmd.RequestId!=Guid.Empty,"Check the reservation and payment.");
        var parts=new List<(string Method,decimal Amount)> { (cmd.Tender,cmd.Amount-amount2-amount3) };
        if(amount2!=0) parts.Add((second??"",amount2));
        if(amount3!=0) parts.Add((third??"",amount3));
        Require(cmd.Amount<=999999999 && parts.All(p=>p.Method is "Cash" or "Card" or "Bank" &&
            p.Amount>0 && Round(p.Amount)==p.Amount) && parts.Select(p=>p.Method).Distinct().Count()==parts.Count,
            "Use different methods. Additional amounts must leave a positive amount for the first method.");
        var split=string.Join("+",parts.Select(p=>FormattableString.Invariant($"{p.Method}{p.Amount:F2}")));
        // Include the complete split in the first receipt fingerprint for replay checks.
        var memo=$"Split {split} · {cmd.Memo}";
        Require(memo.Length<=200,"Shorten the payment reference.");
        cmd.Memo=memo;
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        cmd.Amount=parts[0].Amount;
        var result=await Record(cmd);
        if(result.StartsWith("Already recorded",StringComparison.Ordinal)) return result;
        foreach(var part in parts.Skip(1))
        {
            await LoadPayments(cmd.StayId!.Value);
            var next=new MoneyRequest { TenantId=cmd.TenantId,HotelId=cmd.HotelId,RequestId=Guid.NewGuid(),
                StayId=cmd.StayId,Kind=cmd.Kind,Version=PaymentVersion,ExpectedDay=cmd.ExpectedDay,
                Currency=cmd.Currency,Window=cmd.Window,Amount=part.Amount,Tender=part.Method,Memo=memo };
            await Record(next);
        }
        await tx.CommitAsync();
        return "Split payment recorded.";
    }

    private sealed class ReceiptSum
    {
        public int StayId {get;set;}
        public string Currency {get;set;}="";
        public decimal Total {get;set;}
    }

    public sealed record Balance(int Id,string Guest,string Currency,string Reason,decimal Amount);
    internal async Task<List<Balance>> Outstanding(int before)
    {
        if(!CanTakePayments() || db.ActiveTenantId==null || db.ActiveHotelId==null)
            throw new UnauthorizedAccessException();
        var reviewVoids=TestStayVoid.Owner(db);
        var stays=await db.Reservations.AsNoTracking().Where(s=>s.Id<before &&
            (reviewVoids && s.validity==TestStayVoid.Voided || s.validity==2 || s.validity==1 && (s.status==2 || s.status==3)))
            .OrderByDescending(s=>s.Id).Take(100).ToListAsync();
        var result=new List<Balance>();
        if(stays.Count==0) return result;
        NextBalance=stays.Count==100 ? stays.Last().Id : null;
        var ids=stays.Select(s=>s.Id).ToArray();
        var invoiceIds=ids.Select(id=>(long?)id).ToArray();
        var posted=await db.BillingTransactions.AsNoTracking()
            .Where(b=>b.tranStatus==1 && invoiceIds.Contains(b.InvoiceNo))
            .GroupBy(b=>b.InvoiceNo).Select(g=>new { Id=g.Key, Total=g.Sum(b=>b.ItemPrice*b.ItemQty)??0m }).ToListAsync();
        var journal=(await db.Database.SqlQuery<JournalRow>($"""
            SELECT Id,RequestId,Fingerprint,BusinessDate,RecordedUtc,Actor,Kind,StayId,Original,Currency,Rate,Memo,[Statistics],Entries
            FROM dbo.FinancialJournal WHERE TenantId={db.ActiveTenantId} AND HotelId={db.ActiveHotelId}
            """).Where(r=>ids.Contains(r.StayId!.Value)).ToListAsync()).ToLookup(r=>r.StayId);
        var sums=(await db.Database.SqlQuery<ReceiptSum>($"""
            SELECT StayId,Currency,SUM(Amount) AS Total FROM dbo.EffectiveStayReceipts
            WHERE TenantId={db.ActiveTenantId} AND HotelId={db.ActiveHotelId} GROUP BY StayId,Currency
            """).Where(r=>ids.Contains(r.StayId)).ToListAsync()).ToLookup(r=>r.StayId);
        foreach(var stay in stays)
        {
            var snapshot=new FinancialDesk(db) { Rows=journal[stay.Id].ToList(),
                Receipts=sums[stay.Id].Select(s=>new StayReceipt { Currency=s.Currency, Amount=s.Total }).ToList() };
            var charges=stay.status==3 ? stay.TotalFinalAmount : posted.FirstOrDefault(p=>p.Id==stay.Id)?.Total??0m;
            var bill=new PaymentStatement(snapshot,stay,charges);
            void Add(string reason,decimal amount,string currency) {
                if(amount!=0) result.Add(new(stay.Id,stay.CustomerName,currency,reason,amount));
            }
            if(stay.validity==TestStayVoid.Voided) {
                Add("Test void · review balance",bill.Due,stay.SelectedCurrency??"");
                Add("Test void · on account",bill.OnAccount,stay.SelectedCurrency??"");
                foreach(var group in bill.Lines.Where(x=>x.Row.Currency!=stay.SelectedCurrency).GroupBy(x=>x.Row.Currency))
                    Add("Test void · review balance",-group.Sum(x=>x.Row.Amount),group.Key);
                continue;
            }
            if(stay.validity==2) {
                foreach(var group in bill.Lines.GroupBy(x=>x.Row.Currency))
                    Add("Cancelled · review refund",-group.Sum(x=>x.Row.Amount),group.Key);
                continue;
            }
            Add(bill.Due<0?"Credit":bill.Received>0?"Partly paid":"Unpaid",bill.Due,stay.SelectedCurrency??"");
            Add("On account",bill.OnAccount,stay.SelectedCurrency??"");
        }
        return result;
    }
    internal int? NextBalance {get;private set;}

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
        Desk.Receipts.Select(r=>(r.Id<0?$"Transfer R{-r.Id}":$"R{r.Id}",r))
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
