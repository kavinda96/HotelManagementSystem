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
public sealed record CloseSummary(NightCounts Rooms,NightCounts Beds);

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
    public string Hash(string actor) => Convert.ToHexString(SHA256.HashData(
        Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new {actor, request=this}))));
}

public sealed class FinanceError(string message) : Exception(message);

public static class JournalRules
{
    public static void Authorize(string kind,bool manager,bool cashier)
    {
        if(kind is "Open" or "Rate" or "Close" or "ApproveVariance" or "Refund" or "RefundDeposit"
            or "Reverse" or "InvoiceAR" or "MoveDeposit" or "Complimentary" or "ServiceCharge" or "Opening")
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

    public static Posting[] Allocate(MoneyRequest request, IEnumerable<JournalRow> history, decimal rate)
    {
        var rows=history.Where(x=>x.StayId==request.StayId && x.Currency==request.Currency).ToList();
        decimal amount=request.Amount;
        Require(amount>0 && amount<=999999999m && amount==Round(amount),"Enter a positive amount with at most two decimals.");
        Require(request.Tender is "Cash" or "Card" or "Bank","Choose a tender.");
        string[] windows=["Guest","Room","Company"];
        Require(windows.Contains(request.Window) && windows.Contains(request.Destination),"Unknown folio.");
        string window=request.Window;
        var balance=Net(rows,window);
        var deposit=-Net(rows,"Deposit");
        switch(request.Kind)
        {
            case "Deposit": return Balance(rate,(request.Tender,amount),("Deposit",-amount));
            case "RefundDeposit":
                Require(amount<=deposit,"Refund exceeds unapplied credit.");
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
                Require(amount<=remaining && Net([payment!],window)<0,"Match the original tender and folio. Check refundable balance.");
                return Balance(rate,(window,amount),(request.Tender,-amount));
            default: throw new FinanceError("Unknown settlement action.");
        }
    }
}
