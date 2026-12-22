using RazorPagesMovie.Services;
using Xunit;

public class AutomaticShiftTests
{
    static readonly DateTime Day=new(2026,12,19);
    static JournalRow Row(long id,string actor,string currency,string kind,int offset=0) =>
        new(){Id=id,Actor=actor,Currency=currency,Kind=kind,BusinessDate=Day.AddDays(offset)};

    [Theory]
    [InlineData(false,false)]
    [InlineData(true,false)]
    [InlineData(false,true)]
    public void OpenDrawerNeedsBothScheduledCloseAndHotelOptIn(bool scheduled,bool automatic)
    {
        Assert.Throws<FinanceError>(()=>FinancialDesk.ClosingShifts([Row(1,"a","USD","Float")],Day,scheduled,automatic));
    }

    [Theory]
    [InlineData("Deposit")]
    [InlineData("Pay")]
    [InlineData("Refund")]
    [InlineData("Collect")]
    [InlineData("Expense")]
    [InlineData("RefundDeposit")]
    [InlineData("Float")]
    public void AutomaticPaymentsRequireCurrentHotelDay(string kind)
    {
        var today=Day.AddDays(4);
        var posting=FinancialDesk.PostingDate(Day,today,true,false);
        Assert.Equal(today,posting);
        Assert.Equal(Day,FinancialDesk.PostingDate(Day,today,true,true));
        Assert.Equal(Day,FinancialDesk.PostingDate(Day,today,false,false));
        FinancialDesk.CheckPostingDay(kind,true,posting,today);
        Assert.Throws<FinanceError>(()=>FinancialDesk.CheckPostingDay(kind,true,Day,today));
        FinancialDesk.CheckPostingDay(kind,true,Day,Day);
        FinancialDesk.CheckPostingDay(kind,false,Day,Day.AddDays(4));
        FinancialDesk.CheckPostingDay("Close",true,Day,Day.AddDays(4));
    }

    [Fact]
    public void AuditIdentifiesLatestOpeningsByCashierCurrencyAndDayWithoutInventingCashCounts()
    {
        JournalRow[] rows=[Row(1,"a","USD","Float",-1), Row(2,"a","LKR","Float"),
            Row(3,"b","LKR","Float"),Row(4,"a","LKR","Count"),Row(5,"a","USD","Float"),
            Row(6,"a","USD","Count"),Row(7,"a","USD","Float"),Row(8,"c","USD","Float",1)];
        Assert.Equal(new long[]{3,7},FinancialDesk.ClosingShifts(rows.Reverse(),Day,true,true).Order().ToArray());
        Assert.All(rows,x=>Assert.Empty(x.Read()));
        Assert.Empty(FinancialDesk.ClosingShifts(rows,Day.AddDays(2),false,false));
    }
}
