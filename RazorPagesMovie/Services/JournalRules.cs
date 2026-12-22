using System.Text.Json;
using System.Security.Cryptography;
using System.Text;

namespace RazorPagesMovie.Services;

public sealed record Posting(string Account, decimal Amount, decimal Functional);

public sealed record NightCounts(int Available,int Occupied,int Sold,decimal Revenue)
{
    public decimal? Occupancy => Available==0?null:JournalRules.Round(100m*Occupied/Available);
    public decimal? Adr => Sold==0?null:JournalRules.Round(Revenue/Sold);
    public decimal? RevPar => Available==0?null:JournalRules.Round(Revenue/Available);
    public void Validate()
    {
        JournalRules.Require(Available>=0 && Occupied>=0 && Occupied<=Available && Sold>=0 && Sold<=Available &&
            Revenue==JournalRules.Round(Revenue) && (Sold>0 || Revenue==0),"Verify inventory counts and revenue allocation.");
    }
}
public sealed record CloseSummary(NightCounts Rooms,NightCounts Beds,
    decimal RoomCorrections=0,decimal BedCorrections=0)
{
    public long[]? UncountedShifts {get;init;}
}

public sealed record TaxBasis(decimal GrossBeforeDiscount,decimal DiscountPercent,decimal IncludedBeforeDiscount,
    decimal RecognizedTax,decimal PreviouslyPostedTax,bool Agency);
public sealed record UnitSale(int RoomId,Guid? BedId,bool Sold);
public sealed record BedOffer(int RoomId,Guid BedId);
public sealed record OpeningLine(int? Reservation,string Account,decimal Value);
public sealed record Reconciliation(string Tender,decimal Expected,decimal Observed)
{
    public decimal Difference => Observed-Expected;
}

public sealed class JournalRow
{
    public long Id { get; set; }
    public Guid RequestId { get; set; }
    public string Fingerprint { get; set; } = "";
    public DateTime BusinessDate { get; set; }
    public DateTime RecordedUtc { get; set; }
    public string Actor { get; set; } = "";
    public string Kind { get; set; } = "";
    public int? StayId { get; set; }
    public long? Original { get; set; }
    public string Currency { get; set; } = "";
    public decimal Rate { get; set; }
    public string Memo { get; set; } = "";
    public string? Statistics { get; set; }
    public string Entries { get; set; } = "[]";
    public Posting[] Read() => JsonSerializer.Deserialize<Posting[]>(Entries)!;
}

