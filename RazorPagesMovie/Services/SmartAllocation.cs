using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;

namespace RazorPagesMovie.Services;

public record RoomWindow(int Id, string Number, Guid Type, string Category, string Layout,
    string Amenities, DateTime From, DateTime Until);
public record RoomRoute(RoomWindow First, RoomWindow? Second, DateTime Move);

public static class SmartAllocation
{
    public static bool Enabled(RazorPagesMovieContext db) =>
        db.RequiresPropertyScope && db.Staff?.State.SmartRooms is "same" or "mixed" &&
        db.CanVisit("/Availability/Index") && db.CanVisit("/Reserve/Create");

    // Every interval is half open. Only a free prefix and a free suffix are needed for one transfer.
    public static RoomWindow? FreeEdge(RoomWindow room, DateTime start, DateTime end,
        IEnumerable<(DateTime From, DateTime Until)> blocks, bool prefix)
    {
        var from = room.From > start ? room.From : start;
        var until = room.Until < end ? room.Until : end;
        if (prefix ? from != start : until != end) return null;
        foreach (var block in blocks)
        {
            if (block.Until <= start || block.From >= end) continue;
            if (prefix && block.From < until) until = block.From;
            if (!prefix && block.Until > from) from = block.Until;
        }
        return from < until ? room with { From = from, Until = until } : null;
    }

    public static List<RoomRoute> Rank(List<RoomWindow> first, List<RoomWindow> last,
        DateTime start, DateTime end, bool mixed, int minimum, DateTime? move)
    {
        var results = new List<RoomRoute>();
        foreach (var a in first.Where(x => x.From == start))
        {
            if (a.Until == end) results.Add(new(a,null,end));
            foreach (var b in last.Where(x => x.Until == end))
            {
                if (a.Id == b.Id || (!mixed && a.Type != b.Type)) continue;
                var limit = end.AddDays(-minimum);
                var change = move ?? (a.Until < limit ? a.Until : limit);
                if (change < b.From || change > a.Until || (change-start).Days < minimum || (end-change).Days < minimum) continue;
                results.Add(new(a,b,change));
            }
        }
        return results.OrderBy(r => r.Second == null ? 0 : r.Second.Type == r.First.Type ? 1 : 2)
            .ThenByDescending(r => r.Move).ThenBy(r => r.First.Number).ThenBy(r => r.Second?.Number)
            .GroupBy(r => r.Second == null).SelectMany(g => g.Take(10)).ToList();
    }

    public static async Task<List<RoomRoute>> Find(RazorPagesMovieContext db, DateTime start,
        DateTime end, int adults, int minimum, DateTime? move, string layout, string amenity, Guid? category = null)
    {
        if (!Enabled(db)) throw new UnauthorizedAccessException();
        var rules = await new DeskPolicy(db).Read();
        var party = new DeskRequest(start,end,adults,[],0,"USD",[]).Party();
        var names = await RoomTypeNames.Load(db);
        var units = await (from u in db.AccommodationUnits.AsNoTracking()
            join t in db.AccommodationTypes on u.TypeId equals t.Id
            join r in db.Room on u.RoomId equals r.Id
            where !u.Retired && !t.Retired && r.IsAvailable == 1 && r.RoomType == t.LegacyKey
            select new {u,t}).ToListAsync();
        var occupied = await ReservationBookingGuard.OverlappingRooms(db,start,end)
            .Select(x=>new {x.RoomId,From=x.CheckInDate,Until=x.CheckOutDate}).ToListAsync();
        occupied.AddRange(await new RoomHolds(db).Active(start,end)
            .Select(x=>new {x.RoomId,From=x.Start,Until=x.End}).ToListAsync());
        occupied.AddRange(await db.InventoryBlocks.Where(x=>x.ReleasedUtc==null && x.Start<end && x.End>start)
            .Select(x=>new {x.RoomId,From=x.Start,Until=x.End}).ToListAsync());
        var blocked = occupied.ToLookup(x=>x.RoomId,x=>(x.From.Date,x.Until.Date));
        List<RoomWindow> first=[], last=[];
        foreach (var x in units)
        {
            var u=x.u;
            var t=x.t;
            if (category.HasValue && t.Id!=category) continue;
            if (db.Rights?.Profile.Rooms is {} allowed && !allowed.Contains(u.RoomId)) continue;
            var policy=rules.GetValueOrDefault(t.Id) ?? OccupancyRules.Default(t);
            try {
                if (policy.Check(party,0,0,u.Adults??t.Adults,u.Children??t.Children)!=null) continue;
            } catch (PricingUnavailable) { continue; }
            var room=new RoomWindow(u.RoomId,u.Number,t.Id,RoomTypeNames.Display(names,t.LegacyKey),
                u.Layout??t.Layout,u.Amenities??t.Amenities,t.ActiveFrom??start,t.ActiveUntil??end);
            if (!room.Layout.Contains(layout,StringComparison.OrdinalIgnoreCase) ||
                !room.Amenities.Split([',',';','\n'],StringSplitOptions.TrimEntries).Contains(amenity,StringComparer.OrdinalIgnoreCase) && amenity.Length>0) continue;
            if (FreeEdge(room,start,end,blocked[u.RoomId],true) is {} a) first.Add(a);
            if (FreeEdge(room,start,end,blocked[u.RoomId],false) is {} b) last.Add(b);
        }
        return Rank(first,last,start,end,db.Staff!.State.SmartRooms=="mixed",minimum,move);
    }
}
