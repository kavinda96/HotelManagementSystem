using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Models;


namespace RazorPagesMovie.Pages.UserManagement
{
    [Authorize(Roles = "Admin")] // Restrict access to admins
    public class IndexModel : PageModel
    {
        private readonly UserManager<ApplicationUser> _userManager;

        public IndexModel(UserManager<ApplicationUser> userManager)
        {
            _userManager = userManager;
        }

        public IList<ApplicationUser> Users { get; set; } = [];

        public async Task OnGetAsync()
        {
            Users = await _userManager.Users.ToListAsync(); // Fetch all users
        }

        public async Task<IActionResult> OnPostDeleteAsync(string id)
        {
            var user = await _userManager.FindByIdAsync(id);
            if (user == null)
                return NotFound();
            if (await _userManager.IsInRoleAsync(user, "Admin"))
                return BadRequest("Administrator accounts cannot be deleted here.");

            var result = await _userManager.DeleteAsync(user);
            if (!result.Succeeded)
                return BadRequest("The account could not be deleted.");
            return RedirectToPage();
        }
    }
}
