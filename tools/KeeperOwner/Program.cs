using System.Net.Mail;
using System.Text;
using Keeper.Provisioning;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;

if (Console.IsInputRedirected || Console.IsOutputRedirected || Console.IsErrorRedirected ||
    args.Length != 2 || args.Any(string.IsNullOrWhiteSpace) || !OperatingSystem.IsWindows())
{
    Console.Error.WriteLine("Use a private interactive Windows terminal. Supply tenant and hotel codes.");
    return 1;
}
var stage = "Azure SQL preflight";
try
{
    const string server = "keeper-prod-sql-kavinda";
    const string database = "keeper-prod-db";
    var cs = new SqlConnectionStringBuilder {
        DataSource=server+".database.windows.net", InitialCatalog=database, TrustServerCertificate=false,
        Encrypt=SqlConnectionEncryptOption.Mandatory, Authentication=SqlAuthenticationMethod.ActiveDirectoryDefault,
        ConnectTimeout=60, Pooling=false
    };
    await using var provider = Owner.Services(cs.ConnectionString);
    await using var scope = provider.CreateAsyncScope();
    var services = scope.ServiceProvider;
    var db = services.GetRequiredService<RazorPagesMovieContext>();
    await db.Database.OpenConnectionAsync();
    if (await db.Database.SqlQuery<int>($"""
        SELECT CASE WHEN SERVERPROPERTY('EngineEdition')=5 AND DB_NAME()={database}
            AND IS_MEMBER('db_owner')=1 THEN 1 ELSE 0 END AS [Value]
        """).SingleAsync()!=1 ||
        !db.Database.GetMigrations().ToHashSet().SetEquals(await db.Database.GetAppliedMigrationsAsync()))
        throw new InvalidOperationException();
    var target = await Owner.Find(db,args[0],args[1]);
    Console.WriteLine($"{server} / {database} / {args[0]} / {args[1]} / {target.Name}");
    Console.Write("Owner login email: ");
    var email = Console.ReadLine()?.Trim() ?? "";
    if (!MailAddress.TryCreate(email,out var address) || address.Address!=email || email.Length>256)
        return 1;
    Console.Write("Repeat owner login email: ");
    if (Console.ReadLine()?.Trim()!=email) return 1;
    Console.WriteLine($"Grant first owner access to {email}. Verify the address with the owner.");
    Console.Write($"Type CREATE {args[1]} to continue: ");
    if (Console.ReadLine()!=$"CREATE {args[1]}") return 1;
    stage = "password confirmation";
    var password = Hidden("Password (16+ characters with upper, lower, digit and symbol): ");
    if (password!=Hidden("Repeat password: ")) return 1;
    var users = services.GetRequiredService<UserManager<ApplicationUser>>();
    var sample = new ApplicationUser { Email=email, UserName=email };
    foreach (var validator in users.PasswordValidators)
        if (!(await validator.ValidateAsync(users,sample,password)).Succeeded)
            throw new InvalidOperationException();
    var key = users.GenerateNewAuthenticatorKey();
    Console.Clear();
    Console.WriteLine($"Authenticator > Other account > Enter manually. Time-based, 6 digits.\nAccount: KEEPER {args[1]}\nKey: {key}");
    var code = Hidden("Enter a fresh six-digit code: ");
    Console.Clear();
    stage = "owner enrolment";
    var recovery = await Owner.Enrol(services,target,args[0],args[1],email,password,key,code);
    stage = "recovery display after commit";
    Console.WriteLine("Owner created. Save these single-use codes in a secure separate location.");
    foreach (var item in recovery) Console.WriteLine(item);
    Console.WriteLine("Press Enter after saving all ten codes.");
    Console.ReadLine();
    Console.Clear();
    Console.WriteLine("Owner created. Verify membership before deployment. Close this private terminal.");
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Stopped during {stage} ({ex.GetType().Name}). Check membership before any retry.");
    return 1;
}

static string Hidden(string prompt)
{
    Console.Write(prompt);
    var value = new StringBuilder();
    while (true)
    {
        var key = Console.ReadKey(true);
        if (key.Key==ConsoleKey.Enter) { Console.WriteLine(); return value.ToString(); }
        if (key.Key==ConsoleKey.Backspace && value.Length>0) value.Length--;
        else if (!char.IsControl(key.KeyChar)) value.Append(key.KeyChar);
    }
}
