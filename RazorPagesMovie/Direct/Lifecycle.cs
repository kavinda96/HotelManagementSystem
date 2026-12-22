using Keeper.Direct;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using System.Security.Cryptography;
using System.Text.Json;
using static RazorPagesMovie.Services.DirectRecord;

namespace RazorPagesMovie.Services;

public sealed partial class DirectDesk
{
    static void Require(bool ok,string message="Review the current request and try again.")
    {
        if(!ok)throw new PricingUnavailable(message);
    }
    void Allow(string right)
    {
        if(db.Rights?.Has("direct.review")!=true || !db.Rights.Has("direct."+right))throw new UnauthorizedAccessException();
    }
    static bool Valid(Visitor? g)=>g!=null && !string.IsNullOrWhiteSpace(g.Name) && g.Name.Length<=100 &&
        g.Email is {Length:<=254} && HotelMail.Address(g.Email) && g.Phone is {Length:>=6 and <=30} &&
        g.Phone.All(c=>char.IsAsciiDigit(c)||"+ -()".Contains(c)) && g.Phone.Count(char.IsAsciiDigit) is >=6 and <=15 &&
        g.Notes is {Length:<=500} && !g.Name.Any(char.IsControl);

    internal async Task<Reply> Public(Command cmd,bool simulation=false,bool customer=false)
    {
        if(!Contract.ValidKey(cmd.Key)||!Contract.Routes.Contains(cmd.Operation))return new(400,"Invalid request");
        var p=await Policy();
        var now=DateTime.UtcNow;
        var hotel=await Name();
        if(cmd.Operation=="availability/search" && p.Enabled)
        {
            if(cmd.Stay==null)
            {
                var names=await RoomTypeNames.Load(db);
                var types=await db.AccommodationTypes.Where(x=>!x.Retired).ToListAsync();
                return new(200,new{hotel,p.Currency,p.Minimum,p.Maximum,p.Rooms,p.Mode,p.Contact,p.NoticeDays,p.LeadDays,
                    today=DateOnly.FromDateTime(ReservationBookingGuard.HotelToday(db)),
                    types=types.Select(x=>new{x.Code,name=RoomTypeNames.Display(names,x.LegacyKey)})});
            }
            return new(200,(await Price(cmd.Stay,p)).Public());
        }
        var doc=await db.Database.SqlQuery<string>($"SELECT Document AS [Value] FROM dbo.BookingRequests WHERE TenantId={T} AND HotelId={H} AND SecretHash={cmd.Key}").SingleOrDefaultAsync();
        var r=doc==null?null:JsonSerializer.Deserialize<DirectRecord>(doc)!;
        if(r==null && cmd.Operation=="quotes" && cmd.Stay!=null && p.Enabled)
        {
            var recent=await db.Database.SqlQuery<int>($"""
                SELECT COUNT(*) AS [Value] FROM dbo.BookingRequests
                WHERE TenantId={T} AND HotelId={H} AND Created>DATEADD(hour,-1,SYSUTCDATETIME())
                """).SingleAsync();
            if(recent>=300)return new(429,"Request limit reached.");
            var offer=await Price(cmd.Stay,p);
            r=new(){Simulation=simulation,Offers=[offer],Deadline=offer.ValidUntil};
            await Save(r,cmd.Key);
            await Log(r,"Quoted");
        }
        if(r==null || r.Simulation!=simulation || now>r.Offers[0].Created.AddDays(30))return new(404,"Unavailable");
        if(r.Deadline<=now && (r.Active()||r.State=="Quoted"))await Expire(r);
        if(r.StayId is int stayId)
        {
            var stay=await db.Reservations.AsNoTracking().SingleAsync(x=>x.Id==stayId);
            if(stay.validity!=1)r.State="Cancelled";
            var desk=new FinancialDesk(db);
            var access=db.Access;
            try
            {
                db.Access=StaffAccess.Cashier;
                await desk.LoadPayments(stayId);
                r.Received=new PaymentStatement(desk,stay,r.Current.Quote.Total).Received;
            }
            finally {db.Access=access;}
        }
        if(cmd.Operation is "booking-requests/retrieve" or "bookings/retrieve")
            return Summary(r,hotel);
        Require(p.Enabled);
        if(cmd.Operation=="quotes")
        {
            Require(Json(cmd.Stay!)==Json(r.Offers[0].Stay));
            return Summary(r,hotel);
        }
        if(cmd.Operation=="booking-requests" && r.Submitted.HasValue)
        {
            Require(cmd.Guest==r.Guest);
            return Summary(r,hotel);
        }
        if(cmd.Operation=="booking-requests/accept")
        {
            Require(r.State=="Offered" && cmd.Version==r.Version);
            var fresh=await Refresh(r,p);
            await Review(r,fresh,p.Mode is "Advance" or "Full");
            await Save(r);
            await Log(r,"Offer accepted");
            await Send(r,"Updated request received",r.Message(hotel));
            return Summary(r,hotel);
        }
        Require(r.State=="Quoted" && r.Deadline>now);
        if(cmd.Operation=="holds")
        {
            if(r.Hold==null)
            {
                await Block(r,await Refresh(r,p),r.Deadline);
                await Save(r);
                await Log(r,"Checkout hold");
            }
            return Summary(r,hotel);
        }
        Require(Valid(cmd.Guest));
        var guest=cmd.Guest!;
        var guestHash=Hash(guest.Email.ToUpperInvariant());
        var count=await db.Database.SqlQuery<int>($"""
            SELECT COUNT(*) AS [Value] FROM dbo.BookingRequests WHERE TenantId={T} AND HotelId={H} AND Ref<>{r.Ref}
            AND GuestHash={guestHash} AND (Created>DATEADD(day,-1,SYSUTCDATETIME()) OR Status IN ('PendingApproval','AwaitingAdvancePayment','Offered'))
            """).SingleAsync();
        Require(count<3);
        var active=await db.Database.SqlQuery<int>($"""
            SELECT COUNT(*) AS [Value] FROM dbo.BookingRequests WHERE TenantId={T} AND HotelId={H}
            AND Status IN ('PendingApproval','Offered','AwaitingAdvancePayment')
            """).SingleAsync();
        if(active>=200)return new(429,"Request limit reached.");
        if(cmd.Operation=="verification")
        {
            Require(p.VerifyEmail && p.Automatic && mail.Live && db.Staff!.State.Mail.Enabled && r.Verification==null);
            var code=Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
            r.Verification=Hash(code);r.VerifyAddress=guest.Email;r.Guest=guest;
            await Save(r);
            await Send(r,"Verify your email","Your one-time code is "+code);
            return new(200,"Check email");
        }
        Require(cmd.Operation=="booking-requests" && (!p.VerifyEmail || (r.VerifyAddress==guest.Email && cmd.Code!=null && r.Verification==Hash(cmd.Code))));
        var offerNow=await Refresh(r,p);
        var prior=await db.Database.SqlQuery<string>($"""
            SELECT Document AS [Value] FROM dbo.BookingRequests WHERE TenantId={T} AND HotelId={H} AND GuestHash={guestHash}
            AND Status IN ('Confirmed','PendingApproval','AwaitingAdvancePayment','Offered')
            """).ToListAsync();
        Require(!prior.Any(x=>Json(JsonSerializer.Deserialize<DirectRecord>(x)!.Current.Stay)==Json(r.Current.Stay)));
        r.CustomerMail=simulation && customer && mail.CustomerEnabled(db.Staff?.State.Mail);
        r.SubmittedQuote=r.Current;r.Guest=guest;r.Submitted=now;r.Verification=null;
        if(p.Mode=="Instant")await ConvertStay(r,offerNow,null);
        else await Review(r,offerNow,p.Mode is "Advance" or "Full");
        await Save(r);
        await Log(r,"Request received");
        await Send(r,r.State switch{"Confirmed"=>"Booking confirmed","AwaitingAdvancePayment"=>"Advance payment requested",_=>"We have received your booking request"},r.Message(hotel)+"\nNo payment has been collected.");
        await Send(r,"New direct booking request","Open Booking Requests in KEEPER.",recipient:p.Contact);
        return Summary(r,hotel);
    }

