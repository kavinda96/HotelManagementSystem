using RazorPagesMovie;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using RazorPagesMovie.Data;
using Microsoft.Extensions.Logging;
using Microsoft.AspNetCore.Identity;
using RazorPagesMovie.Models;
using RazorPagesMovie.Services;

var builder = WebApplication.CreateBuilder(args);
var hosted=!builder.Environment.IsDevelopment();
if(!hosted && (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("WEBSITE_INSTANCE_ID"))
    || builder.Configuration.GetValue<bool>("Production:StaffEnabled")))
    throw new InvalidOperationException("Hosted staff cannot run with Development settings.");
var sql=hosted ? StaffProduction.Connection(builder.Configuration)
    : builder.Configuration.GetConnectionString("RazorPagesMovieContext")
        ?? throw new InvalidOperationException("Connection string 'RazorPagesMovieContext' not found.");
if(hosted)builder.Configuration["ConnectionStrings:RazorPagesMovieContext"]=sql;
var connection = new SqlConnectionStringBuilder(sql);
var blueSky = string.Equals(connection.InitialCatalog.Trim(), "HotelBlueSkyDev", StringComparison.OrdinalIgnoreCase);
var useScopedReservations = blueSky || builder.Configuration.GetValue<bool>("PropertyScope:ReservationsEnabled");
if (!hosted && useScopedReservations)
{
    if (!builder.Environment.IsDevelopment() ||
        !string.Equals(connection.DataSource, @"(localdb)\MSSQLLocalDB", StringComparison.OrdinalIgnoreCase) ||
        (!blueSky && !connection.InitialCatalog.StartsWith("HotelPhase05Tenancy_", StringComparison.Ordinal)) ||
        !string.IsNullOrEmpty(connection.AttachDBFilename) ||
        builder.Configuration.GetValue<bool>("DevelopmentSetup:Enabled"))
        throw new InvalidOperationException("Scoped reservations require an approved Development LocalDB target with setup disabled.");
}

// Blue Sky requires its own explicit opt-in and the scoped LocalDB guard above.
if (builder.Configuration.GetValue<bool>("Finance:BlueSkyLocal") && !blueSky)
    throw new InvalidOperationException("Blue Sky accounting requires HotelBlueSkyDev.");
// Generic opening remains restricted to the disposable rehearsal.
if (builder.Configuration.GetValue<bool>("Finance:AllowOpening") &&
    (!builder.Environment.IsDevelopment() || !useScopedReservations || blueSky ||
     !connection.InitialCatalog.StartsWith("HotelPhase05Tenancy_", StringComparison.Ordinal)))
    throw new InvalidOperationException("Finance opening is restricted to the isolated LocalDB rehearsal.");

// Add services to the container.
builder.Services.AddScoped<RazorPagesMovie.Data.WorkspaceText>();
builder.Services.AddRazorPages(options =>
{
    options.Conventions.AuthorizeFolder("/");
    options.Conventions.AllowAnonymousToPage("/Error");
    options.Conventions.AllowAnonymousToPage("/Join");
}).AddMvcOptions(o => { o.Filters.Add(new StaffAuthorization()); o.Filters.Add(new KeeperScreen()); });
builder.Services.Configure<SecurityStampValidatorOptions>(o =>
{
    o.ValidationInterval = TimeSpan.Zero;
    o.OnRefreshingPrincipal = StaffPrincipalFactory.Refresh;
});

// Add DbContext with SQL Server configuration
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<SecurityAudit>();
builder.Services.AddScoped<ActivityCommit>();
builder.Services.AddScoped<AccommodationCatalogue>();
builder.Services.AddDbContext<RazorPagesMovieContext>((services, options) =>
    options.AddInterceptors(services.GetRequiredService<SecurityAudit>(), services.GetRequiredService<ActivityCommit>()).UseSqlServer(sql));

// Register other services
builder.Services.AddSingleton<InvoiceNoGenerator>();
builder.Services.AddScoped<ReservationService>();
builder.Services.AddScoped<PropertyRateJob>();
var workers=!hosted || builder.Configuration.GetValue<bool>("Production:WorkersEnabled");
if (workers && useScopedReservations && builder.Configuration.GetValue("Finance:NightAudit", true))
    builder.Services.AddHostedService<NightAuditWorker>();
builder.Services.AddScoped<BillingTransactionService>();
builder.Services.AddSingleton<PaginationService>();
builder.Services.AddScoped<EmailService>();
builder.Services.AddSingleton<MailQueue>();
builder.Services.AddScoped<DirectDesk>();
if(!hosted && useScopedReservations) builder.Services.AddHostedService<DirectDispatcher>();
if(workers && useScopedReservations) builder.Services.AddHostedService<ExpenseWorker>();
if(workers && useScopedReservations && (builder.Configuration.GetValue<bool>("EmailSettings:Enabled") ||
    blueSky && builder.Configuration.GetValue<bool>("Direct:Simulator") &&
    builder.Configuration.GetValue<bool>("Direct:CustomerMail") && !builder.Configuration.GetValue<bool>("Direct:Dispatcher")))
    builder.Services.AddHostedService<MailWorker>();

builder.Services.AddScoped<IHotelInfoService, HotelInfoService>();




