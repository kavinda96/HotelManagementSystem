using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using static RazorPagesMovie.Services.JournalRules;

namespace RazorPagesMovie.Services;

public sealed partial class FinancialDesk(RazorPagesMovieContext db)
{
    public List<JournalRow> Rows { get; private set; }=[];
    public DateTime AuditDate { get; private set; }
    public DateTime Day { get; private set; }
    public string Base => Rows.FirstOrDefault()?.Currency ?? "";
    public bool CanImportOpening => Base!="" && !IsPaused &&
        Rows.All(x=>x.Kind is "Open" or "Pause" or "Resume");
    public bool IsPaused => Paused(Rows);

    // Serialize changes of mode with finalization. Ordinary cashier operations
    // never request this lock. Keep it until the billing transaction commits.
    private async Task LockMode(bool changing)
    {
        var resource=$"AccountingMode/{db.ActiveTenantId}/{db.ActiveHotelId}";
        var mode=changing ? "Exclusive" : "Shared";
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @result int;
            EXEC @result=sys.sp_getapplock @Resource={resource}, @LockMode={mode},
                @LockOwner='Transaction', @LockTimeout=5000;
            IF @result<0 THROW 51001,'Accounting mode is changing. Retry.',1;
            """);
    }

    internal bool CanTakePayments() => db.RequiresPropertyScope &&
        (db.Rights==null ? StaffPolicy.Billing(db.Access,"OnGetAsync") : db.Rights.Has("receipts") || db.Rights.Has("refund"));

    internal static async Task<bool> AutomaticMode(RazorPagesMovieContext context)
    {
        if(context.ActiveTenantId==null || context.ActiveHotelId==null)return false;
        if(context.Staff?.State.AutomaticShifts is bool preference)return preference;
        // Jobs have no signed-in staff directory. Legacy installations may predate StaffControl.
        if(context.Staff==null && await context.Database.SqlQuery<int>(
            $"SELECT CASE WHEN OBJECT_ID('dbo.StaffControl','U') IS NULL THEN 0 ELSE 1 END AS [Value]").SingleAsync()==1)
        {
        var configured=await context.Database.SqlQuery<string>($"""
            SELECT COALESCE(JSON_VALUE(Document,'$.AutomaticShifts'),'') AS [Value]
            FROM dbo.StaffControl WHERE TenantId={context.ActiveTenantId} AND HotelId={context.ActiveHotelId}
            """).SingleOrDefaultAsync();
        if(!string.IsNullOrEmpty(configured))return configured=="true";
        }
        return context.Database.GetDbConnection().Database.Equals("HotelBlueSkyDev",StringComparison.OrdinalIgnoreCase)
            && await context.Set<Hotel>().AnyAsync(h=>h.TenantId==context.ActiveTenantId && h.Id==context.ActiveHotelId && h.Code=="blue-sky");
    }

    public bool AutomaticShifts { get; private set; }

    // A day boundary ends a shift without pretending a cashier counted or banked cash.
    // Cash left in the drawer remains with that cashier until an actual Count.
    private Task<decimal> Drawer(string currency) => db.Database.SqlQuery<decimal>($"""
        SELECT COALESCE(SUM(l.Amount),0) AS [Value]
        FROM dbo.FinancialJournal j
        CROSS APPLY OPENJSON(j.Entries) WITH(Account nvarchar(100) '$.Account',Amount decimal(28,2) '$.Amount') l
        WHERE j.TenantId={db.ActiveTenantId} AND j.HotelId={db.ActiveHotelId}
          AND j.Actor={db.Actor} AND j.Currency={currency} AND l.Account='Cash'
        """).SingleAsync();

    internal static DateTime PostingDate(DateTime oldest,DateTime today,bool automatic,bool closing) =>
        automatic && !closing && oldest<today ? today : oldest;

    internal static void CheckPostingDay(string kind,bool automatic,DateTime businessDay,DateTime hotelDay)
    {
        if(automatic && kind is "Deposit" or "Pay" or "Collect" or "Refund" or "RefundDeposit" or "Expense" or "Float")
            Require(businessDay.Date==hotelDay.Date,
                $"Payment not recorded. Accounting is on {businessDay:dd MMM yyyy}. Review night audit in Finance and refresh before recording money.");
    }

    internal static long[] ClosingShifts(IEnumerable<JournalRow> rows,DateTime day,bool scheduled,bool automatic)
    {
        var openings=rows.Where(x=>x.BusinessDate==day && x.Kind is "Float" or "Count")
            .GroupBy(x=>(x.Actor,x.Currency)).Select(g=>g.MaxBy(x=>x.Id)!)
            .Where(x=>x.Kind=="Float").Select(x=>x.Id).ToArray();
        Require(openings.Length==0 || (scheduled && automatic),"Close every shift.");
        return openings;
    }

    internal bool ShiftOpen(string currency) =>
        Rows.LastOrDefault(x=>x.BusinessDate==Day && x.Actor==db.Actor && x.Currency==currency && x.Kind is "Float" or "Count")?.Kind=="Float";

    private async Task<bool> IsEnabledAsync()
    {
        if(!db.RequiresPropertyScope || db.ActiveHotelId==null || db.ActiveTenantId==null) return false;
        // The mode lock protects the decision during checkout. Do not retain
        // journal range locks while waiting for the cashier lock.
        var state=await db.Database.SqlQuery<string>($"""
            SELECT TOP (1) Kind AS [Value] FROM dbo.FinancialJournal WITH (READCOMMITTEDLOCK)
            WHERE TenantId={db.ActiveTenantId} AND HotelId={db.ActiveHotelId}
                AND Kind IN ('Open','Pause','Resume') ORDER BY Id DESC
            """).ToListAsync();
        return state.SingleOrDefault() is "Open" or "Resume";
    }

    public sealed record StayReference(int? PartnerId, bool CheckoutPayment=false);

    public long Version => Rows.LastOrDefault()?.Id ?? 0;
    internal bool NeedsRate(string? currency) => !Standalone && currency!=Base && Exchange==0;
    internal bool MaySetRate => db.Rights?.Money("Rate")??db.CanManageProperty;
    internal bool MayOpenShift => db.Rights?.Money("Float")??CanTakePayments();
    internal string RateHint(string? currency) =>
        $"Set the {Base} rate for 1 {currency} for {Day:dd MMM yyyy} in Finance before recording money.";
    private decimal Exchange => Rows.LastOrDefault(x=>x.Kind=="Rate" && x.BusinessDate==Day)?.Rate ?? 0;
    private decimal Rate(string currency) => currency==Base ? 1 : Exchange;

    public async Task Read(bool exclusive=false,MoneyRequest? command=null,int? invoiceStay=null,DateTime? report=null)
    {
        await ReadCore(exclusive, command, invoiceStay, report, false);
    }

    private async Task ReadCore(bool exclusive, MoneyRequest? command, int? invoiceStay, DateTime? report, bool audit)
    {
        if((!audit && !StaffPolicy.Allows(db.Access,"/Finance")) || !db.RequiresPropertyScope || db.ActiveHotelId==null || db.ActiveTenantId==null ||
            string.IsNullOrWhiteSpace(db.Actor)) throw new UnauthorizedAccessException();
        if(exclusive)
        {
            var key=$"Finance/{db.ActiveTenantId}/{db.ActiveHotelId}";
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DECLARE @result int;
                EXEC @result=sys.sp_getapplock @Resource={key}, @LockMode='Exclusive',
                    @LockOwner='Transaction', @LockTimeout=5000;
                IF @result<0 THROW 51001,'Finance is busy. Refresh before retry.',1;
                """);
        }
        AutomaticShifts=await AutomaticMode(db);
        var limited=exclusive || report.HasValue || invoiceStay.HasValue;
        var stay=invoiceStay??command?.StayId;
        var token=command?.RequestId??Guid.Empty;
        var target=command?.ReplacementStayId;
        Rows=await db.Database.SqlQuery<JournalRow>($"""
            SELECT Id,RequestId,Fingerprint,BusinessDate,RecordedUtc,Actor,Kind,StayId,Original,Currency,Rate,Memo,[Statistics],Entries
            FROM dbo.FinancialJournal WHERE TenantId={db.ActiveTenantId} AND HotelId={db.ActiveHotelId}
            AND ({limited}=0 OR Kind IN ('Open','Pause','Resume') OR RequestId={token} OR StayId={stay} OR StayId={target}
                OR BusinessDate={report}
                OR (Kind='Reverse' AND Original IN (SELECT Id FROM dbo.FinancialJournal
                    WHERE TenantId={db.ActiveTenantId} AND HotelId={db.ActiveHotelId} AND BusinessDate={report}))
                OR BusinessDate>(SELECT MAX(BusinessDate) FROM dbo.FinancialJournal
                    WHERE TenantId={db.ActiveTenantId} AND HotelId={db.ActiveHotelId} AND Kind='Close')
                OR Id>=(SELECT ISNULL(MAX(Id),0) FROM dbo.FinancialJournal
                    WHERE TenantId={db.ActiveTenantId} AND HotelId={db.ActiveHotelId} AND Kind='Close'))
            ORDER BY Id
            """).ToListAsync();
        var boundary=Rows.LastOrDefault(x=>x.Kind is "Open" or "Resume" or "Close");
        AuditDate=boundary==null ? ReservationBookingGuard.HotelToday(db)
            : boundary.BusinessDate.AddDays(boundary.Kind=="Close" ? 1 : 0);
        // A late close can be appended after today's receipts. The audit cursor and
        // the hotel-local date for front-desk transactions advance independently.
        Day=PostingDate(AuditDate,ReservationBookingGuard.HotelToday(db),AutomaticShifts,
            audit || command?.Kind=="Close");
    }

    private async Task Write(MoneyRequest cmd,decimal rate,Posting[] entries, object? stats=null)
    {
        Require(rate>0 && rate<=1000000 && decimal.Round(rate,6)==rate,"Record a valid daily conversion rate first.");
        Require(entries.Sum(x=>x.Amount)==0 && entries.Sum(x=>x.Functional)==0,"Journal does not balance.");
        var json=JsonSerializer.Serialize(entries);
        var fx=new Microsoft.Data.SqlClient.SqlParameter("@fx",SqlDbType.Decimal){Precision=18,Scale=6,Value=rate};
        string? statistics=stats==null?null:JsonSerializer.Serialize(stats);
        var memo=cmd.Memo?.Trim()??"";
        if(cmd.Kind=="ServiceCharge") memo=$"{cmd.Amount:0.##}% · {memo}";
        if(cmd.Kind=="MoveDeposit") memo=$"To #{cmd.ReplacementStayId} · {memo}";
        Require(memo.Length<=200,"Shorten the memo.");
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO dbo.FinancialJournal
                (TenantId,HotelId,RequestId,Fingerprint,BusinessDate,Actor,Kind,StayId,Original,Currency,Rate,Memo,[Statistics],Entries)
            VALUES ({db.ActiveTenantId},{db.ActiveHotelId},{cmd.RequestId},{cmd.Hash(db.Actor)},{Day},{db.Actor},
                {cmd.Kind},{cmd.StayId},{cmd.Original},{cmd.Currency},{fx},{memo},{statistics},{json})
            """);
        ActivityCommit.Add(db,ActivityCommit.Money(stats is StayReference {CheckoutPayment:true} && cmd.Kind=="Deposit"?"Pay":cmd.Kind,memo),
            (cmd.StayId>0?$"Reservation #{cmd.StayId} · ":"")+$"Entry {cmd.RequestId:N}");
    }

    public async Task<string> Execute(MoneyRequest cmd, bool allowOpening=false, bool automaticClose=false)
    {
        Require(StaffPolicy.Allows(db.Access,"/Finance"),"Finance access required.");
        Require(cmd.Kind is not ("Open" or "Resume") || allowOpening,
            "Opening accounting is disabled in this environment.");
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var result=await Record(cmd,automaticClose:automaticClose);
        await tx.CommitAsync();
        return result;
    }

    // A booking with a confirmed receipt and its journal must commit together.
    internal async Task BookingAdvance(Reservations stay, MoneyRequest receipt)
    {
        Require(db.Database.CurrentTransaction!=null && stay.Id>0 && receipt.Kind=="Deposit" &&
            receipt.Amount>0 && receipt.Currency==stay.SelectedCurrency,"Check the booking advance.");
        receipt.StayId=stay.Id;
        await LockMode(false);
        await Record(receipt,true);
    }

    internal async Task CollectItem(Reservations stay,Bill line,MoneyRequest cmd)
    {
        Require(db.RequiresPropertyScope && (db.CanManageProperty || db.Access.HasFlag(StaffAccess.Cashier))
            && db.Database.CurrentTransaction!=null && stay.validity==1 &&
            stay.status is ReservationLifecycle.CheckedIn or ReservationLifecycle.CheckedOut,
            "An authorised cashier and an active stay are required.");
        Require(line.Id>0 && line.InvoiceNo==stay.Id && line.tranStatus==1 && line.Category is "1" or "2" or "3" or "4" or "5"
            && !string.IsNullOrWhiteSpace(line.BillingItem) && cmd.Currency==stay.SelectedCurrency,
            "Check the item and currency.");
        await LockMode(false);
        await LoadPayments(stay.Id);
        Require(cmd.Version==PaymentVersion && (Standalone ? cmd.ExpectedDay==null : cmd.ExpectedDay==Day),
            "Payments changed. Refresh the bill before collecting money.");
        var statement=new PaymentStatement(this,stay,0m);
        var amount=(line.ItemPrice*line.ItemQty??0m)-statement.ItemPaid(line.Id);
        Require(amount>0 && amount==cmd.Amount && Round(amount)==amount,
            "Amount changed or already paid. Check the folio.");
        cmd.Kind="Deposit";
        cmd.StayId=stay.Id;
        cmd.Memo=StayReceipt.ExtraPrefix+line.Id;
        var result=await Record(cmd,itemPayment:true);
        Require(!result.StartsWith("Already recorded",StringComparison.Ordinal),"Payment already recorded. Refresh the bill.");
    }

    // Only reachable from a fresh job scope. No staff grants or client-supplied commands.
    internal static async Task<bool> AuditDay(RazorPagesMovieContext context, Guid tenant, Guid hotel, CancellationToken token)
    {
        await context.BindJobAsync(tenant, hotel, token);
        context.Actor="system:night-audit";
        var today=ReservationBookingGuard.HotelToday(context);
        var boundary=await context.Database.SqlQuery<DateTime>($"""
            SELECT TOP (1) CASE WHEN Kind='Close' THEN DATEADD(day,1,BusinessDate)
              WHEN Kind='Pause' THEN {today} ELSE BusinessDate END AS [Value]
            FROM dbo.FinancialJournal WHERE TenantId={tenant} AND HotelId={hotel}
              AND Kind IN ('Open','Resume','Close','Pause') ORDER BY Id DESC
            """).ToListAsync(token);
        if(boundary.Count==0 || boundary[0]>=today) return false;
        await using var tx=await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
        var desk=new FinancialDesk(context);
        await desk.ReadCore(true,null,null,null,true);
        if(desk.IsPaused || desk.Base=="" || desk.Day!=boundary[0] || desk.Day>=today) return false;
        await desk.Record(new MoneyRequest {
            TenantId=tenant, HotelId=hotel, ExpectedDay=desk.Day, Version=desk.Version,
            Kind="Close", Currency=desk.Base, RequestId=Guid.NewGuid(), Memo="Scheduled night audit"
        }, audit:true);
        await tx.CommitAsync(token);
        return true;
    }

    private async Task<string> Record(MoneyRequest cmd,bool newBooking=false,bool itemPayment=false,bool audit=false,bool automaticClose=false)
    {
        if(cmd.Kind is "Open" or "Pause" or "Resume")
        {
            Require(db.CanManageProperty && db.RequiresPropertyScope && db.ActiveTenantId!=null &&
                db.ActiveHotelId!=null,"Manager and property required.");
            await LockMode(true);
        }
        if(!audit) await Read(true,cmd);
        Require(itemPayment || cmd.Memo?.Trim().StartsWith(StayReceipt.ExtraPrefix,StringComparison.Ordinal)!=true,
            "Reserved payment reference.");
        Require(!string.IsNullOrWhiteSpace(cmd.Memo),"Enter a reason or reference.");
        Require(cmd.HotelId==db.ActiveHotelId && cmd.TenantId==db.ActiveTenantId,"Property changed. Reload finance.");
        Require(cmd.RequestId!=Guid.Empty,"Reload this form.");
        if(audit) Require(cmd.Kind=="Close" && db.Actor=="system:night-audit","Night audit only.");
        else if(db.Rights is { } rights) Require(rights.Money(cmd.Kind),"This transaction is restricted.");
        else Authorize(cmd.Kind,db.CanManageProperty,db.Access.HasFlag(StaffAccess.Cashier));
        Require(cmd.Kind=="MoveDeposit" || cmd.ReplacementStayId==null,"Clear the replacement reservation.");
        var prior=Rows.SingleOrDefault(x=>x.RequestId==cmd.RequestId);
        if(prior!=null)
        {
            Require(prior.Fingerprint==cmd.Hash(db.Actor),"Request reused with different details.");
            return $"Already recorded as #{prior.Id}.";
        }
        if(cmd.Kind is "Deposit" or "Pay" or "Refund" or "RefundDeposit" && cmd.StayId.HasValue)
        {
            var result=await OperationalPayment(cmd,newBooking);
            if(result!=null) return result;
        }
        if(cmd.Kind is "Open" or "Resume")
        {
            var outstanding=await db.Database.SqlQuery<int>($"""
                SELECT COUNT(*) AS [Value] FROM (
                  SELECT p.StayId,p.Currency FROM dbo.EffectiveStayReceipts p
                  JOIN dbo.Reservations r ON r.TenantId=p.TenantId AND r.HotelId=p.HotelId AND r.Id=p.StayId
                  WHERE p.TenantId={db.ActiveTenantId} AND p.HotelId={db.ActiveHotelId} AND r.status<>3
                  GROUP BY p.StayId,p.Currency HAVING SUM(p.Amount)<>0
                ) pending
                """).SingleAsync();
            Require(outstanding==0,"Settle outstanding booking advances before starting accounting.");
        }
        if(newBooking) cmd.Version=Version;
        Require(cmd.Version==Version,"Another posting arrived. Refresh and review balances.");
        CheckMode(Rows,cmd.Kind);
        Require(cmd.Currency is "USD" or "LKR","Select a currency.");
        Require(cmd.Kind!="Open" || cmd.Version==0,"Already activated.");
        Require((Base=="")==(cmd.Kind=="Open"),"A manager must open the books exactly once.");
        Require(cmd.Kind is "CarryForward" or "Reconcile" or "Opening" or "MoveDeposit" or "Complimentary" or "ServiceCharge" or "Float" or "Count" or "Expense" or "Deposit" or "Apply" or "Pay" or "Transfer" or "Collect" or "Refund" or "RefundDeposit" or "InvoiceAR" || cmd.Amount==0,
            "Leave the amount at zero for this action.");
        var today=ReservationBookingGuard.HotelToday(db);
        CheckPostingDay(cmd.Kind,AutomaticShifts,Day,today);
        if(cmd.ExpectedDay.HasValue)
            Require(cmd.ExpectedDay.Value==Day,"Business date changed. Refresh before recording money.");
        if(cmd.Kind is "Deposit" or "Pay" or "Collect" || cmd.Kind=="Float" && cmd.ExpectedDay.HasValue && cmd.Rate!=0)
        {
            // Set up only explicitly requested controls, under the same transaction
            // and property lock. Each uses the normal permission and audit path.
            async Task Prepare(string kind)
            {
                await Record(new MoneyRequest {Kind=kind,RequestId=Guid.NewGuid(),TenantId=db.ActiveTenantId,
                    HotelId=db.ActiveHotelId,Version=Version,Currency=cmd.Currency,Rate=kind=="Rate"?cmd.Rate:0,
                    Memo=$"Billing setup for reservation #{cmd.StayId}"});
                await Read(true,cmd);
            }
            if(cmd.Rate!=0)
            {
                Require(cmd.ExpectedDay==Day && NeedsRate(cmd.Currency) && MaySetRate,
                    "Review the current exchange rate and business date before continuing.");
                await Prepare("Rate");
            }
            if(!AutomaticShifts && cmd.StartShift && cmd.Kind!="Float" && !ShiftOpen(cmd.Currency))
            {
                Require(cmd.ExpectedDay==Day && MayOpenShift,"Review the cashier shift before continuing.");
                await Prepare("Float");
            }
        }
        if(AutomaticShifts && (cmd.Kind is "Deposit" or "Pay" or "Collect" or "Refund" or "RefundDeposit" or "Expense")
            && !ShiftOpen(cmd.Currency))
        {
            Require(MayOpenShift,"Cashier permission required to open a shift.");
            await Record(new MoneyRequest {Kind="Float",RequestId=Guid.NewGuid(),TenantId=db.ActiveTenantId,
                HotelId=db.ActiveHotelId,Version=Version,Currency=cmd.Currency,Memo="Automatic shift start"});
            await Read(true,cmd);
        }
        if(cmd.Kind is "Float" or "Deposit" or "Pay" or "Collect" or "Refund" or "RefundDeposit" or "Count")
            Require(!NeedsRate(cmd.Currency),RateHint(cmd.Currency));
        var rate=Rate(cmd.Currency);
        var amount=cmd.Amount;
        Require(amount>=0 && amount<=999999999 && Round(amount)==amount,"Check amount and currency precision.");
        var currencyRows=Rows.Where(x=>x.Currency==cmd.Currency).ToList();
        var shift=currencyRows.LastOrDefault(x=>x.BusinessDate==Day && x.Actor==db.Actor && x.Kind is "Float" or "Count");
        bool open=shift?.Kind=="Float";
        Posting[] entries=[];
        object? stats=null;
        if(cmd.Kind is "Open" or "Rate" or "Close" or "Float" or "Count" or "Expense" or "ApproveVariance")
            Require(cmd.StayId==null,"Clear the reservation number for this operation.");
        if(cmd.Kind is not ("ApproveVariance" or "Refund" or "RefundDeposit" or "Reverse" or "Collect"))
            Require(cmd.Original==null,"Clear the source entry.");
        Posting[]? incoming=null;
        Require(cmd.Kind=="CarryForward" || string.IsNullOrWhiteSpace(cmd.OpeningLines),"Clear opening balances.");
        switch(cmd.Kind)
        {
            case "Pause":
            case "Resume":
                Require(cmd.StayId==null && cmd.Currency==Base && Day<=today,
                    "Use the functional currency and check the business date.");
                if(cmd.Kind=="Pause")
                {
                    // Include balances from earlier closed days.
                    await Read();
                    Require(AuditDate==Day,"Complete outstanding night audits before pausing accounting.");
                    CheckPause(Rows,Day);
                }
                else Day=today;
                break;
            case "Open":
                rate=1;
                break;
            case "CarryForward":
                Require(cmd.Currency==Base && cmd.StayId==null && CanImportOpening,
                    "Import once before any other transaction, in functional currency.");
                var lines=ParseOpening(cmd.OpeningLines,amount);
                await ImportOpening(cmd,lines);
                stats=lines;
                break;
            case "Reconcile":
                Require(cmd.StayId==null && cmd.Tender is "Bank" or "Card" or "Cash" or "Petty cash",
                    "Select the tender to reconcile and clear reservation.");
                var treasury=await Treasury(cmd.Currency,cmd.Tender);
                stats=new Reconciliation(cmd.Tender,treasury,amount);
                break;
            case "Opening":
                Require(cmd.Currency==Base && cmd.StayId==null && amount>0 &&
                    CanImportOpening,"Enter opening safe cash once immediately after activation.");
                entries=Balance(rate,("Safe",amount),("Opening equity",-amount));
                break;
            case "Rate":
                Require(cmd.Rate>0 && cmd.Rate<=1000000 && decimal.Round(cmd.Rate,6)==cmd.Rate,
                    $"Enter {Base} per 1 {cmd.Currency}, with up to six decimal places.");
                Require(cmd.Currency!=Base && Exchange==0,"Set one foreign rate per business date.");
                rate=cmd.Rate;
                break;
            case "Float":
                Require(!open,"You already have a shift in this currency.");
                entries=Balance(rate,("Cash",amount),("Safe",-amount));
                break;
            case "Count":
                Require(open,"Open a shift first.");
                var expected=await Drawer(cmd.Currency);
                entries=Balance(rate,("Safe",amount),("Cash",-expected),("Variance",expected-amount));
                break;
            case "ApproveVariance":
                var count=currencyRows.SingleOrDefault(x=>x.Kind=="Count" && x.Id==cmd.Original);
                Require(count!=null && count.Actor!=db.Actor && Net([count],"Variance")!=0 &&
                    !Rows.Any(x=>x.Original==count.Id),"Choose an outstanding count by another cashier.");
                break;
            case "Expense":
                Require(open && amount>0 && !string.IsNullOrWhiteSpace(cmd.Memo),"Open a shift and enter expense details.");
                entries=Balance(rate,("Expense",amount),("Cash",-amount));
                break;
            case "Close":
                Require(cmd.Currency==Base && Day<today,"Close a completed hotel day in base currency.");
                var daily=Rows.Where(x=>x.BusinessDate==Day).ToList();
                var openShifts=ClosingShifts(daily,Day,audit || automaticClose || db.CanManageProperty,AutomaticShifts);
                Require(!daily.Any(x=>x.Kind=="Count" && Net([x],"Variance")!=0 &&
                    !daily.Any(a=>a.Kind=="ApproveVariance" && a.Original==x.Id)),"Resolve cashier variances.");
                var blocker=await db.Reservations.Where(r=>r.validity==1 &&
                    ((r.status==0 && r.CheckInDate<Day.AddDays(1)) ||
                     (r.status==1 && r.ExpectedCheckOutDate<Day.AddDays(1)) ||
                     (r.status==2 && (r.RealCheckOutDate==null || r.RealCheckOutDate<Day.AddDays(1)))))
                    .OrderBy(r=>r.Id).Select(r=>new {r.Id,r.status}).FirstOrDefaultAsync();
                if(blocker!=null){
                    var action=blocker.status switch {0=>"review the overdue arrival",1=>"review the overdue departure",_=>"review the unfinished bill"};
                    throw new FinanceError($"Reservation #{blocker.Id} — {action} before closing {Day:dd MMM yyyy}.");
                }
                Require(daily.GroupBy(x=>x.Currency).All(g=>g.SelectMany(x=>x.Read()).Sum(x=>x.Amount)==0)
                    && daily.SelectMany(x=>x.Read()).Sum(x=>x.Functional)==0,"Trial balance failed.");
                await Accrue();
                await ReadCore(false,cmd,null,Day,audit);
                decimal revenue=-Rows.Where(x=>x.BusinessDate==Day).SelectMany(x=>x.Read())
                    .Where(x=>x.Account=="Accommodation").Sum(x=>x.Functional);
                Require(daily.All(x=>x.Kind!="Reconcile" || x.Statistics!=null),"Missing reconciliation detail.");
                await VerifyTreasury(daily);
                stats=(await CalculateInventory(revenue)) with { UncountedShifts=openShifts };
                break;
            default:
                var stay=await db.Reservations.SingleOrDefaultAsync(r=>r.Id==cmd.StayId);
                if(stay==null || (stay.SelectedCurrency!=cmd.Currency && cmd.Kind!="RefundDeposit")) throw new FinanceError("Verify reservation and currency.");
                if(cmd.Kind is "Pay" or "Deposit" or "Refund" or "RefundDeposit" or "Collect" or "InvoiceAR" or "Transfer" or "Apply")
                    stats=new StayReference(stay.IsThirdPartyBooking ? stay.ThirdPartyHandlerId : null,
                        cmd.Kind=="Deposit" && stay.status==ReservationLifecycle.CheckedOut);
                var history=currencyRows.Where(x=>x.StayId==cmd.StayId).ToList();
                Require(cmd.Kind is "MoveDeposit" or "RefundDeposit" or "Reverse" || stay.validity==1,"Inactive reservation.");
                if(cmd.Kind=="Deposit")
                {
                    Require(stay.status<3,"Use a payment for a finalized stay.");
                    if(stay.status==ReservationLifecycle.CheckedOut)
                        Require(cmd.Amount<=await CheckoutDue(stay),"Payment exceeds the remaining balance.");
                }
                if(cmd.Kind=="InvoiceAR") Require(cmd.Due.HasValue && cmd.Due.Value.Date>=Day,"Check the due date.");
                if(cmd.Kind=="MoveDeposit")
                {
                    Require(stay.validity==2 && stay.status==ReservationLifecycle.Booked &&
                        cmd.ReplacementStayId.HasValue && cmd.ReplacementStayId!=stay.Id &&
                        await db.Reservations.AnyAsync(x=>x.Id==cmd.ReplacementStayId && x.validity==1 &&
                            x.status==ReservationLifecycle.Booked && x.SelectedCurrency==cmd.Currency),
                        "Use a cancelled booking and an active replacement in the same currency.");
                    var matches=await db.Database.SqlQuery<int>($"""
                        SELECT COUNT(*) AS [Value] FROM dbo.GuestRegistration a
                        JOIN dbo.GuestRegistration b ON a.TenantId=b.TenantId AND a.HotelId=b.HotelId AND a.GuestId=b.GuestId
                        WHERE a.TenantId={db.ActiveTenantId} AND a.HotelId={db.ActiveHotelId}
                        AND a.ReservationId={stay.Id} AND b.ReservationId={cmd.ReplacementStayId}
                        AND a.Slot=1 AND b.Slot=1
                        """).SingleAsync();
                    Require(matches==1,"Both reservations must have the same registered lead guest.");
                    (entries,incoming)=MoveCredit(-Net(history,"Deposit"),amount,rate);
                }
                else if(cmd.Kind=="ServiceCharge")
                {
                    Require(stay.status==ReservationLifecycle.Finalized && cmd.Window=="Guest" &&
                        history.Any(x=>x.Kind=="Invoice") &&
                        !history.Any(x=>x.Kind=="ServiceCharge" && !history.Any(y=>y.Kind=="Reverse" && y.Original==x.Id)),
                        "Use the Guest folio of an invoiced stay without an active service charge.");
                    var basis=-Net(history,"Food and beverage")-Net(history,"Food")-Net(history,"Beverages")-Net(history,"Other charges");
                    var fee=ServiceFee(basis,amount);
                    entries=Balance(rate,("Guest",fee),("Service charge",-fee));
                }
                else if(cmd.Kind=="Reverse")
                {
                    var row=history.SingleOrDefault(x=>x.Id==cmd.Original);
                    if(row==null || row.Kind is not ("Complimentary" or "ServiceCharge" or "Pay" or "Deposit" or "Transfer" or "Apply" or "InvoiceAR" or "Collect")
                        || history.Any(x=>x.Original==row.Id &&
                            !(x.Kind=="Collect" && history.Any(y=>y.Kind=="Reverse" && y.Original==x.Id)))) throw new FinanceError("Choose an eligible unreversed source.");
                    entries=row.Read().Select(x=>new Posting(x.Account,-x.Amount,-x.Functional)).ToArray();
                    rate=row.Rate;
                    foreach(var line in entries)
                    {
                        var after=Net(history,line.Account)+line.Amount;
                        if(line.Account=="Deposit") Require(after<=0,"Credit has been used.");
                        if(line.Account is "Guest" or "Room" or "Company" || line.Account.StartsWith("AR|"))
                            Require(after>=0,"Reverse dependent entries first.");
                    }
                }
                else entries=Allocate(cmd,Rows,rate);
                if(entries.Any(x=>x.Account is "Cash" or "Card" or "Bank"))
                    Require(open,"Open your cashier shift in this currency.");
                break;
        }
        if(entries.Any(x=>x.Account=="Cash" && x.Amount<0) && cmd.Kind!="Count")
            Require(open && await Drawer(cmd.Currency)+
                entries.Sum(x=>x.Account=="Cash"?x.Amount:0)>=0,"Insufficient drawer cash.");
        if(cmd.StayId.HasValue && cmd.Kind!="Reverse" && rate>0)
            entries=JournalRules.ClearFx(entries,currencyRows.Where(x=>x.StayId==cmd.StayId));
        if(cmd.Kind is "Refund" or "RefundDeposit" or "Expense" && !await ApproveMoney(cmd))
            return PendingPayment;
        await Write(cmd,rate,entries,stats);
        if(incoming!=null)
        {
            var source=await db.Database.SqlQuery<long>($"""
                SELECT Id AS [Value] FROM dbo.FinancialJournal WHERE TenantId={db.ActiveTenantId}
                AND HotelId={db.ActiveHotelId} AND RequestId={cmd.RequestId}
                """).SingleAsync();
            await Write(new(){Kind="ReceiveDeposit",RequestId=Guid.NewGuid(),StayId=cmd.ReplacementStayId,
                Currency=cmd.Currency,Original=source,Memo=$"From reservation #{cmd.StayId}"},rate,incoming);
        }
        return $"{(stats is StayReference { CheckoutPayment:true } ? "Payment" : cmd.Kind)} recorded for {Day:yyyy-MM-dd}.";
    }

    private static Posting[] Revenue(decimal rate,decimal gross,decimal tax,decimal extras,decimal meals=0,decimal drinks=0)
        => Balance(rate,("Room",gross),("Guest",extras),("Accommodation",tax-gross),
            ("Tax",-tax),("Food",-meals),("Beverages",-drinks),("Other charges",meals+drinks-extras));

    private async Task Accrue()
    {
        var stays=await db.Reservations.AsNoTracking().Where(x=>x.validity==1 && x.status==1 &&
            x.CheckInDate<Day.AddDays(1)).ToListAsync();
        var ids=stays.Select(x=>x.Id).ToList();
        if(ids.Count==0) return;
        var assignments=(await db.RoomReservationcs.AsNoTracking().Where(x=>ids.Contains(x.ResevationId) && x.Status==1)
            .ToListAsync()).ToLookup(x=>x.ResevationId);
        var latest=db.Revisions.Where(x=>ids.Contains(x.ReservationId))
            .GroupBy(x=>x.ReservationId).Select(g=>g.Max(x=>x.Id));
        var snapshots=await db.Revisions.AsNoTracking().Where(x=>latest.Contains(x.Id))
            .ToDictionaryAsync(x=>x.ReservationId,x=>x.Snapshot);
        foreach(var stay in stays)
        {
            if(stay.IsThirdPartyBooking && (!snapshots.TryGetValue(stay.Id,out var agencySnapshot) ||
                !JsonSerializer.Deserialize<StaySnapshot>(agencySnapshot)!.Nights.Any(n=>n.Date==Day && DepartureTerms.Guest(n,true)))) continue;
            var rooms=assignments[stay.Id].Where(x=>x.CheckInDate<Day.AddDays(1) && x.CheckOutDate>Day).ToList();
            Require(rooms.Count>0,"Review missing room nights.");
            List<Night> nights;
            if(snapshots.TryGetValue(stay.Id,out var data))
            {
                var accepted=JsonSerializer.Deserialize<StaySnapshot>(data)!;
                Require(accepted.Currency==stay.SelectedCurrency,"Resolve changed currency before close.");
                nights=accepted.Nights.Where(n=>n.Date.Date==Day).ToList();
                Require(nights.Select(x=>x.RoomId).Order().SequenceEqual(rooms.Select(r=>r.RoomId).Order()),
                    "Reconcile accepted nights and assignments before close.");
            }
            else
            {
                Require(rooms.All(r=>r.roomPrice>0),"Missing legacy rate. Review before close.");
                nights=rooms.Select(r=>new Night(r.RoomId,Day,r.roomPrice,0,0,null,null,null)).ToList();
            }
            nights=nights.Where(n=>DepartureTerms.Guest(n,stay.IsThirdPartyBooking)).ToList();
            if(nights.Count==0) continue;
            Require(!Rows.Any(x=>x.Kind=="Night" && x.StayId==stay.Id && x.BusinessDate==Day),
                "Night already posted. Reconcile before closing.");
            var factor=stay.IsThirdPartyBooking?1m:1-stay.DiscountRate/100;
            Require(!NeedsRate(stay.SelectedCurrency),RateHint(stay.SelectedCurrency));
        var rate=Rate(stay.SelectedCurrency!);
            await Write(new(){RequestId=Guid.NewGuid(),Kind="Night",Currency=stay.SelectedCurrency!,StayId=stay.Id},
                rate,Revenue(rate,Round(nights.Sum(x=>x.Gross)*factor),Round(nights.Sum(x=>x.IncludedTax)*factor),0),
                new TaxBasis(nights.Sum(x=>x.Gross),stay.DiscountRate,nights.Sum(x=>x.IncludedTax),
                    Round(nights.Sum(x=>x.IncludedTax)*factor),0,false));
        }
    }

    private int? PreparedStay;
    internal async Task PrepareInvoice(int id)
    {
        if(!db.RequiresPropertyScope) return;
        Require(db.Database.CurrentTransaction!=null,"Finalisation requires a transaction.");
        await LockMode(false);
        PreparedStay=id;
        if(!await IsEnabledAsync()) return;
        await Read(true,invoiceStay:id);
        Require(Base!="" && !IsPaused,"Accounting mode changed. Retry finalisation.");
    }

    // Called inside the existing serializable finalisation transaction.
    internal async Task Invoice(Reservations stay)
    {
        if(!db.RequiresPropertyScope) return;
        Require(db.Database.CurrentTransaction!=null,"Finalisation requires a transaction.");
        Require(PreparedStay==stay.Id,"Lock this reservation before finalisation.");
        if(Base=="") return;
        Require(stay.SelectedCurrency is "USD" or "LKR","Check invoice currency.");
        var rooms=await db.RoomReservationcs.Where(x=>x.ResevationId==stay.Id && x.Status==1).ToListAsync();
        var nights=await new StayBook(db).ForStay(stay,rooms);
        nights=nights.Where(n=>DepartureTerms.Guest(n,stay.IsThirdPartyBooking)).ToList();
        var gross=nights.Sum(x=>x.Gross)+(stay.IsThirdPartyBooking?0:stay.DiscountedPrice);
        var tax=Round(nights.Sum(x=>x.IncludedTax)*(stay.IsThirdPartyBooking?1:1-stay.DiscountRate/100));
        Require(!Rows.Any(x=>x.StayId==stay.Id && x.Currency!=stay.SelectedCurrency &&
            Net(Rows.Where(y=>y.StayId==stay.Id && y.Currency==x.Currency),"Deposit")!=0),
            "Resolve deposits in the original currency before finalising.");
        var accrued=Rows.Where(x=>x.StayId==stay.Id && x.Kind=="Night").ToList();
        Require(accrued.All(x=>x.Currency==stay.SelectedCurrency),"Review changed currency before finalisation.");
        var rate=Rate(stay.SelectedCurrency!);
        var amount=gross-Net(accrued,"Room");
        var extras=stay.TotalFinalAmount-gross;
        var dining=await db.BillingTransactions.Where(x=>x.InvoiceNo==stay.Id && x.tranStatus==1 &&
            (x.Category=="1" || x.Category=="2")).GroupBy(x=>x.Category)
            .Select(g=>new {Category=g.Key,Total=g.Sum(x=>x.ItemPrice*x.ItemQty)??0}).ToListAsync();
        var meals=dining.Where(x=>x.Category=="1").Sum(x=>x.Total);
        var drinks=dining.Where(x=>x.Category=="2").Sum(x=>x.Total);
        Require(extras>=0,"Review accrued nights and invoice adjustments.");
        Require(Net(Rows.Where(x=>x.StayId==stay.Id),"Room")+amount>=0,
            "Reverse room settlements exceeding the revised invoice before finalising.");
        var history=Rows.Where(x=>x.StayId==stay.Id && x.Currency==stay.SelectedCurrency).ToList();
        Require(!history.Any(x=>x.Kind=="Invoice"),"This invoice has already been posted.");
        var invoice=ClearFx(Revenue(rate,amount,tax+Net(accrued,"Tax"),extras,meals,drinks),history);
        await Write(new(){RequestId=Guid.NewGuid(),Kind="Invoice",Currency=stay.SelectedCurrency!,StayId=stay.Id,
            Memo=$"Reservation #{stay.Id}"},rate,invoice,
            new TaxBasis(nights.Sum(x=>x.Gross),stay.DiscountRate,nights.Sum(x=>x.IncludedTax),
                tax+Net(accrued,"Tax"),-Net(accrued,"Tax"),stay.IsThirdPartyBooking));
        history.Add(new JournalRow { Entries=JsonSerializer.Serialize(invoice) });
        var applied=ApplyAdvance(history,rate);
        if(applied.Length>0)
            await Write(new(){RequestId=Guid.NewGuid(),Kind="Apply",Currency=stay.SelectedCurrency!,
                StayId=stay.Id,Memo=$"Automatic advance allocation · invoice #{stay.Id}"},rate,applied);
    }
}
