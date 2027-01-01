using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using System.Text.Json;

namespace RazorPagesMovie.Services;

// Read-only projection. Each destination rechecks its own permissions and revision.
public sealed class StayDrawer(ReservationViewModel stay)
{
    public ReservationViewModel Stay => stay;
    public long Revision { get; private set; }
    public string Source { get; private set; } = "";
    public bool Partner { get; private set; }
    public bool Confidential { get; private set; }
    public bool Billing { get; private set; }
    public bool Edit { get; private set; }
    public bool Move { get; private set; }
    public bool Cancel { get; private set; }
    public bool Released => stay.Validity == 2;
    public bool NoShow { get; private set; }
    public bool Pending { get; private set; }
    public bool Missed { get; private set; }
    public bool Amend { get; private set; }
    public DateTime Earliest { get; private set; }
    public StaySnapshot? Split { get; private set; }
    public string[] Meals { get; private set; } = [];
    public PaymentStatement? Payments { get; private set; }
    public bool Reschedule { get; private set; }
    public bool Recovery { get; private set; }
    public decimal? Balance { get; private set; }
    public (string Label,string Fragment)? Primary { get; private set; }

    public static async Task<StayDrawer> Load(RazorPagesMovieContext db, ReservationViewModel item)
    {
        var card = new StayDrawer(item);
        var channel = (await DepartureSource.Load(db, [item.Id])).GetValueOrDefault(item.Id);
        card.Source = channel?.Label ?? (item.IsThirdPartyBooking ? item.ThirdPartyHandlerName ?? "Partner" : "Direct");
        card.Partner = item.IsThirdPartyBooking || channel?.Partner == true;
        card.NoShow = card.Released && await db.Revisions.AnyAsync(x => x.ReservationId == item.Id && x.Action == "NoShow");
        var latest = await db.Revisions.AsNoTracking().Where(x => x.ReservationId == item.Id)
            .OrderByDescending(x => x.Id).FirstOrDefaultAsync();
        card.Revision = latest?.Id ?? 0;
        StaySnapshot? snapshot = null;
        if (latest != null)
        {
            try { snapshot = JsonSerializer.Deserialize<StaySnapshot>(latest.Snapshot); }
            catch (JsonException) { /* Older records may have no usable revision. */ }
        }
        card.Confidential = (card.Partner || snapshot?.Nights?.Any(n => n.Payer == "Partner") == true)
            && !(db.Rights?.Has("price.contract") ?? db.CanManageProperty);
        card.Meals = snapshot?.Nights?.Select(n => n.Plan?.Meals).OfType<string>()
            .Where(m => !string.IsNullOrWhiteSpace(m)).Distinct().ToArray() ?? [];
        var split = await db.Revisions.AnyAsync(x => x.ReservationId == item.Id && x.Action == "SplitCreate");
        var today = ReservationBookingGuard.HotelToday(db);
        var first = item.CheckInDate.Date;
        if (split && snapshot?.Nights is { Count: > 0 } nights)
        {
            card.Split = snapshot;
            first = nights.GroupBy(n => n.RoomId).Max(g => g.Min(n => n.Date));
        }
        card.Earliest = first.AddDays(1) > today ? first.AddDays(1) : today;
        bool Has(string key) => db.Rights?.Has(key) != false;
        var active = !card.Released && (item.Status == 0 || item.Status == 1 && db.CanManageProperty);
        var change = active && !item.Linked && !split && db.CanVisit("/Reserve/Edit");
        card.Reschedule = change && item.Status == 0 && Has("edit") && item.CheckInDate < today;
        card.Edit = change && item.Status == 0 && Has("edit") &&
            snapshot?.Nights?.Any(n => n.Split || n.Plan != null || n.Allocation != null || n.Payer != null) != true;
        card.Move = change && Has("move") && card.Revision > 0 &&
            (item.Status == 0 || item.ExpectedCheckOutDate > today);
        card.Amend = active && !item.Linked && (db.Rights?.ForPage("/Reserve/Amend").HasFlag(StaffAccess.Manager) ?? db.CanManageProperty) && db.CanVisit("/Reserve/Amend")
            && snapshot?.Nights is { Count: > 0 } && (!card.Partner || Has("price.contract"));
        card.Cancel = !card.Released && item.Status == 0 && db.CanVisit("/Reserve/Delete");
        card.Pending = card.Cancel && db.Staff?.State.Releases.ContainsKey(item.Id) == true;
        card.Missed = card.Cancel && item.CheckInDate < today && !card.Pending;
        card.Billing = db.CanVisit("/Billing/Index") && StaffPolicy.Billing(db.Rights?.ForPage("/Billing/Index") ?? db.Access,"OnGetAsync");
        if (!card.Billing) return card;
        card.Primary = card.Released ? ("History","history") : item.Status switch {
            0 when Has("checkin") => ("Check in","checkinBtn"),
            1 when Has("checkout") => ("Check out","checkOutBtn"),
            2 when Has("finalize") => ("Finalize bill","finalizeBillBtn"),
            3 => ("View invoice","invoice"),
            _ => null
        };
        // Never elevate the reservations handler to a finance role to render a shortcut.
        if (card.Confidential || !StaffPolicy.Allows(db.Access, "/Finance")) return card;
        var row = await db.Reservations.AsNoTracking().SingleAsync(x => x.Id == item.Id);
        var desk = new FinancialDesk(db);
        await desk.LoadPayments(item.Id);
        var charges = item.Status == 3 ? row.TotalFinalAmount : await db.BillingTransactions
            .Where(b => b.InvoiceNo == item.Id && b.tranStatus == 1).SumAsync(b => b.ItemPrice * b.ItemQty) ?? 0m;
        var payments = new PaymentStatement(desk, row, charges);
        card.Payments = payments;
        card.Recovery = TestStayVoid.Owner(db) && TestStayVoid.CanRemove(row);
        card.Balance = card.Released ? -payments.Received : item.Status is 2 or 3 ? payments.Due :
            DepartureTerms.GuestEstimate(snapshot, row.IsThirdPartyBooking ? null : item.BookingValue) + charges - payments.Received;
        return card;
    }
}
