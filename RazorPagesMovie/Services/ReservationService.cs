using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using System.Linq;

namespace RazorPagesMovie.Services
{
    public class ReservationService
    {

        private readonly RazorPagesMovieContext _dbContext;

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


        public async Task<(List<Room> Rooms, List<LinkedOffer> Offers)> Preview(DateTime start, DateTime end)
        {
            var rooms = await GetAvailableRooms(start, end);
            var book = new StayBook(_dbContext);
            foreach (var batch in rooms.Chunk(100))
            {
                var usd = StayBook.Totals(await book.Quote(0, batch.ToDictionary(r => r.Id, r => r.PriceUSD), start, end, "USD"));
                var lkr = StayBook.Totals(await book.Quote(0, batch.ToDictionary(r => r.Id, r => r.Price), start, end, "LKR"));
                foreach (var room in batch)
                {
                    room.PriceUSD = usd[room.Id];
                    room.Price = lkr[room.Id];
                }
            }
            return (rooms, await new LinkedInventory(_dbContext).Offers(start, end, rooms));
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
