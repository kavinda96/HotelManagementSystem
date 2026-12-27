using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using static RazorPagesMovie.Services.JournalRules;

namespace RazorPagesMovie.Services;

public sealed partial class FinancialDesk
{
    public sealed class Debt
    {
        public int StayId { get; set; }
        public string Account { get; set; }="";
        public string Currency { get; set; }="";
        public decimal Amount { get; set; }
    }

    public async Task<List<Debt>> Receivables(DateTime date)
    {
        Require(db.RequiresPropertyScope && (db.CanManageProperty || db.Access.HasFlag(Data.StaffAccess.Finance)),
            "Reporting access required.");
        return await db.Database.SqlQuery<Debt>($"""
            SELECT j.StayId,j.Currency,l.Account,SUM(l.Amount) AS Amount
            FROM dbo.FinancialJournal j
            CROSS APPLY OPENJSON(j.Entries) WITH(Account nvarchar(100) '$.Account',Amount decimal(28,2) '$.Amount') l
            WHERE j.TenantId={db.ActiveTenantId} AND j.HotelId={db.ActiveHotelId}
              AND j.BusinessDate<={date.Date} AND j.Id<={Version} AND j.StayId IS NOT NULL AND l.Account LIKE 'AR|%'
            GROUP BY j.StayId,j.Currency,l.Account HAVING SUM(l.Amount)>0
            ORDER BY l.Account,j.StayId,j.Currency
            """).ToListAsync();
    }

    private async Task ImportOpening(MoneyRequest request,OpeningLine[] lines)
    {
        var ids=lines.Where(x=>x.Reservation.HasValue).Select(x=>x.Reservation!.Value).Distinct().ToArray();
        var stays=await db.Reservations.AsNoTracking().Where(x=>ids.Contains(x.Id) && x.SelectedCurrency==Base)
            .Select(x=>new {x.Id,x.validity,x.status,x.TotalFinalAmount}).ToDictionaryAsync(x=>x.Id);
        foreach(var group in lines.GroupBy(x=>x.Reservation))
        {
            if(group.Key is int id)
            {
                Require(stays.TryGetValue(id,out var stay) && stay.validity==1,
                    "Opening stay must be active in this property and currency.");
                var debt=group.Where(x=>x.Account!="Deposit").Sum(x=>x.Value);
                Require(debt==0 || (stay!.status==ReservationLifecycle.Finalized && debt<=stay.TotalFinalAmount),
                    "Opening debt requires a finalized invoice and cannot exceed its total.");
            }
            var items=group.Select(x=>(x.Account,x.Value)).Append(("Opening clearing",-group.Sum(x=>x.Value))).ToArray();
            await Write(new(){RequestId=Guid.NewGuid(),Kind="OpeningLine",StayId=group.Key,Currency=Base,
                Memo=$"Opening batch {request.RequestId:D}"},1,Balance(1,items));
        }
    }

    public sealed record Movement(string Currency,string Method,decimal Opening,decimal Change);

    public async Task<List<Movement>> Balances(DateTime day)
    {
        Require(db.RequiresPropertyScope && db.ActiveTenantId.HasValue && db.ActiveHotelId.HasValue &&
            (db.CanManageProperty || db.Access.HasFlag(Data.StaffAccess.Finance)), "Reporting access required.");
        // Include drawer and safe together so floats and counts are internal transfers.
        return await db.Database.SqlQuery<Movement>($"""
            SELECT j.Currency, CASE WHEN l.Account='Safe' THEN 'Cash' ELSE l.Account END AS Method,
                SUM(CASE WHEN j.BusinessDate<{day.Date} THEN l.Amount ELSE 0 END) AS Opening,
                SUM(CASE WHEN j.BusinessDate={day.Date} THEN l.Amount ELSE 0 END) AS [Change]
            FROM dbo.FinancialJournal j
            CROSS APPLY OPENJSON(j.Entries) WITH(Account nvarchar(100) '$.Account',Amount decimal(28,2) '$.Amount') l
            WHERE j.TenantId={db.ActiveTenantId} AND j.HotelId={db.ActiveHotelId}
                AND j.BusinessDate<={day.Date} AND j.Id<={Version} AND l.Account IN ('Safe','Cash','Card','Bank','Petty cash','External cash','Card payable')
            GROUP BY j.Currency, CASE WHEN l.Account='Safe' THEN 'Cash' ELSE l.Account END
            ORDER BY j.Currency, Method
            """).ToListAsync();
    }

