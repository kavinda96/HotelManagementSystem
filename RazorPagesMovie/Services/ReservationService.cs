using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using System.Linq;

namespace RazorPagesMovie.Services
{
    public class ReservationService
    {

        private readonly RazorPagesMovieContext _dbContext;

        public PlanPricing Plans => new(_dbContext);

        public ReservationService(RazorPagesMovieContext dbContext)
        {
            _dbContext = dbContext;
        }



       




        public List<Reservations> GetAllReservations()
        {
            return _dbContext.Reservations.ToList();
        }

        public Reservations GetReservationById(int reservationId)
        {
            return _dbContext.Reservations.FirstOrDefault(r => r.Id == reservationId);
        }

        public Room GetRoomDeatailById(int roomId)
        {
            return _dbContext.Room.FirstOrDefault(r => r.Id == roomId);
        }


        public async Task<(List<Room> Rooms, List<LinkedOffer> Offers)> Preview(DateTime start, DateTime end, PlanQuote? plan = null, Dictionary<string,string>? stamps = null,bool manual=false)
        {
            var rooms = await GetAvailableRooms(start, end);
            var tariffs = await new TypePricing(_dbContext).Current();
            var unrated=manual && plan==null && await new SourcePricing(_dbContext).ManualTax()!=null
                ? rooms.Where(r=>!string.IsNullOrEmpty(r.RoomType) && !tariffs.ContainsKey(r.RoomType)).ToArray():[];
            if (rooms.RemoveAll(r => !tariffs.ContainsKey(r.RoomType ?? "")) > 0 && stamps != null)
                stamps["unconfigured"] = "true";
            if (plan != null) rooms.RemoveAll(r => !plan.Eligible.Contains(r.Id));
            foreach (var room in rooms)
                if (stamps != null) stamps[$"version-{room.Id}"] = tariffs[room.RoomType!].Id.ToString("N");
            var book = new StayBook(_dbContext);
            foreach (var batch in rooms.Chunk(100))
            {
                var usd = await Totals("USD");
                var lkr = await Totals("LKR");
                async Task<Dictionary<int,decimal>> Totals(string currency)
                {
                    var nights = await book.Quote(0, batch.Select(r => r.Id).ToList(), start, end, currency);
                    if (plan != null)
                    {
                        nights = plan.Apply(nights, currency);
                        foreach (var group in nights.GroupBy(n => n.RoomId))
                            stamps![$"stamp-{currency}-{group.Key}"] = PlanQuote.Stamp(group);
                    }
                    return StayBook.Totals(nights);
                }
                foreach (var room in batch)
                {
                    room.QuotedUsd = usd[room.Id];
                    room.QuotedLkr = lkr[room.Id];
                }
            }
            if (plan != null) return (rooms, []);
            var offers = await new LinkedInventory(_dbContext).Offers(start, end, rooms, tariffs);
            if (offers.Count > 0 && stamps != null)
            {
                var ids = offers.SelectMany(o => o.Rooms).Distinct().ToList();
                var map = await _dbContext.Room.Where(r => ids.Contains(r.Id)).ToDictionaryAsync(r => r.Id,r => r.RoomType);
                foreach (var offer in offers)
                    stamps[$"version-{offer.Product.Id}"] = string.Join(",",offer.Rooms.Order()
                        .Select(id => tariffs[map[id]!].Id.ToString("N")).Distinct());
            }
            foreach(var r in unrated){
                if(stamps!=null) stamps[$"version-{r.Id}"]="historical";
                r.QuotedUsd=r.QuotedLkr=0;
                rooms.Add(r);
            }
            return (rooms, offers);
        }

        public Task<List<Room>> GetAvailableRooms(DateTime checkInDate, DateTime checkOutDate) =>
            GetAvailableRoomsEdit(checkInDate, checkOutDate, null);

        public Task<List<Room>> GetAvailableRoomsEdit(DateTime checkInDate, DateTime checkOutDate, int? resId)
        {
            var held = new RoomHolds(_dbContext).Active(checkInDate, checkOutDate);
            var occupied = ReservationBookingGuard.OverlappingRooms(_dbContext, checkInDate, checkOutDate, resId);
            return AccommodationCatalogue.Sellable(_dbContext, checkInDate, checkOutDate).AsNoTracking()
                .Where(room => room.IsAvailable == 1 && !held.Any(h => h.RoomId == room.Id) && !occupied.Any(stay => stay.RoomId == room.Id))
                .ToListAsync();
        }
    }
}