    static Reply Summary(DirectRecord r,string hotel)=>new(200,new{
        hotel,reference=r.Ref,status=r.Label(),payment=r.Payment(),r.Version,r.Deadline,
        amountRequired=r.Due,nights=r.Current.Stay.Departure.DayNumber-r.Current.Stay.Arrival.DayNumber,
        guests=r.Current.Quote.Request.Party().Length,quote=r.Current.Public(),message=r.Message(hotel),r.Reason});

    async Task Review(DirectRecord r,Offer offer,bool payment)
    {
        var p=offer.Policy;
        Require(!payment || p.Manual && p.Deposit(offer.Quote.Total)>0);
        await Release(r);
        r.State=payment?"AwaitingAdvancePayment":"PendingApproval";
        r.Deadline=DateTime.UtcNow.AddHours(payment?p.PaymentHours:p.ExpiryHours);
        r.Offers[^1]=r.Current with {ValidUntil=r.Deadline};
        r.Due=payment?p.Deposit(offer.Quote.Total):0;
        r.Reminded=false;
        if(payment?p.BlockPayment:p.BlockPending)await Block(r,offer,r.Deadline);
    }
    internal async Task Expire(DirectRecord r)
    {
        Require((r.Active()||r.State=="Quoted") && r.Deadline<=DateTime.UtcNow);
        await Release(r);
        r.State="Expired";
        await Save(r);
        await Log(r,"Expired");
        if(r.Submitted!=null)await Send(r,"Booking request expired");
    }