public sealed class MoneyRequest
{
    public Guid RequestId { get; set; }
    public Guid? TenantId { get; set; }
    public Guid? HotelId { get; set; }
    public long Version { get; set; }
    public string Kind { get; set; } = "";
    public int? StayId { get; set; }
    public long? Original { get; set; }
    public string Currency { get; set; } = "";
    public string Tender { get; set; } = "Cash";
    public string Window { get; set; } = "Guest";
    public string Destination { get; set; } = "Company";
    public string? Debtor { get; set; }
    public DateTime? Due { get; set; }
    public decimal Amount { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool StartShift {get;set;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DateTime? ExpectedDay {get;set;}
    public decimal Rate { get; set; }
    public string? Memo { get; set; }
    public int? RoomsAvailable {get;set;}
    public int? RoomsOccupied {get;set;}
    public int? RoomsSold {get;set;}
    public int? BedsAvailable {get;set;}
    public int? BedsOccupied {get;set;}
    public int? BedsSold {get;set;}
    public decimal? BedRevenue {get;set;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? ReplacementStayId {get;set;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? OpeningLines {get;set;}
    public string Hash(string actor) => Convert.ToHexString(SHA256.HashData(
        Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new {actor, request=this}))));
}

public sealed class FinanceError(string message) : Exception(message);

public static class JournalRules
{
    public static bool Paused(IEnumerable<JournalRow> rows) =>
        rows.LastOrDefault(x=>x.Kind is "Open" or "Pause" or "Resume")?.Kind=="Pause";

    public static void CheckMode(IEnumerable<JournalRow> rows, string kind)
    {
        Require(Paused(rows)==(kind=="Resume"),
            "Accounting is paused or the mode has changed. Reload Finance.");
    }

    public static void CheckPause(List<JournalRow> history, DateTime day)
    {
        Require(!history.Any(x=>x.BusinessDate==day && x.Kind is not ("Open" or "Resume" or "Pause")),
            "Close the current business day before pausing accounting.");
        var balances=history.SelectMany(row=>row.Read().Select(line=>
            new { row.StayId, row.Currency, line.Account, line.Amount, line.Functional }));
        Require(!balances.Where(x=>x.Account is "Room" or "Guest" or "Company" or "Deposit"
                || x.Account.StartsWith("AR|",StringComparison.Ordinal))
            .GroupBy(x=>(x.StayId,x.Currency,x.Account))
            .Any(g=>g.Sum(x=>x.Amount)!=0 || g.Sum(x=>x.Functional)!=0),
            "Settle outstanding folios, deposits and receivables before pausing.");
    }

    public static void Authorize(string kind,bool manager,bool cashier)
    {
        if(kind is "Open" or "Pause" or "Resume" or "Rate" or "Close" or "ApproveVariance" or "Refund" or "RefundDeposit"
            or "Reverse" or "InvoiceAR" or "MoveDeposit" or "Complimentary" or "ServiceCharge" or "Opening" or "CarryForward" or "Reconcile")
            Require(manager,"Manager authorisation is required.");
        else Require(manager || cashier,"Cashier access required.");
    }

    public static decimal ServiceFee(decimal basis, decimal percent)
    {
        Require(basis>0 && percent>0 && percent<=100 && Round(percent)==percent,
            "Enter a service percentage above zero and up to 100.");
        var fee=Round(basis*percent/100m);
        Require(fee>0,"Service charge rounds to zero.");
        return fee;
    }

    public static (Posting[] Source,Posting[] Target) MoveCredit(decimal available,decimal amount,decimal rate)
    {
        Require(amount>0 && amount<=available,"Transfer exceeds unapplied credit.");
        return (Balance(rate,("Deposit",amount),("Deposit clearing",-amount)),
            Balance(rate,("Deposit clearing",amount),("Deposit",-amount)));
    }

    public static CloseSummary Inventory(IEnumerable<int> sellable,IEnumerable<BedOffer> offers,
        IReadOnlyList<UnitSale> sales,decimal roomRevenue,decimal bedRevenue,
        decimal roomCorrections=0,decimal bedCorrections=0)
    {
        var rooms=sellable.ToHashSet();
        var beds=offers.Where(b=>rooms.Contains(b.RoomId)).ToHashSet();
        var soldBeds=sales.Where(s=>s.BedId.HasValue).ToList();
        var whole=sales.Where(s=>!s.BedId.HasValue).ToList();
        var privateRooms=whole.Select(s=>s.RoomId).ToHashSet();
        var shared=soldBeds.Select(s=>s.RoomId).ToHashSet();
        Require(privateRooms.IsSubsetOf(rooms) && !privateRooms.Overlaps(shared) &&
            whole.Count==privateRooms.Count && soldBeds.Select(s=>s.BedId).Distinct().Count()==soldBeds.Count &&
            soldBeds.All(s=>beds.Contains(new(s.RoomId,s.BedId!.Value))),
            "Resolve blocked, duplicate or retired units before close.");
        // An unsold dual-use room contributes only to its bed pool.
        var bedRooms=beds.Select(b=>b.RoomId).ToHashSet();
        var room=new NightCounts(rooms.Count(r=>privateRooms.Contains(r)||!bedRooms.Contains(r)),
            whole.Count,whole.Count(x=>x.Sold),roomRevenue);
        var bed=new NightCounts(beds.Count(b=>!privateRooms.Contains(b.RoomId)),
            soldBeds.Count,soldBeds.Count(x=>x.Sold),bedRevenue);
        room.Validate();
        bed.Validate();
        return new(room,bed,roomCorrections,bedCorrections);
    }

    public static OpeningLine[] ParseOpening(string? input,decimal debitControl)
    {
        Require(!string.IsNullOrWhiteSpace(input) && input.Length<=16000,"Enter opening lines.");
        var lines=new List<OpeningLine>();
        foreach(var row in input!.Split('\n',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries))
        {
            var fields=row.Split(',',StringSplitOptions.TrimEntries);
            Require(fields.Length==3,"Each opening row needs reservation, account and signed amount.");
            var parsed=decimal.TryParse(fields[2],System.Globalization.NumberStyles.AllowLeadingSign |
                System.Globalization.NumberStyles.AllowDecimalPoint,System.Globalization.CultureInfo.InvariantCulture,out var value);
            Require(parsed && value!=0 && Math.Abs(value)<=999999999m && value==Round(value),"Invalid opening value.");
            int? stay=null;
            if(fields[1] is "Guest" or "Room" or "Company" or "Deposit")
            {
                Require(int.TryParse(fields[0],out var id) && id>0 && (fields[1]=="Deposit" ? value<0 : value>0),
                    "Check reservation number and credit or debit sign.");
                stay=id;
            }
            else Require(fields[0]=="-" && (fields[1]=="Opening equity" ||
                (fields[1] is "Safe" or "Bank" or "Card" && value>0)),"Unsupported opening account.");
            lines.Add(new(stay,fields[1],value));
        }
        Require(lines.Count is >=2 and <=250 && lines.DistinctBy(x=>(x.Reservation,x.Account)).Count()==lines.Count &&
            lines.Sum(x=>x.Value)==0 && lines.Sum(x=>Math.Max(x.Value,0))==debitControl,
            "Opening must match the debit control, balance to zero and contain unique lines.");
        return lines.ToArray();
    }

    public static decimal Round(decimal value) => decimal.Round(value,2,MidpointRounding.AwayFromZero);
    public static void Require(bool condition,string message)
    {
        if(!condition) throw new FinanceError(message);
    }

    // Positive is debit. Round each converted leg once and expose any residual.
    public static Posting[] Balance(decimal rate, params (string Account,decimal Amount)[] items)
    {
        Require(rate>0 && items.Sum(x=>x.Amount)==0 && items.All(x=>Round(x.Amount)==x.Amount),
            "Unbalanced or imprecise posting.");
        var lines=items.Where(x=>x.Amount!=0).Select(x=>new Posting(x.Account,x.Amount,Round(rate*x.Amount))).ToList();
        var residual=lines.Sum(x=>x.Functional);
        if(residual!=0) lines.Add(new("FX rounding",0,-residual));
        return lines.ToArray();
    }

    public static decimal Net(IEnumerable<JournalRow> rows,string account) =>
        rows.SelectMany(x=>x.Read()).Where(x=>x.Account==account).Sum(x=>x.Amount);

    // Realise translation differences when a foreign balance is fully cleared.
    public static Posting[] ClearFx(Posting[] entries,IEnumerable<JournalRow> history)
    {
        var result=entries.ToList();
        var prior=history.SelectMany(x=>x.Read()).ToList();
        foreach(var line in entries.Where(x=>x.Account is "Room" or "Guest" or "Company" or "Deposit"
            || x.Account.StartsWith("AR|")))
        {
            var account=prior.Where(x=>x.Account==line.Account).ToList();
            if(account.Sum(x=>x.Amount)+line.Amount!=0) continue;
            var difference=account.Sum(x=>x.Functional)+line.Functional;
            if(difference==0) continue;
            result.Add(new(line.Account,0,-difference));
            result.Add(new("FX gain or loss",0,difference));
        }
        return result.ToArray();
    }

    // Only settle the guest's own invoice. Company credit needs explicit routing.
    public static Posting[] ApplyAdvance(IEnumerable<JournalRow> stay, decimal rate)
    {
        var rows=stay.ToArray();
        var credit=-Net(rows,"Deposit");
        Require(credit>=0,"Review negative advance balance.");
        var room=Math.Min(credit,Math.Max(0,Net(rows,"Room")));
        var guest=Math.Min(credit-room,Math.Max(0,Net(rows,"Guest")));
        return ClearFx(Balance(rate,("Deposit",room+guest),("Room",-room),("Guest",-guest)),rows);
    }

    public static Posting[] Allocate(MoneyRequest request, IEnumerable<JournalRow> history, decimal rate)
    {
        var rows=history.Where(x=>x.StayId==request.StayId && x.Currency==request.Currency).ToList();
        decimal amount=request.Amount;
        Require(amount>0 && amount<=999999999m && amount==Round(amount),"Enter a positive amount with at most two decimals.");
        Require(request.Tender is "Cash" or "Card" or "Bank","Choose a tender.");
        string[] windows=["Guest","Room","Company"];
        if(request.Window=="Auto" && request.Kind is "Pay" or "Refund")
        {
            var refund=request.Kind=="Refund";
            var pool=rows;
            if(refund)
            {
                var applied=rows.Any(x=>x.Kind=="Deposit" && x.Id==request.Original);
                Require((applied || rows.Any(x=>x.Kind=="Pay" && x.Id==request.Original)) &&
                    !rows.Any(x=>x.Kind=="Reverse" && x.Original==request.Original),"Choose a valid receipt.");
                pool=rows.Where(x=>x.Id==request.Original || x.Original==request.Original).ToList();
                Require(Net(pool,request.Tender)>=amount,"Check original payment method and remaining balance.");
                if(applied)
                {
                    Require(rows.Any(x=>x.Kind=="Invoice") && Net(rows,"Deposit")==0,
                        "Resolve unapplied credit before refunding an applied payment.");
                    var deposits=rows.Where(x=>x.Kind=="Deposit").Select(x=>x.Id).ToHashSet();
                    pool=rows.Where(x=>x.Kind=="Apply" ||
                        (x.Kind=="Refund" && x.Original.HasValue && deposits.Contains(x.Original.Value))).ToList();
                }
            }
            var sign=refund?-1:1;
            var room=Math.Min(amount,Math.Max(0,sign*Net(pool,"Room")));
            var guest=amount-room;
            Require(guest<=Math.Max(0,sign*Net(pool,"Guest")),"Amount exceeds remaining balance.");
            return Balance(rate,(request.Tender,sign*amount),("Room",-sign*room),("Guest",-sign*guest));
        }
        Require(windows.Contains(request.Window) && windows.Contains(request.Destination),"Unknown folio.");
        string window=request.Window;
        var balance=Net(rows,window);
        var deposit=-Net(rows,"Deposit");
        switch(request.Kind)
        {
            case "Deposit": return Balance(rate,(request.Tender,amount),("Deposit",-amount));
            case "RefundDeposit":
                Require(amount<=deposit,"Refund exceeds unapplied credit.");
                if(request.Original is long source)
                {
                    var receipt=rows.SingleOrDefault(x=>x.Id==source && x.Kind=="Deposit");
                    Require(receipt!=null && !rows.Any(x=>x.Kind=="Reverse" && x.Original==source)
                        && amount<=Net(rows.Where(x=>x.Id==source || x.Original==source),request.Tender),
                        "Check the advance receipt, original tender and remaining amount.");
                }
                else Require(!rows.Any(x=>x.Kind=="Deposit") ||
                    amount<=-Net(rows.Where(x=>x.Kind is "OpeningLine" or "ReceiveDeposit" ||
                        (x.Kind=="RefundDeposit" && x.Original==null)),"Deposit"),
                    "Choose the original advance receipt.");
                return Balance(rate,("Deposit",amount),(request.Tender,-amount));
            case "Complimentary":
                Require(amount<=balance,"Allowance exceeds outstanding charges.");
                return Balance(rate,("Complimentary",amount),(window,-amount));
            case "Pay":
            case "Apply":
            case "Transfer":
            case "InvoiceAR":
                Require(amount<=balance,"Amount exceeds this folio balance.");
                var debit=request.Tender;
                if(request.Kind=="Apply")
                {
                    Require(amount<=deposit,"Insufficient deposit.");
                    debit="Deposit";
                }
                if(request.Kind=="Transfer")
                {
                    Require(window!=request.Destination,"Select another folio.");
                    debit=request.Destination;
                }
                if(request.Kind=="InvoiceAR")
                {
                    Require(!string.IsNullOrWhiteSpace(request.Debtor) && request.Debtor.Length<=60 &&
                        !request.Debtor.Contains('|') && request.Due.HasValue,"Enter debtor reference and due date.");
                    debit=$"AR|{request.Due:yyyy-MM-dd}|{request.Debtor!.Trim()}";
                }
                return Balance(rate,(debit,amount),(window,-amount));
            case "Collect":
                var ar=rows.SingleOrDefault(x=>x.Id==request.Original && x.Kind=="InvoiceAR")?.Read()
                    .SingleOrDefault(x=>x.Account.StartsWith("AR|"))?.Account;
                var reversed=rows.Where(x=>x.Kind=="Reverse").Select(x=>x.Original).ToHashSet();
                var outstanding=rows.Where(x=>x.Id==request.Original ||
                    (x.Original==request.Original && x.Kind=="Collect" && !reversed.Contains(x.Id)));
                Require(ar!=null && !reversed.Contains(request.Original) && amount<=Net(outstanding,ar)
                    && amount<=Net(rows,ar),"Select an open receivable with sufficient balance.");
                return Balance(rate,(request.Tender,amount),(ar!,-amount));
            case "Refund":
                var payment=rows.SingleOrDefault(x=>x.Id==request.Original && x.Kind=="Pay");
                Require(payment!=null && !rows.Any(x=>x.Original==payment.Id && x.Kind=="Reverse"),
                    "Select an unreversed payment.");
                var remaining=Net(rows.Where(x=>x.Id==payment!.Id || x.Original==payment.Id),request.Tender);
                Require(amount<=remaining && amount<=-Net(rows.Where(x=>x.Id==payment!.Id || x.Original==payment.Id),window),"Match the original tender and folio. Check refundable balance.");
                return Balance(rate,(window,amount),(request.Tender,-amount));
            default: throw new FinanceError("Unknown settlement action.");
        }
    }
}
