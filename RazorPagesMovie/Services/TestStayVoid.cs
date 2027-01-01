using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using System.Security.Cryptography;
using System.Text.Json;

namespace RazorPagesMovie.Services;

public static partial class TestStayVoid
{
    // Distinct from cancellation, which permits rebooking and moving deposits.
    public const int Voided = 3;
    public static bool Owner(RazorPagesMovieContext db) =>
        db.RequiresPropertyScope && db.ActiveHotelId.HasValue && db.ActiveTenantId.HasValue &&
        db.Rights?.RecoveryEnabled == true && db.Staff?.State.TestRecovery == true && !string.IsNullOrWhiteSpace(db.Actor);

    public static bool CanRemove(Reservations stay) =>
        stay.validity is 1 or 2 && stay.status is >= 0 and <= 3 &&
        stay.CustomerName?.Trim().StartsWith("Test ", StringComparison.OrdinalIgnoreCase) == true;

    public static Bill? Charge(Reservations stay, IEnumerable<Bill> lines, FinancialDesk desk)
    {
        if (stay.validity != 1 || stay.status != ReservationLifecycle.CheckedOut ||
            stay.CustomerName?.Trim().StartsWith("Test ", StringComparison.OrdinalIgnoreCase) != true ||
            stay.IsThirdPartyBooking || stay.ThirdPartyHandlerId is > 0 || !string.IsNullOrWhiteSpace(stay.BookingReference) ||
            stay.MasterbillId is > 0 || stay.TotalFinalAmount != 0 || stay.DiscountRate != 0 ||
            stay.DiscountedPrice != 0 || string.IsNullOrWhiteSpace(stay.SelectedCurrency) ||
            desk.Rows.Any(r => r.StayId == stay.Id)) return null;

        var receipts = desk.Receipts;
        foreach (var row in receipts)
        {
            if (row.Currency != stay.SelectedCurrency || row.ChargeId != null) return null;
            if (row.Kind == "Deposit" && row.Amount > 0 && row.Original == null &&
                receipts.Where(x => x.Original == row.Id).Sum(x => x.Amount) == -row.Amount) continue;
            if (row.Kind == "RefundDeposit" && row.Amount < 0 &&
                receipts.Any(x => x.Kind == "Deposit" && x.Id == row.Original && x.Tender == row.Tender)) continue;
            return null;
        }
        var nights = (stay.ExpectedCheckOutDate.Date - stay.CheckInDate.Date).Days;
        var posted = lines.Where(b => b.tranStatus != 2 && !(b.Category == "3" && b.ItemPrice == null &&
            b.ItemQty == null && b.Description?.StartsWith("Check In : Date:", StringComparison.Ordinal) == true)).ToArray();
        return nights > 0 && posted is [{ Category: "3", tranStatus: 1, ItemPrice: > 0, ItemQty: 1 } charge] &&
            charge.InvoiceNo == stay.Id && charge.Description == $"Checkout:Charges for {nights} days stay" ? charge : null;
    }

    public static async Task<string> Review(RazorPagesMovieContext db, Reservations stay, IEnumerable<Bill> lines, FinancialDesk desk) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new {
            db.ActiveTenantId, db.ActiveHotelId, db.Actor, stay, desk.Receipts, Cycle = await Latest(db,stay.Id),
            Charges = lines.Where(x => x.tranStatus != 2).OrderBy(x => x.Id),
            Journal = desk.Rows.Where(x => x.StayId == stay.Id).OrderBy(x => x.Id)
        })));

    public static async Task<bool> Apply(RazorPagesMovieContext db, int id, string? review,
        string? reason, string? confirmation, bool acknowledged)
    {
        return await Change(db,id,review,reason,confirmation,acknowledged,null);
    }
}
