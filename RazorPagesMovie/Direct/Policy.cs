using Keeper.Direct;
using RazorPagesMovie.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
namespace RazorPagesMovie.Services;

public sealed record DirectPolicy
{
    public bool Enabled {get;set;}
    public string Mode {get;set;}="Request";
    public int ExpiryHours {get;set;}=48;
    public int ResponseHours {get;set;}=12;
    public int PaymentHours {get;set;}=12;
    public int NoticeDays {get;set;}
    public int LeadDays {get;set;}=365;
    public int Minimum {get;set;}=1;
    public int Maximum {get;set;}=30;
    public int Rooms {get;set;}=4;
    public bool BlockPending {get;set;}
    public bool BlockPayment {get;set;}
    public int HoldLimit {get;set;}=2;
    public bool Manual {get;set;}
    public decimal Percent {get;set;}=25;
    public decimal Fixed {get;set;}
    public string Currency {get;set;}="LKR";
    public bool Automatic {get;set;}
    public bool VerifyEmail {get;set;}
    public string Contact {get;set;}="";
    public string? Cancellation {get;set;}="";
    public string? Instructions {get;set;}="";
    public string Intro {get;set;}="No payment required today.\n\nSubmit your booking request without making an advance payment. Our reservations team will review your request and contact you via email to confirm your stay.";
    public string Thanks {get;set;}="Your booking request has been successfully submitted. Our reservations team will review your request and contact you via email.";

    public void Validate()
    {
        if(VerifyEmail && !Automatic || Mode is not ("Request" or "Instant" or "Advance" or "Full") ||
            ExpiryHours is <1 or >168 || ResponseHours<0 || ResponseHours>ExpiryHours ||
            PaymentHours is <1 or >168 || LeadDays is <1 or >730 || NoticeDays<0 || NoticeDays>LeadDays ||
            Minimum<1 || Maximum<Minimum || Maximum>90 || Rooms is <1 or >10 || HoldLimit is <0 or >20 ||
            Currency is not ("LKR" or "USD") || Percent is <0 or >100 || Fixed is <0 or >10000000 ||
            Fixed!=decimal.Round(Fixed,2) || (Manual && Mode!="Full" && (Fixed>0)==(Percent>0)) ||
            (Enabled && ((!Manual && Mode is "Advance" or "Full") || !HotelMail.Address(Contact))) ||
            new[]{Cancellation,Instructions,Intro,Thanks}.Any(x=>x?.Length>800))
            throw new PricingUnavailable("Review booking limits, contact and deposit rules. Use either a percentage or a fixed amount. Paid modes need manual verification.");
    }

    public void Check(Selection s,DateOnly today)
    {
        Validate();
        int nights=s.Departure.DayNumber-s.Arrival.DayNumber, lead=s.Arrival.DayNumber-today.DayNumber;
        if(!Enabled || s.Currency!=Currency || lead<NoticeDays || lead>LeadDays ||
           nights<Minimum || nights>Maximum || s.Rooms is not {Length:>0} || s.Rooms.Length>Rooms ||
           s.Rooms.Any(r=>r==null||r.Type is not {Length:>0 and <=32} || r.Adults is <1 or >10 ||
             r.Children is not {Length:<=10} || r.Children.Any(c=>c is <0 or >17)))
            throw new PricingUnavailable("Stay outside direct booking limits.");
    }
    public decimal Deposit(decimal total)=>Mode=="Full"?total:
        Fixed>0?Math.Min(total,Fixed):decimal.Round(total*Percent/100,2,MidpointRounding.AwayFromZero);
}

public record Offer(Selection Stay,DeskQuote Quote,DirectPolicy Policy,DateTime Created,DateTime ValidUntil)
{
    public object Public()=>new {
        Stay,Quote.Total,Created,ValidUntil,serviceCharge=0,
        rooms=Quote.Lines.Select(l=>new {l.Name,l.Total,allocation=l.Party,
            nightly=l.Nights.Select(n=>new {n.Date,n.Gross,n.IncludedTax,n.TaxPercent,n.Supplement,plan=n.Plan?.Name??"Standard"})}),
        discount=Quote.Pricing is {} sale?Math.Max(0,sale.Original.Sum()-Quote.Total):0,
        Policy.Mode,Policy.Cancellation,Policy.Instructions,Policy.ResponseHours,Policy.Contact,Policy.VerifyEmail,Policy.PaymentHours,
        required=Policy.Mode is "Advance" or "Full"?Policy.Deposit(Quote.Total):0,
        action=Policy.Mode=="Request"?"Request Booking":Policy.Mode=="Instant"?"Confirm stay":"Request payment instructions",
        message=Policy.Mode=="Request"?Policy.Intro:Policy.Mode=="Instant"?"Pay at the hotel.":"Confirmation requires verified payment."
    };
    public string Conditions()=>JsonSerializer.Serialize(new {
        Stay,Policy.Mode,Policy.Currency,Policy.Cancellation,Policy.Instructions,Policy.Fixed,Policy.Percent,
        Policy.PaymentHours,Policy.Manual,Policy.VerifyEmail,
        lines=Quote.Lines.Select(l=>new{l.Name,l.Version,l.Party,nights=l.Nights.Select(n=>new {n.Date,n.Gross,n.IncludedTax,n.TaxPercent,n.Supplement,n.Plan})})
    });
}

public sealed class DirectRecord
{
    public bool Simulation {get;set;}
    public bool CustomerMail {get;set;}
    public string Ref {get;set;}=Convert.ToHexString(RandomNumberGenerator.GetBytes(12));
    public string State {get;set;}="Quoted";
    public int Version {get;set;}
    public DateTime Deadline {get;set;}
    public DateTime? Submitted {get;set;}
    public DateTime? Answered {get;set;}
    public Offer? SubmittedQuote {get;set;}
    public List<Offer> Offers {get;set;}=[];
    [System.Text.Json.Serialization.JsonIgnore] public Offer Current=>Offers[^1];
    public Visitor? Guest {get;set;}
    public Guid? Hold {get;set;}
    public int? StayId {get;set;}
    public decimal Due {get;set;}
    public decimal Received {get;set;}
    public string? Verification {get;set;}
    public string? VerifyAddress {get;set;}
    public bool Reminded {get;set;}
    public string? Reason {get;set;}
    public bool Active()=>State is "PendingApproval" or "AwaitingAdvancePayment" or "Offered";
    public static string Hash(string value)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    public string Payment()=>Received==0?"Unpaid":Received>=Current.Quote.Total?"FullyPaid":"PartiallyPaid";
    public string Label()=>State switch {
        "PendingApproval"=>"Awaiting Confirmation","AwaitingAdvancePayment"=>"Awaiting payment",
        "Offered"=>"Review new offer","Quoted"=>"Quotation",_=>State};
    public string Message(string hotel)=>State switch{
        "PendingApproval"=>$"Booking request received!\n\nThank you for choosing {hotel}.\n\n{Current.Policy.Thanks}\n\nBooking Reference: {Ref}\nStatus: Awaiting Confirmation\n\nPlease note that your reservation is not yet confirmed.",
        "Confirmed"=>"Your reservation is confirmed.",
        "AwaitingAdvancePayment"=>"Your reservation is not yet confirmed. Contact the hotel to arrange payment.",
        "Offered"=>"Review the updated terms. Acceptance returns your request to hotel review.",
        _=>Label()};
}
