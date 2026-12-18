using System.Text.Json;
using RazorPagesMovie.Services;
using static RazorPagesMovie.Services.JournalRules;

var rows=new List<JournalRow>();
void Check(bool value,string name)
{
    if(!value)throw new Exception(name);
    Console.WriteLine("PASS "+name);
}
void Reject(Action action,string name)
{
    try { action(); }
    catch(FinanceError){ Check(true,name); return; }
    throw new Exception(name);
}
void Post(string kind,decimal amount,string window="Room",string tender="Cash",long? original=null,int stay=7)
{
    var request=new MoneyRequest{Kind=kind,Amount=amount,StayId=stay,Currency="USD",Tender=tender,
        Window=window,Destination="Company",Original=original,Debtor="ACME",Due=new DateTime(2027,1,1)};
    var lines=Allocate(request,rows,300);
    if(lines.Sum(x=>x.Functional)!=0 || lines.Sum(x=>x.Amount)!=0)throw new Exception("Unbalanced "+kind);
    rows.Add(new(){Id=rows.Count+1,Kind=kind,Currency="USD",StayId=stay,Original=original,Entries=JsonSerializer.Serialize(lines)});
}
rows.Add(new(){Id=1,StayId=7,Currency="USD",Kind="Invoice",
    Entries=JsonSerializer.Serialize(Balance(300,("Room",110),("Tax",-10),("Accommodation",-100)))});
Post("Deposit",40);
Check(Net(rows,"Deposit")==-40 && Net(rows,"Accommodation")==-100,"advance is a liability");
Post("Apply",40);
Reject(()=>Post("Apply",40),"cannot reuse deposit");
Post("Transfer",30);
Post("Pay",15);
Post("Pay",25,tender:"Card");
Check(Net(rows,"Room")==0 && Net(rows,"Company")==30,"split tender and folio transfer");
Post("Refund",10,tender:"Card",original:6);
Check(Net(rows,"Room")==10,"partial refund reopens debt");
Reject(()=>Post("Refund",16,tender:"Card",original:6),"refund cap");
Reject(()=>Post("Refund",1,tender:"Bank",original:6),"wrong tender");
Reject(()=>Post("Pay",1,stay:8),"different reservation");
Post("InvoiceAR",30,"Company");
Post("Collect",12,tender:"Bank",original:8);
Check(Net(rows,"AR|2027-01-01|ACME")==18,"partial debt collection");
Reject(()=>Post("Collect",19,original:8),"receivable cap");
Reject(()=>Post("Pay",0.001m),"minor units");
Reject(()=>Balance(1,("Guest",5),("Cash",-6)),"unbalanced source");
var fx=Balance(1.5m,("Room",.02m),("Tax",-.01m),("Accommodation",-.01m));
Check(fx.Sum(x=>x.Functional)==0 && fx.Last().Account=="FX rounding","FX residual");
var cmd=new MoneyRequest{RequestId=Guid.NewGuid(),Amount=1};
var hash=cmd.Hash("actor");
Check(hash==cmd.Hash("actor") && hash!=cmd.Hash("other"),"actor-bound retry");
cmd.Amount=2;
Check(hash!=cmd.Hash("actor"),"changed payload");
var settlement=ClearFx(Balance(310,("Bank",10),("Room",-10)),rows);
Check(settlement.Sum(x=>x.Functional)==0 && settlement.Last().Account=="FX gain or loss","settled FX difference");
var figures=new NightCounts(10,8,7,700);
Check(figures.Occupancy==80 && figures.Adr==100 && figures.RevPar==70,"daily operating metrics");
var none=new NightCounts(0,0,0,0);
Check(none.Adr==null && none.Occupancy==null && none.RevPar==null,"zero denominators");
Reject(()=>new NightCounts(1,2,1,25).Validate(),"capacity counts");

foreach(var kind in new[]{"MoveDeposit","Opening","Complimentary","ServiceCharge","Reverse","Refund","Close"})
    Reject(()=>Authorize(kind,false,true),"cashier cannot execute or replay "+kind);
Reject(()=>Authorize("Pay",false,false),"report-only user cannot take payment");
Check(ServiceFee(10.05m,10)==1.01m,"service fee rounds once");
Reject(()=>ServiceFee(10,101),"service percentage limit");
Reject(()=>ServiceFee(0,10),"no service fee without eligible extras");
var move=MoveCredit(50,35,305);
Check(move.Source.Concat(move.Target).GroupBy(x=>x.Account).All(g=>g.Sum(x=>x.Amount)==0 &&
    g.Sum(x=>x.Functional)==0) && move.Source[0].Amount==35,"transfer preserves deposit liability");
Reject(()=>MoveCredit(15,16,305),"cannot transfer used credit");
cmd.ReplacementStayId=17;
var transferHash=cmd.Hash("actor");
cmd.ReplacementStayId=18;
Check(transferHash!=cmd.Hash("actor"),"cannot redirect a retry");
Post("Complimentary",5);
Check(Net(rows,"Room")==5 && Net(rows,"Complimentary")==5,"approved allowance reduces debt");
Reject(()=>Post("Complimentary",6),"allowance cannot create guest credit");
rows.Add(new(){Id=10,StayId=7,Currency="USD",Kind="Reverse",Original=9,
    Entries=JsonSerializer.Serialize(Balance(300,("Bank",-12),("AR|2027-01-01|ACME",12)))});
Post("Collect",30,tender:"Bank",original:8);
Check(Net(rows,"AR|2027-01-01|ACME")==0,"reversed collection restores source limit");
Reject(()=>Post("Collect",1,original:8),"settled source cannot be collected twice");
