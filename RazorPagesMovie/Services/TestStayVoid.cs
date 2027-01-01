using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using System.Security.Cryptography;
using System.Text.Json;

namespace RazorPagesMovie.Services;

public static class TestStayVoid
{
    // Distinct from cancellation, which permits rebooking and moving deposits.
    public const int Voided = 3;
    public static bool Owner(RazorPagesMovieContext db) =>
        db.RequiresPropertyScope && db.ActiveHotelId.HasValue && db.ActiveTenantId.HasValue &&
        db.Rights?.Owner == true && db.Staff != null && !string.IsNullOrWhiteSpace(db.Actor);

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

    public static string Review(RazorPagesMovieContext db, Reservations stay, Bill charge, FinancialDesk desk) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new {
            db.ActiveTenantId, db.ActiveHotelId, db.Actor, stay, charge, desk.Receipts
        })));

    public static async Task<bool> Apply(RazorPagesMovieContext db, int id, string? review,
        string? reason, string? confirmation, bool acknowledged)
    {
        reason = reason?.Trim();
        if (!Owner(db) || !acknowledged || confirmation != $"VOID TEST #{id}" ||
            reason is not { Length: >= 5 and <= 250 } || string.IsNullOrEmpty(review)) return false;

        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var desk = new FinancialDesk(db);
        await desk.LockForTestVoid(id);
        var staff = db.Staff!;
        if (!await staff.Member(db.Actor) || !await staff.Owner(db.Actor)) return false;
        var stay = await db.Reservations.SingleOrDefaultAsync(x => x.Id == id);
        if (stay == null) return false;
        var lines = await db.BillingTransactions.Where(x => x.InvoiceNo == id).ToListAsync();
        var charge = Charge(stay, lines, desk);
        if (charge == null || review != Review(db, stay, charge, desk)) return false;

        foreach (var room in await db.RoomReservationcs.Where(x => x.ResevationId == id && x.Status == 1).ToListAsync())
            room.Status = 2;
        charge.tranStatus = 2;
        stay.validity = Voided;
        await db.SaveChangesAsync();
        await staff.Audit("Test reservation voided",
            $"Stay #{id} · charge #{charge.Id} · {stay.SelectedCurrency} {charge.ItemPrice:0.00}", reason);
        await tx.CommitAsync();
        return true;
    }
}
