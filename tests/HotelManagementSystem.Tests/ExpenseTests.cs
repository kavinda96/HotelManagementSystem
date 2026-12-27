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
}