// Add the ExchangeRateUpdater background service
if (!useScopedReservations && !string.IsNullOrWhiteSpace(builder.Configuration["ExchangeRates:ApiKey"]) &&
    builder.Configuration.GetValue("ExchangeRates:Enabled", !builder.Environment.IsDevelopment()))
{
    builder.Services.AddHostedService<ExchangeRateUpdater>();
}

// Configure Identity with ApplicationUser and IdentityRole
builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
{
    options.SignIn.RequireConfirmedAccount = false;  // Disable email confirmation for demo or dev purposes
    options.Password.RequireDigit = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireUppercase = true;
    options.Password.RequireNonAlphanumeric = false;
    options.Password.RequiredLength = 12;
})
.AddEntityFrameworkStores<RazorPagesMovieContext>()
.AddClaimsPrincipalFactory<StaffPrincipalFactory>()
.AddDefaultTokenProviders();

var idleMinutes = builder.Configuration.GetValue("StaffSession:IdleMinutes", 60);
if (idleMinutes is < 1 or > 1440)
    throw new InvalidOperationException("StaffSession:IdleMinutes must be between 1 and 1440.");
var staffTimeout = TimeSpan.FromMinutes(idleMinutes);
builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Identity/Account/Login";           // Correct login path
    options.AccessDeniedPath = "/Identity/Account/AccessDenied"; // Custom access denied page (optional)
    options.ExpireTimeSpan = staffTimeout;
    options.SlidingExpiration = true; // Extend session on activity
    //options.LogoutPath = "Identity/Account/Logout"; // Set your logout path

});

// Enable session management
builder.Services.AddSession(options =>
{
    options.IdleTimeout = staffTimeout;
    options.Cookie.HttpOnly = true; // Make the session cookie HttpOnly
});

// Set up logging
builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Logging.AddDebug();

if(hosted)StaffProduction.Configure(builder);
var domains=hosted && builder.Configuration.GetValue<bool>("Production:StaffDomains");
if(domains) StaffDomains.Configure(builder);
var app = builder.Build();
if(hosted){
    try { await StaffProduction.Verify(app); }
    catch(Exception ex){
        app.Logger.LogCritical("Staff startup rejected ({Type}). Check SQL, schema and key storage.",ex.GetType().Name);
        throw new InvalidOperationException("Staff production preflight failed.");
    }
    StaffProduction.Use(app);
}

if (blueSky)
{
    await using var startup = app.Services.CreateAsyncScope();
    var database = startup.ServiceProvider.GetRequiredService<RazorPagesMovieContext>();
    if (!await database.Set<Hotel>().AnyAsync(h => h.Code == "blue-sky" && h.TimeZoneId == "Asia/Colombo") ||
        (await database.Database.GetPendingMigrationsAsync()).Any())
        throw new InvalidOperationException("The Hotel Blue Sky migration is incomplete.");
}

if (app.Configuration.GetValue<bool>("DevelopmentSetup:Enabled"))
{
    if (!app.Environment.IsDevelopment())
        throw new InvalidOperationException("Development setup requires the Development environment.");

    await DevelopmentSetup.RunAsync(app.Services, app.Configuration);
    return;
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    if(!domains || app.Configuration.GetValue<bool>("Production:DomainsHsts")) app.UseHsts();
    else app.UseWhen(c=>string.Equals(c.Request.Host.Host,app.Configuration["AllowedHosts"],StringComparison.OrdinalIgnoreCase),b=>b.UseHsts());
    if(domains) app.UseMiddleware<StaffDomains>();
}

app.UseExceptionHandler(errors => errors.Run(http => KeeperScreen.Write(http, 500)));
app.UseStatusCodePages(context => KeeperScreen.Write(context.HttpContext, context.HttpContext.Response.StatusCode));
app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();
if(hosted)app.UseRateLimiter();

app.UseSession(); // Enable session management
app.UseAuthentication();
if(domains) app.Use(async (HttpContext http,RequestDelegate next)=>{
    if(http.User.Identity?.IsAuthenticated==true &&
       !await http.RequestServices.GetRequiredService<RazorPagesMovieContext>()
           .AllowsStaffUser(http.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value,http.RequestAborted)){
        http.Response.StatusCode=403;
        return;
    }
    await next(http);
});
app.Use(async (HttpContext http, RequestDelegate next) =>
{
    if (http.GetRouteValue("page") == null) await next(http);
    else await http.RequestServices.GetRequiredService<SecurityAudit>().Track(http,
        http.RequestServices.GetRequiredService<RazorPagesMovieContext>(), next);
});
app.UseAuthorization();   // Enable authorization
app.Use(async (context, next) =>
{
    if (context.User.Identity?.IsAuthenticated == true)
        context.Response.Headers.CacheControl = "no-store";
    await next();
});

app.UseWhen(c => c.GetRouteValue("page") is string page && page != "/Error",
    branch => branch.UseMiddleware<PropertyReservationScopeMiddleware>(useScopedReservations));

// Redirect to homepage on root access
app.MapGet("/", context =>
{
    context.Response.Redirect(useScopedReservations ? "/Reserve" : "/Homepage");
    return Task.CompletedTask;
});

app.MapRazorPages();  // Map Razor Pages

// Run the application
app.Run();