    private Task<decimal> Treasury(string currency,string tender)
    {
        var account=tender=="Cash"?"Safe":tender;
        return db.Database.SqlQuery<decimal>($"""
            SELECT COALESCE(SUM(l.Amount),0) AS [Value]
            FROM dbo.FinancialJournal j
            CROSS APPLY OPENJSON(j.Entries) WITH(Account nvarchar(100) '$.Account',Amount decimal(28,2) '$.Amount') l
            WHERE j.TenantId={db.ActiveTenantId} AND j.HotelId={db.ActiveHotelId}
              AND j.BusinessDate<={Day} AND j.Currency={currency} AND l.Account={account}
            """).SingleAsync();
    }

    private async Task VerifyTreasury(List<JournalRow> daily)
    {
        foreach(var group in daily.Where(x=>x.Kind=="Reconcile")
            .GroupBy(x=>(x.Currency,JsonSerializer.Deserialize<Reconciliation>(x.Statistics!)!.Tender)))
        {
            var result=JsonSerializer.Deserialize<Reconciliation>(group.Last().Statistics!)!;
            Require(result.Difference==0 && result.Expected==await Treasury(group.Key.Currency,result.Tender),
                "Resolve treasury differences or refresh stale reconciliations.");
        }
    }

    private async Task<CloseSummary> CalculateInventory(decimal revenue)
    {
        var end=Day.AddDays(1);
        var rooms=await AccommodationCatalogue.Sellable(db,Day,end)
            .Where(r=>!db.AccommodationUnits.Any(u=>u.RoomId==r.Id && u.Retired))
            .Select(r=>r.Id).ToListAsync();
        var offers=await (from p in db.InventoryProducts
            join b in db.PhysicalBeds on p.BedId equals (Guid?)b.Id
            join u in db.AccommodationUnits on b.UnitId equals u.Id
            where !p.Retired && !u.Retired
            select new BedOffer(u.RoomId,b.Id)).ToListAsync();
        var assignments=await (from a in db.RoomReservationcs
            join s in db.Reservations on a.ResevationId equals s.Id
            where a.Status==1 && a.CheckInDate<end && a.CheckOutDate>Day && s.validity==1 &&
                (s.status==ReservationLifecycle.CheckedIn || s.status==ReservationLifecycle.Finalized)
            select new {s.Id,a.RoomId,a.roomPrice,s.DiscountRate,s.IsThirdPartyBooking}).ToListAsync();
        var postings=Rows.Where(x=>x.BusinessDate==Day && x.Kind is "Night" or "Invoice").ToList();
        var ids=assignments.Select(x=>x.Id).Concat(postings.Select(x=>x.StayId!.Value)).Distinct().ToArray();
        var claims=await (from c in db.LinkedClaims
            join p in db.InventoryProducts on c.ProductId equals p.Id
            where p.BedId!=null && c.ReservationId!=null && ids.Contains(c.ReservationId.GetValueOrDefault())
            select new {Id=c.ReservationId.GetValueOrDefault(),p.BedId}).Distinct().ToDictionaryAsync(x=>x.Id,x=>x.BedId);
        var sales=assignments.Select(x=>new UnitSale(x.RoomId,claims.GetValueOrDefault(x.Id),
            x.IsThirdPartyBooking || (x.roomPrice>0 && x.DiscountRate<100))).ToList();
        var sold=assignments.Where(x=>x.IsThirdPartyBooking || (x.roomPrice>0 && x.DiscountRate<100))
            .Select(x=>x.Id).ToHashSet();
        decimal room=0,bed=0,roomCorrection=0,bedCorrection=0;
        foreach(var row in postings)
        {
            var value=-row.Read().Where(x=>x.Account=="Accommodation").Sum(x=>x.Functional);
            var id=row.StayId!.Value;
            if(claims.ContainsKey(id))
            {
                if(sold.Contains(id)) bed+=value; else bedCorrection+=value;
            }
            else if(sold.Contains(id)) room+=value; else roomCorrection+=value;
        }
        Require(room+bed+roomCorrection+bedCorrection==revenue,"Unallocated accommodation revenue.");
        return Inventory(rooms,offers,sales,room,bed,roomCorrection,bedCorrection);
    }
}
