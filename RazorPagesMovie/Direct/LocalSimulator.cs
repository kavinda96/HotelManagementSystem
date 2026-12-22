namespace RazorPagesMovie.Services;

internal static class LocalSimulator
{
    internal static bool Allowed(HttpContext context)
    {
        var config=context.RequestServices.GetRequiredService<IConfiguration>();
        var ip=context.Connection.RemoteIpAddress;
        return context.RequestServices.GetRequiredService<IHostEnvironment>().IsDevelopment()
            && config.GetValue<bool>("Direct:Simulator") && !config.GetValue<bool>("EmailSettings:Enabled")
            && !config.GetValue<bool>("Direct:Dispatcher")
            && (context.Request.Host.Host is "localhost" or "127.0.0.1" or "[::1]")
            && ip!=null && System.Net.IPAddress.IsLoopback(ip)
            && !context.Request.Headers.ContainsKey("Forwarded") && !context.Request.Headers.ContainsKey("X-Forwarded-For");
    }
}