    public async Task Act(string reference,int version,string action,string? reason,Selection? proposed=null,BookingPayment? paid=null)
    {
        Allow(action switch{
            "confirm"=>"approve","decline" or "cancel"=>"decline","revise"=>"revise",
            "deposit"=>"deposit","verify"=>"verify","message" or "resend" or "note"=>"review",
            _=>throw new UnauthorizedAccessException()});
        var r=await Find(reference)??throw new PricingUnavailable("Request unavailable.");
        Require(r.Active() && r.Version==version && r.Deadline>DateTime.UtcNow && reason?.Length is not >500);
        var p=await Policy();
        var subject="";
        reason=reason?.Trim()??"";
        switch(action)
        {
            case "note":
                Require(reason.Length>0);
                await Log(r,"Internal note",reason);return;
            case "message":
            case "resend":
                Require(action=="resend" || reason.Length>0);
                await Save(r);
                await Log(r,action,reason);
                await Send(r,action=="message"?"Message from reservations":"Booking request update",
                    action=="message"?reason:r.Message(await Name()),true);
                return;
            case "decline":
            case "cancel":
                Require(reason.Length>0,"Give a guest-facing reason.");
                await Release(r);
                r.Reason=reason;
                r.State=action=="decline"?"Declined":"Cancelled";
                subject="Booking request "+r.State.ToLowerInvariant();break;
            case "revise":
                var next=await Price(proposed??r.Current.Stay,p,r.Hold);
                subject=Json(next.Stay)==Json(r.Current.Stay)?"Revised quotation":"Alternative accommodation proposal";
                await Release(r);
                r.Deadline=DateTime.UtcNow.AddHours(p.ExpiryHours);
                r.Offers.Add(next with{ValidUntil=r.Deadline});
                r.State="Offered";r.Due=0;break;
            case "deposit":
                Require(r.State=="PendingApproval" && p.Manual);
                await Review(r,await Refresh(r,p),true);
                subject="Advance payment requested";break;
            case "verify":
            case "confirm":
                Allow("approve");
                Require(db.Rights!.Has("create"));
                if(action=="verify")
                {
                    Require(p.Manual && r.State=="AwaitingAdvancePayment" && paid!=null &&
                        paid.Amount==r.Due && paid.Amount>0 && paid.Method is "Cash" or "Bank" or "Card" &&
                        !string.IsNullOrWhiteSpace(paid.Reference) && paid.Reference.Length<=100 && db.Rights.Money("Deposit"));
                }
                else Require(r.State=="PendingApproval" && p.Mode is "Request" or "Instant" && paid==null);
                await ConvertStay(r,await Refresh(r,p),paid);
                subject="Booking confirmed";break;
        }
        r.Answered??=DateTime.UtcNow;
        await Save(r);
        await Log(r,subject,reason);
        if(r.Received>0)await Send(r,"Payment received",$"{r.Current.Stay.Currency} {r.Received:N2}");
        await Send(r,subject,reason);
    }
}
