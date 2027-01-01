using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Text.Json;
using RazorPagesMovie.Services;

using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection; // To create service scope

public class ExchangeRateUpdater : IHostedService, IDisposable
{
    private Timer? _timerUSDToLKR;
    private Timer? _timerLKRToUSD;
    private readonly ILogger<ExchangeRateUpdater> _logger;
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private readonly IHostEnvironment _hostEnvironment;
    private readonly string _apiKey;

    public ExchangeRateUpdater(ILogger<ExchangeRateUpdater> logger, IServiceScopeFactory serviceScopeFactory, IHostEnvironment hostEnvironment, IConfiguration configuration)
    {
        _logger = logger;
        _serviceScopeFactory = serviceScopeFactory;
        _hostEnvironment = hostEnvironment;
        _apiKey = configuration["ExchangeRates:ApiKey"]!;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (_hostEnvironment.IsProduction())
        {
            // Execute both updates immediately on startup
            UpdateExchangeRate(null);
            UpdateExchangeRateLKRUSD(null);
        }

        // Schedule the next runs for both methods
        ScheduleNextRunForUSDToLKR();
        ScheduleNextRunForLKRToUSD();

        return Task.CompletedTask;
    }

    // Schedule USD to LKR updates
    private void ScheduleNextRunForUSDToLKR()
    {
        var nextRunTime = GetNextRunTime();
        var delay = nextRunTime - DateTime.UtcNow;

        if (delay < TimeSpan.Zero)
        {
            nextRunTime = nextRunTime.AddDays(1);
            delay = nextRunTime - DateTime.UtcNow;
        }

        _timerUSDToLKR = new Timer(UpdateExchangeRate, null, delay, Timeout.InfiniteTimeSpan);
    }

    // Schedule LKR to USD updates
    private void ScheduleNextRunForLKRToUSD()
    {
        var nextRunTime = GetNextRunTime();
        var delay = nextRunTime - DateTime.UtcNow;

        if (delay < TimeSpan.Zero)
        {
            nextRunTime = nextRunTime.AddDays(1);
            delay = nextRunTime - DateTime.UtcNow;
        }

        _timerLKRToUSD = new Timer(UpdateExchangeRateLKRUSD, null, delay, Timeout.InfiniteTimeSpan);
    }

    private DateTime GetNextRunTime()
    {
        var sriLankaTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Sri Lanka Standard Time");
        var now = DateTime.UtcNow;
        var slTime = TimeZoneInfo.ConvertTimeFromUtc(now, sriLankaTimeZone);
        var nextRun = new DateTime(slTime.Year, slTime.Month, slTime.Day, 9, 0, 0, DateTimeKind.Unspecified);

        if (slTime >= nextRun)
        {
            nextRun = nextRun.AddDays(1);
        }

        return TimeZoneInfo.ConvertTimeToUtc(nextRun, sriLankaTimeZone);
    }

    private async void UpdateExchangeRate(object? state)
    {
        using var client = new HttpClient();
        string url = $"https://v6.exchangerate-api.com/v6/{_apiKey}/latest/USD";

        try
        {
            var response = await client.GetStringAsync(url);
            using var data = JsonDocument.Parse(response);
            var lkrRate = data.RootElement.GetProperty("conversion_rates").GetProperty("LKR").GetDecimal();

            await ApplyAsync("USD", lkrRate);
            _logger.LogInformation($"Fetched USD to LKR exchange rate: {lkrRate} at {DateTime.UtcNow}");
        }
        catch (Exception)
        {
            _logger.LogError("Could not refresh USD exchange rates.");
        }
        finally
        {
            ScheduleNextRunForUSDToLKR();
        }
    }

    private async void UpdateExchangeRateLKRUSD(object? state)
    {
        using var client = new HttpClient();
        string url = $"https://v6.exchangerate-api.com/v6/{_apiKey}/latest/LKR";

        try
        {
            var response = await client.GetStringAsync(url);
            using var data = JsonDocument.Parse(response);
         //   var usdRate = (decimal)data.conversion_rates.USD;
            decimal usdRate = data.RootElement.GetProperty("conversion_rates").GetProperty("USD").GetDecimal();

            await ApplyAsync("LKR", usdRate);
            _logger.LogInformation($"Fetched LKR to USD exchange rate: {usdRate} at {DateTime.UtcNow}");
        }
        catch (Exception)
        {
            _logger.LogError("Could not refresh LKR exchange rates.");
        }
        finally
        {
            ScheduleNextRunForLKRToUSD();
        }
    }

    private async Task ApplyAsync(string currency, decimal rate)
    {
        await using var scope = _serviceScopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<PropertyRateJob>().ApplyAsync(currency, rate);
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _timerUSDToLKR?.Change(Timeout.Infinite, 0);
        _timerLKRToUSD?.Change(Timeout.Infinite, 0);
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        _timerUSDToLKR?.Dispose();
        _timerLKRToUSD?.Dispose();
    }
}
