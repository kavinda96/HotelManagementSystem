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
        var continuous = first.Where(a => a.From == start && a.Until == end)
            .OrderBy(a => a.Number).Take(10).Select(a => new RoomRoute(a,null,end));
        var destinations = last.Where(b => b.Until == end).ToArray();
        var best = new List<RoomRoute>(10);
        var limit = end.AddDays(-minimum);
        foreach (var a in first.Where(x => x.From == start))
        {
            var change = move ?? (a.Until < limit ? a.Until : limit);
            if (change > a.Until || (change-start).Days < minimum || (end-change).Days < minimum) continue;
            foreach (var b in destinations)
            {
                if (a.Id == b.Id || (!mixed && a.Type != b.Type) || change < b.From) continue;
                // Insert after ties to preserve the original stable LINQ ordering.
                var pos = best.Count;
                while (pos > 0 && Compare(a,b,change,best[pos-1]) < 0) pos--;
                if (pos == 10) continue;
                if (best.Count == 10) best.RemoveAt(9);
                best.Insert(pos,new RoomRoute(a,b,change));
            }
        }
        return continuous.Concat(best).ToList();

        static int Compare(RoomWindow a, RoomWindow b, DateTime change, RoomRoute other)
        {
            var rank = (a.Type != b.Type).CompareTo(other.First.Type != other.Second!.Type);
            if (rank == 0) rank = other.Move.CompareTo(change);
            if (rank == 0) rank = Comparer<string>.Default.Compare(a.Number, other.First.Number);
            return rank != 0 ? rank : Comparer<string>.Default.Compare(b.Number, other.Second.Number);
        }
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
            if (!policy.Fits(party,u.Adults??t.Adults,u.Children??t.Children)) continue;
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
