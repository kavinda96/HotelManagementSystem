using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;

namespace RazorPagesMovie.Pages;

public sealed class TransactionsModel(RazorPagesMovieContext db):ReportPeriod
{
    public sealed record Line(long Id,DateTime BusinessDate,int? StayId,string Currency,string Kind,string Category,decimal Value);
    public sealed record Summary(string Currency,string Category,decimal Value,int Count);
    public List<Summary> Totals {get;private set;}=[];
    public List<Line> Lines {get;private set;}=[];
    public string? TypeFilter {get;private set;}
    public int Number {get;private set;}
    public int Count => Totals.Where(x=>TypeFilter==null || x.Category==TypeFilter).Sum(x=>x.Count);
    public const int Size=40;
    public async Task<IActionResult> OnGetAsync(DateTime? from,DateTime? to,string? category,int number=1)
    {
        if(!db.RequiresPropertyScope || !StaffPolicy.Allows(db.Access,"/Transactions") ||
            db.ActiveHotelId==null || db.ActiveTenantId==null) return Forbid();
        if(!SetDates(db,from,to) || number is <1 or >1000000) return BadRequest("Check period and page. Maximum 366 days.");
        Number=number;
        TypeFilter=category;
        var token=HttpContext.RequestAborted;
        var last=await db.Database.SqlQuery<long>($"""
            SELECT ISNULL(MAX(Id),0) AS [Value] FROM dbo.FinancialJournal
            WHERE TenantId={db.ActiveTenantId} AND HotelId={db.ActiveHotelId}
            """).SingleAsync(token);
        // One economic side per activity. Settlement never enters the sales categories.
        var query=db.Database.SqlQuery<Line>($"""
            SELECT j.Id,j.BusinessDate,j.StayId,j.Currency,j.Kind,
              CASE WHEN l.Account='Accommodation' THEN 'Rooms'
                   WHEN l.Account='Food and beverage' THEN 'Legacy dining'
                   WHEN l.Account='Tax' THEN 'Tax'
                   WHEN l.Account='Deposit' THEN 'Advance applied'
                   WHEN l.Account IN ('Cash','Bank','Card') THEN
                     CASE WHEN j.Kind='Expense' THEN 'Expenses'
                          WHEN j.Kind='Deposit' THEN 'Advances received'
                          WHEN j.Kind IN ('Refund','RefundDeposit') THEN 'Refunds'
                          WHEN j.Kind='Reverse' THEN 'Payment corrections'
                          ELSE 'Payments' END
                   ELSE l.Account END AS Category,
              CASE WHEN l.Account IN ('Cash','Bank','Card','Deposit') THEN l.Amount ELSE -l.Amount END AS [Value]
            FROM dbo.FinancialJournal j
            CROSS APPLY OPENJSON(j.Entries) WITH(Account nvarchar(100) '$.Account',Amount decimal(28,2) '$.Amount') l
            WHERE j.TenantId={db.ActiveTenantId} AND j.HotelId={db.ActiveHotelId}
              AND j.BusinessDate BETWEEN {From} AND {To} AND j.Id<={last} AND l.Amount<>0 AND
              (l.Account IN ('Accommodation','Food','Beverages','Food and beverage','Other charges','Tax','Service charge','Complimentary')
               OR (l.Account IN ('Cash','Bank','Card') AND j.Kind IN ('Deposit','Pay','Collect','Refund','RefundDeposit','Expense','Reverse'))
               OR (l.Account='Deposit' AND j.Kind IN ('Apply','Reverse')
                   AND NOT EXISTS (SELECT 1 FROM dbo.FinancialJournal p WHERE p.Id=j.Original AND p.Kind='Deposit'
                       AND p.TenantId=j.TenantId AND p.HotelId=j.HotelId)))
            """);
        Totals=await query.GroupBy(x=>new {x.Currency,x.Category}).OrderBy(g=>g.Key.Currency).ThenBy(g=>g.Key.Category)
            .Select(g=>new Summary(g.Key.Currency,g.Key.Category,g.Sum(x=>x.Value),g.Count())).ToListAsync(token);
        if(category!=null) query=query.Where(x=>x.Category==category);
        Lines=await query.OrderByDescending(x=>x.BusinessDate).ThenByDescending(x=>x.Id).ThenBy(x=>x.Category)
            .Skip((number-1)*Size).Take(Size).ToListAsync(token);
        return Page();
    }
}
