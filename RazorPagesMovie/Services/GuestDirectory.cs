using System.Data;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;

namespace RazorPagesMovie.Services;

public sealed class GuestDirectory(RazorPagesMovieContext db)
{
    public sealed class Card
    {
        public Guid Id {get;set;}
        public string FullName {get;set;}="";
        public string Contact {get;set;}="";
        public string Preferences {get;set;}="";
        public bool ContactConsent {get;set;}
        public int Revision {get;set;}
    }
    public sealed class Registration
    {
        public int ReservationId {get;set;}
        public int Slot {get;set;}
        public Guid GuestId {get;set;}
    }
    IQueryable<Card> Cards()
    {
        var (t,h)=DeskPolicy.Scope(db);
        return db.Database.SqlQuery<Card>($"""
            SELECT Id,FullName,Contact,Preferences,ContactConsent,Revision
            FROM dbo.GuestCards WHERE TenantId={t} AND HotelId={h} AND MergedInto IS NULL
            """);
    }
    public Task<Card?> Find(Guid id)=>Cards().SingleOrDefaultAsync(x=>x.Id==id);
    public Task<List<Card>> Search(string term)
    {
        term=term.Trim();
        if(term.Length is <2 or >180) return Task.FromResult(new List<Card>());
        return Cards().Where(x=>x.FullName.Contains(term) || x.Contact.Contains(term))
            .OrderBy(x=>x.FullName).ThenBy(x=>x.Id).Take(25).ToListAsync();
    }
    // Older property databases can serve folios before guest registration is installed.
    public async Task<bool> SupportsRegistration() =>
        await db.Database.SqlQuery<int>($"""
            SELECT CASE WHEN OBJECT_ID(N'dbo.GuestRegistration', N'U') IS NOT NULL
                         AND OBJECT_ID(N'dbo.GuestCards', N'U') IS NOT NULL
                   THEN 1 ELSE 0 END AS [Value]
            """).SingleAsync() == 1;

    public sealed record RegisteredGuest(int Slot, string Name);
    public Task<List<RegisteredGuest>> ForReservation(int reservationId) =>
        (from registration in Registrations()
         join card in Cards() on registration.GuestId equals card.Id
         where registration.ReservationId == reservationId
         orderby registration.Slot
         select new RegisteredGuest(registration.Slot, card.FullName)).ToListAsync();

