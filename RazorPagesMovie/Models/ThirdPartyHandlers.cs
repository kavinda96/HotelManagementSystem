using System.ComponentModel.DataAnnotations;

namespace RazorPagesMovie.Models
{
    public class ThirdPartyHandlers
    {
        public int Id { get; set; }

        [Display(Name = "Name")]
        [Required]
        [StringLength(100)]
        public string CompanyName { get; set; } = null!;


        [StringLength(200)]
        public string Address { get; set; } = null!;
     

        [Display(Name = "Contact No.")]
        [Required]
        [Phone]
        public string ContactNo { get; set; } = null!;


        [Display(Name = "Email")]
        [Required]
        [EmailAddress]
        public string Email { get; set; } = null!;


    }
}
