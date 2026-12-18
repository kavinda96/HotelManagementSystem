using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using static RazorPagesMovie.Services.JournalRules;

namespace RazorPagesMovie.Services;

public sealed class FinancialDesk(RazorPagesMovieContext db)
{
    public List<JournalRow> Rows { get; private set; }=[];
    public DateTime Day { get; private set; }
    public string Base => Rows.FirstOrDefault()?.Currency ?? "";
    public long Version => Rows.LastOrDefault()?.Id ?? 0;
    private decimal Exchange => Rows.LastOrDefault(x=>x.Kind=="Rate" && x.BusinessDate==Day)?.Rate ?? 0;
    private decimal Rate(string currency) => currency==Base ? 1 : Exchange;

    public async Task Read(bool exclusive=false)
    {
        if(!StaffPolicy.Allows(db.Access,"/Finance") || !db.RequiresPropertyScope || db.ActiveHotelId==null || db.ActiveTenantId==null ||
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
        Rows=await db.Database.SqlQuery<JournalRow>($"""
            SELECT Id,RequestId,Fingerprint,BusinessDate,RecordedUtc,Actor,Kind,StayId,Original,Currency,Rate,Memo,[Statistics],Entries
            FROM dbo.FinancialJournal WHERE TenantId={db.ActiveTenantId} AND HotelId={db.ActiveHotelId} ORDER BY Id
            """).ToListAsync();
        Day=Rows.LastOrDefault(x=>x.Kind=="Close")?.BusinessDate.AddDays(1)
            ?? Rows.FirstOrDefault()?.BusinessDate ?? ReservationBookingGuard.HotelToday(db);
    }

    private async Task Write(MoneyRequest cmd,decimal rate,Posting[] entries, CloseSummary? stats=null)
    {
        Require(rate>0 && rate<=1000000 && decimal.Round(rate,6)==rate,"Record a valid daily conversion rate first.");
        Require(entries.Sum(x=>x.Amount)==0 && entries.Sum(x=>x.Functional)==0,"Journal does not balance.");
        var json=JsonSerializer.Serialize(entries);
        var fx=new Microsoft.Data.SqlClient.SqlParameter("@fx",SqlDbType.Decimal){Precision=18,Scale=6,Value=rate};
        string? statistics=stats==null?null:JsonSerializer.Serialize(stats);
        var memo=cmd.Memo?.Trim()??"";
        Require(memo.Length<=200,"Shorten the memo.");
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO dbo.FinancialJournal
                (TenantId,HotelId,RequestId,Fingerprint,BusinessDate,Actor,Kind,StayId,Original,Currency,Rate,Memo,[Statistics],Entries)
            VALUES ({db.ActiveTenantId},{db.ActiveHotelId},{cmd.RequestId},{cmd.Hash(db.Actor)},{Day},{db.Actor},
                {cmd.Kind},{cmd.StayId},{cmd.Original},{cmd.Currency},{fx},{memo},{statistics},{json})
            """);
    }

    public async Task<string> Execute(MoneyRequest cmd)
    {
        Require(StaffPolicy.Allows(db.Access,"/Finance"),"Finance access required.");
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        await Read(true);
        Require(!string.IsNullOrWhiteSpace(cmd.Memo),"Enter a reason or reference.");
        Require(cmd.HotelId==db.ActiveHotelId && cmd.TenantId==db.ActiveTenantId,"Property changed. Reload finance.");
        Require(cmd.RequestId!=Guid.Empty,"Reload this form.");
        var prior=Rows.SingleOrDefault(x=>x.RequestId==cmd.RequestId);
        if(prior!=null)
        {
            Require(prior.Fingerprint==cmd.Hash(db.Actor),"Request reused with different details.");
            return $"Already recorded as #{prior.Id}.";
        }
        Require(cmd.Version==Version,"Another posting arrived. Refresh and review balances.");
        Require(cmd.Currency is "USD" or "LKR","Select a currency.");
        bool manager=db.CanManageProperty;
        bool cashier=manager || db.Access.HasFlag(StaffAccess.Cashier);
        if(cmd.Kind is "Open" or "Rate" or "Close" or "ApproveVariance" or "Refund" or "RefundDeposit" or "Reverse" or "InvoiceAR")
            Require(manager && !string.IsNullOrWhiteSpace(cmd.Memo),"Manager authorisation and a reason are required.");
        else Require(cashier,"Cashier access required.");
        Require(cmd.Kind!="Open" || cmd.Version==0,"Already activated.");
        Require((Base=="")==(cmd.Kind=="Open"),"A manager must open the books exactly once.");
        Require(cmd.Kind is "Float" or "Count" or "Expense" or "Deposit" or "Apply" or "Pay" or "Transfer" or "Collect" or "Refund" or "RefundDeposit" or "InvoiceAR" || cmd.Amount==0,
            "Leave the amount at zero for this action.");
        var today=ReservationBookingGuard.HotelToday(db);
        var rate=Rate(cmd.Currency);
        var amount=cmd.Amount;
        Require(amount>=0 && amount<=999999999 && Round(amount)==amount,"Check amount and currency precision.");
        var currencyRows=Rows.Where(x=>x.Currency==cmd.Currency).ToList();
        var shift=currencyRows.LastOrDefault(x=>x.Actor==db.Actor && x.Kind is "Float" or "Count");
        bool open=shift?.Kind=="Float";
        Posting[] entries=[];
        CloseSummary? stats=null;
        if(cmd.Kind is "Open" or "Rate" or "Close" or "Float" or "Count" or "Expense" or "ApproveVariance")
            Require(cmd.StayId==null,"Clear the reservation number for this operation.");
        if(cmd.Kind is not ("ApproveVariance" or "Refund" or "Reverse" or "Collect"))
            Require(cmd.Original==null,"Clear the source entry.");
        switch(cmd.Kind)
        {
            case "Open":
                rate=1;
                break;
            case "Rate":
                Require(cmd.Currency!=Base && Exchange==0,"Set one foreign rate per business date.");
                rate=cmd.Rate;
                break;
            case "Float":
                Require(!open,"You already have a shift in this currency.");
                entries=Balance(rate,("Cash",amount),("Safe",-amount));
                break;
            case "Count":
                Require(open,"Open a shift first.");
                var expected=Net(currencyRows.Where(x=>x.Actor==db.Actor && x.Id>=shift!.Id),"Cash");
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
                Require(!daily.Where(x=>x.Kind is "Float" or "Count").GroupBy(x=>(x.Actor,x.Currency))
                    .Any(g=>g.Last().Kind=="Float"),"Close every shift.");
                Require(!daily.Any(x=>x.Kind=="Count" && Net([x],"Variance")!=0 &&
                    !daily.Any(a=>a.Kind=="ApproveVariance" && a.Original==x.Id)),"Resolve cashier variances.");
                Require(!await db.Reservations.AnyAsync(r=>r.validity==1 &&
                    ((r.status==0 && r.CheckInDate<Day.AddDays(1)) ||
                     (r.status==1 && r.ExpectedCheckOutDate<Day.AddDays(1)) || r.status==2)),
                    "Resolve arrivals, departures and unfinalized folios.");
                Require(daily.GroupBy(x=>x.Currency).All(g=>g.SelectMany(x=>x.Read()).Sum(x=>x.Amount)==0)
                    && daily.SelectMany(x=>x.Read()).Sum(x=>x.Functional)==0,"Trial balance failed.");
                await Accrue();
                await Read();
                decimal revenue=-Rows.Where(x=>x.BusinessDate==Day).SelectMany(x=>x.Read())
                    .Where(x=>x.Account=="Accommodation").Sum(x=>x.Functional);
                decimal beds=cmd.BedRevenue??0;
                Require(beds>=0 && beds<=revenue,"Check bed revenue against functional accommodation revenue.");
                var roomCounts=new NightCounts(cmd.RoomsAvailable??-1,cmd.RoomsOccupied??-1,cmd.RoomsSold??-1,revenue-beds);
                var bedCounts=new NightCounts(cmd.BedsAvailable??-1,cmd.BedsOccupied??-1,cmd.BedsSold??-1,beds);
                roomCounts.Validate();
                bedCounts.Validate();
                stats=new(roomCounts,bedCounts);
                break;
            default:
                var stay=await db.Reservations.SingleOrDefaultAsync(r=>r.Id==cmd.StayId);
                if(stay==null || (stay.SelectedCurrency!=cmd.Currency && cmd.Kind!="RefundDeposit")) throw new FinanceError("Verify reservation and currency.");
                var history=currencyRows.Where(x=>x.StayId==cmd.StayId).ToList();
                Require(cmd.Kind is "RefundDeposit" or "Reverse" || stay.validity==1,"Inactive reservation.");
                if(cmd.Kind=="Deposit") Require(stay.status<3,"Use a payment for a finalized stay.");
                if(cmd.Kind=="InvoiceAR") Require(cmd.Due.HasValue && cmd.Due.Value.Date>=Day,"Check the due date.");
                if(cmd.Kind=="Reverse")
                {
                    var row=history.SingleOrDefault(x=>x.Id==cmd.Original);
                    if(row==null || row.Kind is not ("Pay" or "Deposit" or "Transfer" or "Apply" or "InvoiceAR" or "Collect")
                        || history.Any(x=>x.Original==row.Id)) throw new FinanceError("Choose an eligible unreversed source.");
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
            Require(open && Net(currencyRows.Where(x=>x.Actor==db.Actor && x.Id>=shift!.Id),"Cash")+
                entries.Sum(x=>x.Account=="Cash"?x.Amount:0)>=0,"Insufficient drawer cash.");
        if(cmd.StayId.HasValue && cmd.Kind!="Reverse" && rate>0)
            entries=JournalRules.ClearFx(entries,currencyRows.Where(x=>x.StayId==cmd.StayId));
        await Write(cmd,rate,entries,stats);
        await tx.CommitAsync();
        return $"{cmd.Kind} recorded for {Day:yyyy-MM-dd}.";
    }

    private static Posting[] Revenue(decimal rate,decimal gross,decimal tax,decimal extras,decimal meals=0)
        => Balance(rate,("Room",gross),("Guest",extras),("Accommodation",tax-gross),
            ("Tax",-tax),("Food and beverage",-meals),("Other charges",meals-extras));

    private async Task Accrue()
    {
        var stays=await db.Reservations.Where(x=>x.validity==1 && x.status==1 &&
            x.CheckInDate<Day.AddDays(1) && !x.IsThirdPartyBooking).ToListAsync();
        foreach(var stay in stays)
        {
            var rooms=await db.RoomReservationcs.Where(x=>x.ResevationId==stay.Id && x.Status==1).ToListAsync();
            var nights=(await new StayBook(db).ForStay(stay,rooms)).Where(x=>x.Date.Date==Day).ToList();
            Require(nights.Count>0,"Review missing room nights.");
            var factor=1-stay.DiscountRate/100;
            var rate=Rate(stay.SelectedCurrency!);
            await Write(new(){RequestId=Guid.NewGuid(),Kind="Night",Currency=stay.SelectedCurrency!,StayId=stay.Id},
                rate,Revenue(rate,Round(nights.Sum(x=>x.Gross)*factor),Round(nights.Sum(x=>x.IncludedTax)*factor),0));
        }
    }

    // Called inside the existing serializable finalisation transaction.
    public async Task Invoice(Reservations stay)
    {
        if(!db.RequiresPropertyScope) return;
        Require(db.Database.CurrentTransaction!=null,"Finalisation requires a transaction.");
        await Read(true);
        if(Base=="") return;
        Require(stay.SelectedCurrency is "USD" or "LKR","Check invoice currency.");
        var rooms=await db.RoomReservationcs.Where(x=>x.ResevationId==stay.Id && x.Status==1).ToListAsync();
        var nights=await new StayBook(db).ForStay(stay,rooms);
        var gross=stay.IsThirdPartyBooking?0:nights.Sum(x=>x.Gross)+stay.DiscountedPrice;
        var tax=stay.IsThirdPartyBooking?0:Round(nights.Sum(x=>x.IncludedTax)*(1-stay.DiscountRate/100));
        var accrued=Rows.Where(x=>x.StayId==stay.Id && x.Kind=="Night").ToList();
        Require(accrued.All(x=>x.Currency==stay.SelectedCurrency),"Review changed currency before finalisation.");
        var rate=Rate(stay.SelectedCurrency!);
        var amount=gross-Net(accrued,"Room");
        var extras=stay.TotalFinalAmount-gross;
        var meals=await db.BillingTransactions.Where(x=>x.InvoiceNo==stay.Id && x.tranStatus==1 &&
            (x.Category=="1" || x.Category=="2")).SumAsync(x=>x.ItemPrice*x.ItemQty)??0;
        Require(extras>=0,"Review accrued nights and invoice adjustments.");
        Require(Net(Rows.Where(x=>x.StayId==stay.Id),"Room")+amount>=0,
            "Reverse room settlements exceeding the revised invoice before finalising.");
        await Write(new(){RequestId=Guid.NewGuid(),Kind="Invoice",Currency=stay.SelectedCurrency!,StayId=stay.Id,
            Memo=$"Reservation #{stay.Id}"},rate,Revenue(rate,amount,tax+Net(accrued,"Tax"),extras,meals));
    }
}
