using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;

namespace RazorPagesMovie.Pages.Rooms
{
    [Authorize]
    public class IndexModel : PageModel
    {
        private readonly RazorPagesMovie.Data.RazorPagesMovieContext _context;
        public Dictionary<string,string> Types { get; private set; } = [];
        public List<SelectListItem> RoomTypeNames { get; set; }

        public IndexModel(RazorPagesMovie.Data.RazorPagesMovieContext context)
        {
            _context = context;
           
        }

        public IList<Room> Room { get;set; } = default!;
        public IList<Room> VacantRooms { get; set; } = default!;

        [BindProperty(SupportsGet = true)]
        public string? SearchString { get; set; }

        public SelectList? RoomTypes { get; set; }

        [BindProperty(SupportsGet = true)]
        public string? RoomType { get; set; }

      

        public async Task OnGetAsync()
        {
            Types = await RazorPagesMovie.Models.RoomTypeNames.Load(_context);
            RoomTypeNames = Types
                .Select(t => new SelectListItem(t.Value, t.Key)).ToList();
            IQueryable<string> roomTypeQry = from m in _context.Room
                                            orderby m.RoomType
                                            select m.RoomType;



            var rooms = from m in _context.Room
                         select m;
            if (!string.IsNullOrEmpty(SearchString))
            {
                rooms = rooms.Where(s => s.RoomNo.Contains(SearchString));
            }

            if (!string.IsNullOrEmpty(RoomType))
            {
                rooms = rooms.Where(x => x.RoomType == this.RoomType);
            }



            VacantRooms = await _context.Room
            .Where(r => r.IsAvailable ==1)
            .ToListAsync();

            RoomTypes = new SelectList(await roomTypeQry.Distinct().ToListAsync());
            Room = await rooms.OrderBy(r => r.RoomType).ThenBy(r => r.RoomNo).ToListAsync();
        }
    }
}
