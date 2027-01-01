using RazorPagesMovie.Data;
using RazorPagesMovie.Models;

namespace RazorPagesMovie.Services;

public class BillingTransactionService(RazorPagesMovieContext dbContext)
{
    public List<Bill> GetBillingTransactionsByReservationId(long? reservationId) =>
        dbContext.BillingTransactions
            .Where(t => t.InvoiceNo == reservationId && t.tranStatus != 2)
            .ToList();
}
