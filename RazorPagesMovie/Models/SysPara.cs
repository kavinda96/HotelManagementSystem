namespace RazorPagesMovie.Models
{
    public class SysPara
    {
        public int Id { get; set; }

        public string Key { get; set; } = null!;

        public string Value { get; set; } = null!;

        public DateTime createdDate { get; set; }= DateTime.Now;



    }
}
