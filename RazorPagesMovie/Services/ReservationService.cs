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
