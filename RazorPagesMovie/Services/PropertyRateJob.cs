using System.Data;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;

namespace RazorPagesMovie.Services;

// The scheduler supplies rates. Only server configuration selects the target property.
public sealed class PropertyRateJob(RazorPagesMovieContext database, IConfiguration configuration)
{
    public async Task ApplyAsync(string currency, decimal rate, CancellationToken token = default)
    {
        if (currency is not ("USD" or "LKR") || rate <= 0 || (currency == "LKR" && rate >= 1))
            throw new ArgumentException("Invalid exchange rate.");

        var tenant = configuration["ExchangeRates:TenantId"];
        var hotel = configuration["ExchangeRates:HotelId"];
        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
        if (tenant == null && hotel == null)
        {
            // Legacy operation is safe only before the first property is created.
            if (database.RequiresPropertyScope || await database.Set<Hotel>().AnyAsync(token))
                throw new InvalidOperationException("An explicit exchange rate target is required.");
        }
        else
        {
            if (!Guid.TryParse(tenant, out var tenantId) || !Guid.TryParse(hotel, out var hotelId))
                throw new InvalidOperationException("Invalid exchange rate target.");
            await database.RequireRateTargetAsync(tenantId, hotelId, token);
        }

        database.ExchangeRate.Add(new ExchangeRate
        {
            CreatedDate = DateTime.UtcNow, ExchangeRateName = currency, ExchangeRateAmount = rate
        });
        if (currency == "USD")
        {
            foreach (var room in await database.Room.ToListAsync(token))
                room.Price = decimal.Round(room.PriceUSD * rate, 2, MidpointRounding.AwayFromZero);
        }
        else
        {
            foreach (var food in await database.Food.ToListAsync(token))
                food.PriceUSD = decimal.Round(food.Price * rate, 2, MidpointRounding.AwayFromZero);
        }
        await database.SaveChangesAsync(token);
        await transaction.CommitAsync(token);
    }
}
