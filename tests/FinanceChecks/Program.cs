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

var trial=ParseOpening("-,Safe,120.25\n7,Deposit,-50\n-,Opening equity,-70.25",120.25m);
Check(trial.Length==3 && trial.Sum(x=>x.Value)==0,"balanced opening with carried liability");
Reject(()=>ParseOpening("-,Safe,50\n-,Opening equity,-50",45),"opening debit control");
Reject(()=>ParseOpening("-,Safe,50\n-,Opening equity,-49",50),"unbalanced opening");
Reject(()=>ParseOpening("-,Safe,50\n-,Safe,10\n-,Opening equity,-60",60),"duplicate opening line");
Reject(()=>ParseOpening("-,Safe,50\n-,Deposit,-50",50),"unassigned advance");
Reject(()=>ParseOpening("7,Deposit,10\n-,Opening equity,-10",10),"wrong deposit sign");
Reject(()=>ParseOpening("-,Safe,5.005\n-,Opening equity,-5.005",5.005m),"opening minor units");
Reject(()=>Authorize("CarryForward",false,true),"cashier cannot import");
Reject(()=>Authorize("Reconcile",false,true),"cashier cannot approve treasury");
Check(new Reconciliation("Bank",110,105).Difference==-5,"statement shortage");
var b1=Guid.NewGuid();
var b2=Guid.NewGuid();
BedOffer[] offers=[new(2,b1),new(2,b2)];
var combined=Inventory([1,2,3],offers,[new(1,null,true),new(2,b1,true),new(3,null,false)],75,20);
Check(combined.Rooms==new NightCounts(2,2,1,75) && combined.Beds==new NightCounts(2,1,1,20),"separate room and bed nights");
var privateSale=Inventory([1,2],offers,[new(2,null,true)],40,0);
Check(privateSale.Beds.Available==0 && privateSale.Rooms.Available==2,"private hire removes entire bed pool");
Reject(()=>Inventory([1,2],offers,[new(2,null,true),new(2,b1,true)],40,20),"mixed double sale");
Reject(()=>Inventory([1,2],offers,[new(2,b1,true),new(2,b1,true)],0,40),"duplicate bed");
Reject(()=>Inventory([1],offers,[new(2,b1,true)],0,20),"blocked room removes bed capacity");
var adjusted=Inventory([],[],[],0,0,-30,20);
Check(adjusted.RoomCorrections==-30 && adjusted.Rooms.Adr==null,"prior period correction without phantom night");
var scale=Enumerable.Range(1,500).Select(i=>new UnitSale(i,null,true)).ToArray();
var watch=System.Diagnostics.Stopwatch.StartNew();
for(var day=0;day<365;day++)
    if(Inventory(Enumerable.Range(1,500),[],scale,50000,0).Rooms.RevPar!=100) throw new Exception("inventory scale");
Console.WriteLine($"PASS 365 x 500 synthetic room nights in {watch.ElapsedMilliseconds}ms (calculation only)");

var current=new DateTime(2026,12,19);
var modes=new List<JournalRow>{new(){Kind="Open",BusinessDate=current}};
Reject(()=>Authorize("Pause",false,true),"cashier cannot pause");
Reject(()=>Authorize("Resume",false,true),"cashier cannot resume");
Reject(()=>CheckMode(modes,"Resume"),"already active");
CheckPause(modes,current);
modes.Add(new(){Kind="Pause",BusinessDate=current});
Check(Paused(modes),"paused hotel");
Reject(()=>CheckMode(modes,"Pay"),"no payments while paused");
Reject(()=>CheckMode(modes,"Pause"),"no duplicate pause");
CheckMode(modes,"Resume");
modes.Add(new(){Kind="Resume",BusinessDate=current});
Check(!Paused(modes),"resumed hotel");
modes.Add(new(){Kind="Float",BusinessDate=current});
Reject(()=>CheckPause(modes,current),"close activity before pause");
modes.Add(new(){Kind="Deposit",StayId=1,Entries=JsonSerializer.Serialize(new[]{new Posting("Deposit",-50,-50)})});
modes.Add(new(){Kind="Apply",StayId=2,Entries=JsonSerializer.Serialize(new[]{new Posting("Deposit",50,50)})});
Reject(()=>CheckPause(modes,current.AddDays(1)),"balances cannot offset across reservations");

var automation=new List<JournalRow>();
void AddReceipt(Posting[] postings,string kind="Apply") =>
    automation.Add(new JournalRow {Id=automation.Count+1,StayId=76,Currency="USD",Kind=kind,Entries=JsonSerializer.Serialize(postings)});
Check(ApplyAdvance(automation,300).Length==0,"unpaid reservation has no allocation");
AddReceipt(Balance(300,("Card",120),("Deposit",-120)),"Deposit");
Check(ApplyAdvance(automation,300).Length==0,"cash before invoice remains a liability");
AddReceipt(Balance(310,("Room",80),("Guest",20),("Company",15),("Accommodation",-115)),"Invoice");
AddReceipt(ApplyAdvance(automation,310));
Check(Net(automation,"Room")==0 && Net(automation,"Guest")==0 && Net(automation,"Company")==15 &&
    Net(automation,"Deposit")==-20 && Net(automation,"Card")==120,"auto allocation keeps excess and protects company folio");
Check(ApplyAdvance(automation,310).Length==0,"no double use after allocation");
var refundAdvance=new MoneyRequest {Kind="RefundDeposit",Original=1,StayId=76,Currency="USD",Tender="Cash",Amount=20};
Reject(()=>Allocate(refundAdvance,automation,310),"advance refund matches tender");
refundAdvance.Tender="Card";
refundAdvance.Amount=21;
Reject(()=>Allocate(refundAdvance,automation,310),"advance refund cannot reuse applied credit");
refundAdvance.Amount=20;
AddReceipt(ClearFx(Allocate(refundAdvance,automation,310),automation),"RefundDeposit");
Check(Net(automation,"Deposit")==0 && automation.SelectMany(x=>x.Read()).Where(x=>x.Account=="Deposit")
    .Sum(x=>x.Functional)==0 && automation.All(x=>x.Read().Sum(y=>y.Functional)==0),"foreign credit fully cleared and balanced");
