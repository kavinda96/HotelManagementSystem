using RazorPagesMovie.Data;
using RazorPagesMovie.Services;
using Xunit;

public class StockTests
{
    readonly StockBook book=new();
    readonly ExpenseBook costs=new();
    readonly DateTime day=new(2028,2,1);
    Guid order,bill,item;
    StockEntry Add(StockInput x){
        var e=book.Create(Guid.NewGuid(),x,costs,day,"staff");
        book.Apply(e);
        return e;
    }
    public StockTests(){
        costs.Suppliers.Add("Synthetic");
        var invoice=costs.Create(Guid.NewGuid(),new("Bill","Soap","Housekeeping","Synthetic",Amount:10,Date:day), "owner",day,true,true);
        costs.Apply(invoice);
        bill=invoice.Id;
        item=Add(new("Item","Soap","Housekeeping","each",Quantity:1)).Id;
        order=Add(new("Order",Supplier:"Synthetic",Target:item,Quantity:3,Price:3.3333m,Currency:"LKR")).Id;
    }
    StockInput Receipt(decimal qty)=>new("Receive",Target:order,Quantity:qty,Bill:bill,Expiry:day.AddDays(2),Note:"test");
    StockInput Move(Guid lot,string action,decimal qty,string from="Main store")=>new(action,Target:lot,Quantity:qty,Location:from,Destination:"Kitchen",Note:"test");
    [Fact] public void PartialReceiptsConserveCentsAndCapOrders(){
        Add(Receipt(1));Add(Receipt(1));Add(Receipt(1));
        Assert.Equal(10,book.Allocated(bill));
        Assert.Equal(10,book.Active.Sum(x=>x.Value.Value));
        Assert.Throws<AccessConflict>(()=>Add(Receipt(1)));
        Assert.Equal(10,costs.Bills[bill].Balance);
        Assert.Empty(book.Low(day));
        Assert.Single(book.Low(day.AddDays(3)));
    }
    [Fact] public void MovementAndCountPreserveValue(){
        var id=Add(Receipt(3)).Id;
        Add(Move(id,"Transfer",2));
        Assert.Equal(10,book.Active.Sum(p=>p.Value.Value));
        Assert.Throws<AccessConflict>(()=>Add(Move(id,"Issue",2)));
        Assert.Throws<AccessConflict>(()=>Add(Move(id,"Return",1)));
        Add(Move(id,"Issue",1,"Kitchen"));
        Add(Move(id,"Waste",1));
        Add(Move(id,"Count",0,"Kitchen"));
        Assert.Empty(book.Active);
        Assert.Equal(0,book.History.Where(e=>e.Input.Action!="Transfer").Sum(e=>e.Value));
    }
    [Fact] public void ReturnReleasesAllocationOnce(){
        var id=Add(Receipt(3)).Id;
        Add(Move(id,"Return",3));
        Assert.Throws<AccessConflict>(()=>Add(Move(id,"Return",3)));
        Assert.Equal(0,book.Allocated(bill));
        Assert.Equal(3,book.Remaining(order));
    }
    [Fact] public void RejectExpiredOrUnapprovedStock(){
        Assert.Throws<AccessConflict>(()=>Add(Receipt(1) with{Expiry=day.AddDays(-1)}));
        Assert.Throws<AccessConflict>(()=>Add(Receipt(1) with{Bill=Guid.NewGuid()}));
        costs.Bills[bill].Review="Owner";
        Assert.Throws<AccessConflict>(()=>Add(Receipt(1)));
        costs.Bills[bill].Review="";
        var id=Add(Receipt(1)).Id;
        Assert.Throws<AccessConflict>(()=>book.Create(Guid.NewGuid(),Move(id,"Issue",1),costs,day.AddDays(3),"staff"));
    }
    [Fact] public void SeparateMoveAndPurchaseRights(){
        var rights=new HotelRights(new(),new("Manager",[],["stock.buy","stock.manage"]),false,day,12);
        Assert.True(StockBook.Allowed(rights,"Issue"));
        Assert.False(StockBook.Allowed(rights,"Receive"));
        Assert.False(StockBook.Allowed(rights,"Count"));
    }
}