    public IQueryable<Registration> Registrations()
    {
        var (t,h)=DeskPolicy.Scope(db);
        return db.Database.SqlQuery<Registration>($"""
            SELECT ReservationId,Slot,GuestId FROM dbo.GuestRegistration WHERE TenantId={t} AND HotelId={h}
            """);
    }
    async Task Audit(Guid id,string action,int? stay=null,int? slot=null,Guid? target=null)
    {
        var (t,h)=DeskPolicy.Scope(db);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT dbo.GuestEvents(TenantId,HotelId,GuestId,EventName,Actor,ReservationId,Slot,TargetId)
            VALUES({t},{h},{id},{action},{db.Actor},{stay},{slot},{target})
            """);
        ActivityCommit.Add(db,action switch {
            "Create"=>"Guest profile created","Correct"=>"Guest profile updated","Unlink"=>"Guest unlinked",
            "Register"=>"Guest registered","Merge"=>"Guest profiles merged","ReceiveMerge"=>"Profile merge received",
            _=>"Guest directory updated"
        },$"Guest {id:D}"+(stay.HasValue?$" · Reservation #{stay}":"")+(target.HasValue?$" · Guest {target:D}":""));
    }
    public async Task<List<Card>> Matches(Card input)
    {
        var name=input.FullName.Trim();
        var contact=input.Contact.Trim();
        return await Cards().Where(x=>x.Id!=input.Id && (x.FullName==name ||
            (contact!="" && x.Contact==contact))).OrderBy(x=>x.Id).Take(25).ToListAsync();
    }
    public async Task<Guid?> Save(Card input,bool reviewed)
    {
        var (t,h)=DeskPolicy.Scope(db);
        var name=input.FullName.Trim();
        var contact=input.Contact.Trim();
        var preferences=input.Preferences.Trim();
        if(name.Length is <2 or >120 || contact.Length>180 || preferences.Length>500 ||
            input.ContactConsent && contact.Length==0) return null;
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        if(!reviewed && (await Matches(input)).Count!=0) return null;
        if(input.Id!=Guid.Empty)
        {
            var previous=await Find(input.Id);
            if(previous==null || previous.Revision!=input.Revision) return null;
            if(previous.Contact!=contact) input.ContactConsent=false;
        }
        var id=input.Id;
        if(id==Guid.Empty)
        {
            id=Guid.NewGuid();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT dbo.GuestCards(TenantId,HotelId,Id,FullName,Contact,Preferences,ContactConsent,Revision)
                VALUES({t},{h},{id},{name},{contact},{preferences},{input.ContactConsent},1)
                """);
            await Audit(id,"Create");
        }
        else
        {
            if(await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE dbo.GuestCards SET FullName={name},Contact={contact},Preferences={preferences},
                    ContactConsent={input.ContactConsent},Revision=Revision+1
                WHERE TenantId={t} AND HotelId={h} AND Id={id} AND Revision={input.Revision} AND MergedInto IS NULL
                """)!=1) return null;
            await Audit(id,"Correct");
        }
        await tx.CommitAsync();
        return id;
    }
    public async Task<bool> Register(Guid id,int revision,int stay,int slot,bool remove=false)
    {
        var (t,h)=DeskPolicy.Scope(db);
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        if(slot<1 || !await db.Reservations.AnyAsync(x=>x.Id==stay && x.validity==1 &&
            (x.status==ReservationLifecycle.Booked || x.status==ReservationLifecycle.CheckedIn) && x.GuestCount>=slot)
            || (await Find(id))?.Revision!=revision) return false;
        if(remove)
        {
            if(!db.CanManageProperty || await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE dbo.GuestRegistration WHERE TenantId={t} AND HotelId={h} AND ReservationId={stay}
                    AND Slot={slot} AND GuestId={id}
                """)!=1) return false;
        }
        else
        {
            if(await Registrations().AnyAsync(x=>x.ReservationId==stay && (x.Slot==slot || x.GuestId==id))) return false;
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT dbo.GuestRegistration(TenantId,HotelId,ReservationId,Slot,GuestId)
                VALUES({t},{h},{stay},{slot},{id})
                """);
        }
        await Audit(id,remove?"Unlink":"Register",stay,slot);
        await tx.CommitAsync();
        return true;
    }
    public async Task<bool> Merge(Guid source,int version,Guid target,int targetVersion)
    {
        var (t,h)=DeskPolicy.Scope(db);
        if(!db.CanManageProperty || source==target) return false;
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var a=await Find(source);
        var b=await Find(target);
        if(a==null || b==null || a.Revision!=version || b.Revision!=targetVersion ||
            !(a.FullName.Equals(b.FullName,StringComparison.OrdinalIgnoreCase) ||
            a.Contact.Length>0 && a.Contact.Equals(b.Contact,StringComparison.OrdinalIgnoreCase))) return false;
        var same=Registrations().Where(x=>x.GuestId==source).Select(x=>x.ReservationId);
        if(await Registrations().AnyAsync(x=>x.GuestId==target && same.Contains(x.ReservationId))) return false;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE dbo.GuestRegistration SET GuestId={target} WHERE TenantId={t} AND HotelId={h} AND GuestId={source};
            UPDATE dbo.GuestCards SET MergedInto={target},Revision=Revision+1,ContactConsent=0
                WHERE TenantId={t} AND HotelId={h} AND Id={source};
            UPDATE dbo.GuestCards SET Revision=Revision+1,ContactConsent=0
                WHERE TenantId={t} AND HotelId={h} AND Id={target};
            """);
        await Audit(source,"Merge",target:target);
        await Audit(target,"ReceiveMerge",target:source);
        await tx.CommitAsync();
        return true;
    }
}
