// Presentation-only inputs for the original Shared/_RoomPlan template.
public sealed class EnglishLabels
{
    public string Language => "en-GB";
    public string this[string key] => key;
}

public record CaptureChannel(bool Partner, string Label);
public record SampleUnit(int Id, string Category)
{
    public string RoomNo => Id.ToString();
    public int IsAvailable => 1;
}
public record SampleStay(int ReservationId, int RoomId, string Guest, DateTime CheckInDate, DateTime CheckOutDate, int State)
{
    public bool IsThirdPartyBooking => false;
    public bool Split => false;
    public bool Provisional => false;
    public DateTime Arrival => CheckInDate;
    public DateTime Departure => CheckOutDate;
}
public record SampleInterval(int RoomId, DateTime Start, DateTime End)
{
    public Guid Token => Guid.Empty;
    public DateTime ExpiresUtc => Start.AddDays(-1);
}
public sealed class CapturePlan(bool overview)
{
    public bool Overview => overview;
    public DateTime Today => new(2027, 2, 2);
    public DateTime StartDate => Today;
    public DateTime EndDate => Today.AddDays(6);
    public List<DateTime> DateRange => Enumerable.Range(0,7).Select(i=>Today.AddDays(i)).ToList();
    public CapturePlan Property => this;
    public string HotelTimeZoneId => "Asia/Colombo";
    public bool RequiresPropertyScope => false;
    public bool CanManageProperty => false;
    public CapturePlan? Rights => null;
    public bool Has(string name) => false;
    public List<SampleUnit> Rooms => [
        new(101,"Deluxe Double"), new(102,"Deluxe Double"), new(103,"Deluxe Double"),
        new(104,"Deluxe Double"), new(105,"Deluxe Double"), new(106,"Deluxe Double"),
        new(201,"Garden Suite"), new(202,"Garden Suite"), new(203,"Garden Suite"),
        new(204,"Garden Suite"), new(301,"Ocean View"), new(302,"Ocean View")
    ];
    public List<SampleStay> ReservationLookup => [
        new(1,101,"Amelia Clarke",Today,Today.AddDays(3),0),
        new(2,101,"Tara Silva",Today.AddDays(4),Today.AddDays(7),0),
        new(3,102,"Oliver Chen",Today.AddDays(-1),Today.AddDays(2),1),
        new(4,102,"James Lee",Today.AddDays(3),Today.AddDays(6),0),
        new(5,103,"Maya Perera",Today.AddDays(2),Today.AddDays(5),0),
        new(6,104,"Alex Martin",Today.AddDays(-2),Today.AddDays(1),1),
        new(7,104,"Asha Fernando",Today.AddDays(1),Today.AddDays(4),0),
        new(8,105,"Sofia Evans",Today.AddDays(-1),Today.AddDays(3),1),
        new(9,106,"Leo Davis",Today,Today.AddDays(2),0),
        new(10,201,"Noah Scott",Today.AddDays(3),Today.AddDays(7),0),
        new(11,202,"Nila Dias",Today.AddDays(-3),Today.AddDays(2),1),
        new(12,204,"Sam Jay",Today.AddDays(1),Today.AddDays(3),0),
        new(13,301,"Emily Patel",Today.AddDays(-2),Today,1),
        new(14,302,"Liam Park",Today.AddDays(2),Today.AddDays(6),0)
    ];
    public List<SampleInterval> Holds => [new(106, Today.AddDays(4), Today.AddDays(7))];
    public List<SampleInterval> Blocks => [new(203, Today.AddDays(1), Today.AddDays(3))];
    public Dictionary<int,string> Products { get; } = [];
    public Dictionary<Guid,string> HeldProducts { get; } = [];
    public Dictionary<Guid,string> Groups { get; } = [];
    public HashSet<Guid> Tentative { get; } = [];
}
