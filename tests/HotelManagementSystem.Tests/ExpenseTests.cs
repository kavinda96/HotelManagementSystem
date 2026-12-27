using RazorPagesMovie.Services;
using RazorPagesMovie.Data;
using Xunit;

public class ExpenseTests
{
    readonly ExpenseBook book=new();
    readonly DateTime today=new(2028,1,31);
    CostEvent Add(CostInput x,string actor="a",bool owner=false){
        var e=book.Create(Guid.NewGuid(),x,actor,today,true,owner);
        book.Apply(e);
        return e;
    }
    CostInput Bill(decimal n)=>new("Bill","Power","Utilities",Amount:n,Date:today);
    [Fact] public void ApprovalBoundariesAndSeparation(){
        Add(new("Policy","Set",Amount:100,OwnerLimit:500,Review:true),owner:true);
        Assert.Equal("",Add(Bill(100)).Review);
        Assert.Equal("Manager",Add(Bill(101)).Review);
        var id=Add(Bill(500)).Id;
        var approve=new CostInput("Approve","Checked",Target:id);
        Assert.Throws<AccessConflict>(()=>Add(approve,owner:true));
        Assert.Throws<AccessConflict>(()=>Add(approve,"b"));
        Assert.Throws<AccessConflict>(()=>Add(new("Pay","Payment",Amount:100,Method:"Bank",Target:id)));
        Add(approve,"b",true);
        Assert.Equal("Unpaid",book.Bills[id].Status);
    }
    [Fact] public void PartialSettlementProtectsFloatAndCurrency(){
        var id=Add(Bill(200)).Id;
        var pay=new CostInput("Pay","Payment",Amount:100,Method:"Petty cash",Target:id);
        Assert.Throws<AccessConflict>(()=>Add(pay));
        Add(new("Fund","Transfer",Amount:150));
        Add(pay);
        Assert.Equal(50,book.Float("LKR"));
        Assert.Equal(100,book.Bills[id].Balance);
        Assert.Throws<AccessConflict>(()=>Add(pay with{Currency="USD",Method="Bank"}));
        Add(pay with{Method="Bank"});
        Assert.Throws<AccessConflict>(()=>Add(pay with{Method="Bank"}));
        Add(new("Undo","Correction",Target:id));
        Assert.Equal(150,book.Float("LKR"));
        Assert.Equal(200,book.History.Last().Data.Amount);
        Assert.Equal(100,ExpenseBook.FloatChange(book.History.Last()));
        Assert.Equal(new decimal[]{150,-100,100},book.History.Select(ExpenseBook.FloatChange).Where(x=>x!=0));
        Assert.Equal(0,book.Float("USD"));
        Assert.Equal(200,book.Bills[id].Balance);
    }
    [Fact] public void AnchorAndReplay(){
        Add(Bill(5) with{Action="Monthly"});
        var end=today.AddMonths(2);
        var all=book.Due(end).ToArray();
        Assert.Equal(new[]{31,29,31},all.Select(x=>x.Date!.Value.Day));
        foreach(var x in all)book.Apply(book.Create(Guid.NewGuid(),x,"Scheduler",end,false,false,scheduled:true));
        Assert.Empty(book.Due(end));
        Assert.Equal(15,book.Bills.Values.Sum(x=>x.Balance));
    }
    [Fact] public void RejectDuplicateReferencesAndFractions(){
        Add(Bill(1) with{Reference="INV"});
        Assert.Throws<AccessConflict>(()=>Add(Bill(1) with{Reference="inv"}));
        Assert.Throws<AccessConflict>(()=>Add(Bill(1.005m)));
    }
    [Fact] public void OwnerThresholdSurvivesApprovalAndPolicyChanges(){
        Add(new("Policy","Set",Amount:100,OwnerLimit:500,Review:true),owner:true);
        var id=Add(Bill(500)).Id;
        Add(new("Approve","Reviewed",Target:id),"owner",true);
        Add(new("Policy","Disable"),"owner",true);
        var reverse=new CostInput("Reverse","Correction",Target:id);
        Assert.Throws<AccessConflict>(()=>Add(reverse,"manager"));
        Add(new("Pay","Partial",Target:id,Method:"Bank",Amount:50));
        var undo=new CostInput("Undo","Correction",Target:id);
        Assert.Throws<AccessConflict>(()=>Add(undo,"manager"));
        Assert.Equal(450,book.Bills[id].Balance);
        Assert.Throws<AccessConflict>(()=>Add(reverse,"owner",true));
        Add(undo,"owner",true);
        Add(reverse,"owner",true);
        Assert.True(book.Bills[id].Void);
        Assert.Throws<AccessConflict>(()=>Add(reverse,"owner",true));
    }

    [Fact] public void ScheduledBillsCannotBeApprovedByScheduleAuthor(){
        Add(new("Policy","Set",Amount:100,OwnerLimit:500,Review:true),owner:true);
        Add(Bill(250) with{Action="Monthly"},"author");
        var generated=book.Create(Guid.NewGuid(),book.Due(today).Single(),"Scheduler",today,false,false,scheduled:true);
        book.Apply(generated);
        var approve=new CostInput("Approve","Checked",Target:generated.Id);
        Assert.Throws<AccessConflict>(()=>Add(approve,"author"));
        Add(approve,"other");
        Assert.Equal("Unpaid",book.Bills[generated.Id].Status);
        Assert.Throws<AccessConflict>(()=>Add(approve,"other"));
    }
}
