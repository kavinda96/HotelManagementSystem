using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;

[assembly: InternalsVisibleTo("HotelManagementSystem.Tests")]

public sealed record BlueSkyResult(string Database, string Backup, long OperationalRows,
    int VerifiedMemberships, int VerifiedPropertyLinks, int RequiredScopeTables, int VerifiedUniqueKeys,
    bool RecoveryVerified);

public static partial class LocalDbAudit
{
    public static Task<BlueSkyResult> PrepareBlueSkyAsync() =>
        PrepareAsync("HotelManagementDev", "HotelBlueSkyDev",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HotelManagementSystem"));

    internal static Task<BlueSkyResult> PrepareFixtureAsync(Guid id, string folder) =>
        PrepareAsync($"HotelPhase05Tenancy_{id:N}", $"HotelPhase05BlueSky_{id:N}", folder);

    private static async Task<BlueSkyResult> PrepareAsync(string source, string destination, string root)
    {
        await using var control = Connect("master");
        await control.OpenAsync();
        await using var guard = Command(control, """
            IF ISNULL(CONVERT(int, SERVERPROPERTY('IsLocalDB')), 0) <> 1 OR DB_ID(@source) IS NULL
                THROW 51002, 'Expected a LocalDB source.', 1;
            SELECT DB_ID(@destination);
            """);
        guard.Parameters.AddWithValue("@source", source);
        guard.Parameters.AddWithValue("@destination", destination);
        if (await guard.ExecuteScalarAsync() is not DBNull)
            throw new InvalidOperationException("The destination already exists. Nothing was overwritten.");

        var run = Guid.NewGuid().ToString("N");
        var backup = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "Backups")).FullName,
            $"{source}-{run}.bak");
        await using (var save = Command(control, $"BACKUP DATABASE [{source}] TO DISK = @path WITH COPY_ONLY, CHECKSUM;"))
        {
            AddBackupPath(save, backup);
            await save.ExecuteNonQueryAsync();
        }

        // Restore independently. Keep the backup outside all database and temporary directories.
        var recovery = Directory.CreateTempSubdirectory("blue-sky-check-");
        byte[] baseline;
        try
        {
            baseline = await WithRestoreAsync(control, CopyPrefix + Guid.NewGuid().ToString("N"), backup,
                recovery.FullName, async restored =>
                {
                    var audit = await ReadFindingsAsync(restored);
                    if (audit.Values.Any(count => count != 0))
                        throw new InvalidOperationException("Source audit failed. Review the read-only audit before proceeding.");
                    return await LegacySnapshotAsync(restored);
                });
        }
        finally
        {
            recovery.Delete(recursive: true);
        }

        var stage = CopyPrefix + run;
        var data = Directory.CreateDirectory(Path.Combine(root, "Data", run));
        return await WithRestoreAsync(control, stage, backup, data.FullName, async target =>
        {
            var restored = await LegacySnapshotAsync(target);
            if (!baseline.AsSpan().SequenceEqual(restored))
                throw new InvalidOperationException("The two restores differ.");

            var options = new DbContextOptionsBuilder<RazorPagesMovieContext>().UseSqlServer(target).Options;
            await using var db = new RazorPagesMovieContext(options);
            if (!(await db.Database.GetAppliedMigrationsAsync()).SequenceEqual(["20241029101952_InitialCreate"]))
                throw new InvalidOperationException("Expected the verified initial schema.");

            var account = await db.Users.AsNoTracking().SingleOrDefaultAsync();
            if (account == null || string.IsNullOrEmpty(account.PasswordHash) ||
                (account.LockoutEnabled && account.LockoutEnd > DateTimeOffset.UtcNow) ||
                !await (from link in db.UserRoles join role in db.Roles on link.RoleId equals role.Id
                        where link.UserId == account.Id && role.NormalizedName == "ADMIN" select link).AnyAsync() ||
                await db.UserClaims.AnyAsync(c => c.ClaimType == "hotel:manage"))
                throw new InvalidOperationException("Expected one unlocked administrator with no previous property grants.");

            var result = await PropertyOwnershipRehearsal.RunAsync(target, [account.Id]);
            var hotel = await db.Set<Hotel>().SingleAsync();
            var tenant = await db.Set<Tenant>().SingleAsync();
            var name = await db.SysPara.SingleAsync(row => row.Key == "HOTELNAME");
            if (name.Value != "Demo Hotel")
                throw new InvalidOperationException("Only the approved Demo Hotel can be renamed.");
            tenant.Name = hotel.Name = name.Value = "Hotel Blue Sky";
            tenant.Code = hotel.Code = "blue-sky";
            db.UserClaims.Add(new IdentityUserClaim<string>
            {
                UserId = account.Id, ClaimType = "hotel:manage", ClaimValue = hotel.Id.ToString("D")
            });
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            if (!await db.Set<HotelMembership>().AnyAsync(m => m.UserId == account.Id && m.IsActive &&
                    m.HotelId == hotel.Id && m.TenantId == tenant.Id) ||
                !await db.UserClaims.AnyAsync(c => c.UserId == account.Id && c.ClaimType == "hotel:manage" &&
                    c.ClaimValue == hotel.Id.ToString("D")) ||
                !await db.SysPara.AnyAsync(row => row.Key == "HOTELNAME" && row.Value == "Hotel Blue Sky") ||
                (await db.Users.SingleAsync()).PasswordHash != account.PasswordHash ||
                (await ReadFindingsAsync(target)).Values.Any(count => count != 0))
                throw new InvalidOperationException("Final administrator or data verification failed.");

            await using var original = Connect(source);
            await original.OpenAsync();
            var current = await LegacySnapshotAsync(original);
            if (!baseline.AsSpan().SequenceEqual(current))
                throw new InvalidOperationException("The source changed. Stop all writers and retry with a new backup.");

            await target.CloseAsync();
            // Publish only the fully verified copy. SQL Server refuses an existing destination.
            await using var publish = Command(control, $"ALTER DATABASE [{stage}] MODIFY NAME = [{destination}];");
            await publish.ExecuteNonQueryAsync();
            return new BlueSkyResult(destination, backup, result.Counts.Values.Sum(), result.Members,
                result.Links, result.RequiredScopes, result.UniqueKeys, true);
        });
    }

    private static async Task<byte[]> LegacySnapshotAsync(SqlConnection connection)
    {
        // Include Identity and settings in drift detection without returning any personal values.
        using var hash = System.Security.Cryptography.IncrementalHash.CreateHash(
            System.Security.Cryptography.HashAlgorithmName.SHA256);
        foreach (var table in new[] { "Room", "Reservations", "RoomReservationcs", "ReservationNotes",
            "BillingTransactions", "SysPara", "ExchangeRate", "Food", "Beverage", "ThirdPartyHandlers",
            "AspNetUsers", "AspNetRoles", "AspNetUserClaims", "AspNetRoleClaims", "AspNetUserRoles",
            "AspNetUserLogins", "AspNetUserTokens", "__EFMigrationsHistory" })
        {
            var order = table switch
            {
                "AspNetUserRoles" => "UserId, RoleId",
                "AspNetUserLogins" => "LoginProvider, ProviderKey",
                "AspNetUserTokens" => "UserId, LoginProvider, Name",
                "__EFMigrationsHistory" => "MigrationId",
                _ => "Id"
            };
            await using var read = Command(connection, $"""
                SELECT HASHBYTES('SHA2_256', COALESCE(
                    (SELECT * FROM dbo.[{table}] ORDER BY {order} FOR JSON PATH, INCLUDE_NULL_VALUES), N'[]'));
                """);
            hash.AppendData((byte[])(await read.ExecuteScalarAsync() ?? throw new InvalidOperationException()));
        }
        return hash.GetHashAndReset();
    }
}
