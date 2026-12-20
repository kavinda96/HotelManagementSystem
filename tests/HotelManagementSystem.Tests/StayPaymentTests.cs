using System.Text.Json;
using RazorPagesMovie.Services;
using Xunit;
using static RazorPagesMovie.Services.JournalRules;

public class StayPaymentTests
{
    private static JournalRow Row(long id,string kind,params Posting[] lines) => new()
    {
        Id=id,StayId=32,Currency="LKR",Kind=kind,Entries=JsonSerializer.Serialize(lines)
    };

    [Fact]
    public void AdvanceAndMixedBillCountOnceAndRefundReopensOnlyOriginalAllocation()
    {
        var rows=new List<JournalRow>{
            Row(1,"Deposit",Balance(1,("Cash",4500),("Deposit",-4500))),
            Row(2,"Invoice",Balance(1,("Room",9000),("Guest",1500),("Revenue",-10500)))};
        rows.Add(Row(3,"Apply",ApplyAdvance(rows,1)));
        Assert.Equal(4500,Assert.Single(FinancialDesk.JournalReceipts(rows)).Amount);
        Assert.Equal(6000,Net(rows,"Room")+Net(rows,"Guest"));
        var cmd=new MoneyRequest{Kind="Pay",Window="Auto",StayId=32,Currency="LKR",Amount=6000,Tender="Card"};
        rows.Add(Row(4,"Pay",Allocate(cmd,rows,1)));
        Assert.Equal(0,Net(rows,"Room")+Net(rows,"Guest"));
        Assert.Throws<FinanceError>(()=>Allocate(cmd,rows,1));
        cmd.Kind="Refund";
        cmd.Original=4;
        cmd.Amount=5000;
        var refund=Row(5,"Refund",Allocate(cmd,rows,1));
        refund.Original=4;
        rows.Add(refund);
        Assert.Equal(5000,Net(rows,"Room")+Net(rows,"Guest"));
        Assert.Equal(5500,FinancialDesk.JournalReceipts(rows).Sum(r=>r.Amount));
        Assert.Throws<FinanceError>(()=>Allocate(cmd,rows,1));
        cmd.Amount=1000;
        cmd.Tender="Cash";
        Assert.Throws<FinanceError>(()=>Allocate(cmd,rows,1));
        cmd.Tender="Card";
        cmd.StayId=33;
        Assert.Throws<FinanceError>(()=>Allocate(cmd,rows,1));
    }
}
