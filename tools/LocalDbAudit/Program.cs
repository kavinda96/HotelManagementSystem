using System.Data;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

if (args is ["HotelManagementDev", "--prepare-blue-sky"])
{
    try
    {
        var report = await LocalDbAudit.PrepareBlueSkyAsync();
        Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        return 0;
    }
    catch (SqlException error)
    {
        Console.Error.WriteLine($"Preparation stopped with SQL error {error.Number}. Check LocalDB, disk space and database availability. No connection setting changed.");
        return 1;
    }
    catch (Exception error)
    {
        Console.Error.WriteLine(error.Message);
        return 1;
    }
}

if (args is [var catalogueSource, "--catalogue-rehearsal"])
{
    try
    {
        Console.WriteLine(JsonSerializer.Serialize(await LocalDbAudit.CatalogueRehearsal(catalogueSource)));
        return 0;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"Rehearsal stopped ({ex.GetType().Name}). Check database history, LocalDB and disk space. Do not upgrade.");
        return 1;
    }
}

var memberships = args is [_, "--rehearse", "--members-stdin"];
var rehearse = memberships || args is [_, "--rehearse"];
if (args.Length != 1 && !rehearse)
{
    Console.Error.WriteLine("Supply a database name on (localdb)\\MSSQLLocalDB and optionally --rehearse [--members-stdin].");
    return 2;
}

try
{
    var json = new JsonSerializerOptions { WriteIndented = true };
    if (rehearse)
    {
        string[]? members = null;
        if (memberships)
        {
            if (!Console.IsInputRedirected)
                throw new ArgumentException("Pipe a JSON array of approved Identity IDs to standard input.");
            try
            {
                members = JsonSerializer.Deserialize<string[]>(await Console.In.ReadToEndAsync())
                    ?? throw new ArgumentException("An array of Identity IDs is required.");
            }
            catch (JsonException)
            {
                throw new ArgumentException("Expected a JSON array of Identity IDs.");
            }
        }
        var result = await LocalDbAudit.RehearseAsync(args[0], members);
        Console.WriteLine(JsonSerializer.Serialize(result, json));
        return result.Completed ? 0 : 1;
    }

    var findings = await LocalDbAudit.RunAsync(args[0]);
    Console.WriteLine(JsonSerializer.Serialize(findings, json));
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}

public static partial class LocalDbAudit
{
    private const string CopyPrefix = "HotelPhase05Audit_";

    public static Task<IReadOnlyDictionary<string, long>> RunAsync(string source) =>
        OnCopyAsync(source, (target, _) => ReadFindingsAsync(target));

    public static Task<OwnershipRehearsalResult> RehearseAsync(string source, string[]? approvedIds = null)
    {
        var ids = approvedIds?.ToArray() ?? [];
        if (approvedIds != null && (ids.Length == 0 ||
            ids.Any(id => string.IsNullOrWhiteSpace(id) || id.Length > 450 || id != id.Trim()) ||
            ids.Distinct(StringComparer.OrdinalIgnoreCase).Count() != ids.Length))
            throw new ArgumentException("Supply a nonempty list of distinct, exact Identity IDs.");
        return OnCopyAsync(source, async (target, restoreBaseline) =>
        {
            var findings = await ReadFindingsAsync(target);
            if (findings.Values.Any(count => count != 0))
                return new OwnershipRehearsalResult(false, findings, null);
            var before = await PropertyOwnershipRehearsal.RecoveryBaselineAsync(target);
            var ownership = await PropertyOwnershipRehearsal.RunAsync(target, ids);
            var restored = await restoreBaseline();
            if (!before.AsSpan().SequenceEqual(restored))
                throw new InvalidOperationException("The recovery restore differs from the pre-migration baseline.");
            return new OwnershipRehearsalResult(true, findings, ownership.Counts, ownership.Links,
                ownership.Members, ownership.RequiredScopes, ownership.UniqueKeys, RecoveryVerified: true);
        });
    }

    private static async Task<T> OnCopyAsync<T>(string source, Func<SqlConnection, Func<Task<byte[]>>, Task<T>> run, Func<SqlConnection, Task<byte[]>>? fingerprint = null)
    {
        if (!Regex.IsMatch(source, @"\A[A-Za-z0-9_][A-Za-z0-9_-]{0,127}\z") ||
            source.StartsWith(CopyPrefix, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Supply the original LocalDB application database name using letters, numbers, underscores, or hyphens.", nameof(source));

        await using var control = Connect("master");
        await control.OpenAsync();
        await using (var check = Command(control, """
            SELECT CONVERT(int, SERVERPROPERTY('IsLocalDB'))
            FROM sys.databases WHERE name = @source AND database_id > 4 AND state = 0;
            """))
        {
            check.Parameters.Add("@source", SqlDbType.NVarChar, 128).Value = source;
            if (await check.ExecuteScalarAsync() is not 1)
                throw new InvalidOperationException("The source must be an online application database on (localdb)\\MSSQLLocalDB.");
        }

        var copy = CopyPrefix + Guid.NewGuid().ToString("N");
        var folder = Directory.CreateTempSubdirectory("hotel-phase05-");
        var backup = Path.Combine(folder.FullName, "source.bak");
        try
        {
            await using (var save = Command(control, $"BACKUP DATABASE [{source}] TO DISK = @path WITH COPY_ONLY, CHECKSUM;"))
            {
                AddBackupPath(save, backup);
                await save.ExecuteNonQueryAsync();
            }

            Task<byte[]> RestoreBaselineAsync() => WithRestoreAsync(control,
                CopyPrefix + Guid.NewGuid().ToString("N"), backup, folder.CreateSubdirectory("recovery").FullName,
                fingerprint ?? PropertyOwnershipRehearsal.RecoveryBaselineAsync);

            return await WithRestoreAsync(control, copy, backup, folder.FullName,
                target => run(target, RestoreBaselineAsync));
        }
        finally
        {
            try
            {
                folder.Delete(recursive: true);
            }
            catch (Exception error)
            {
                throw new InvalidOperationException($"Temporary copy cleanup failed. Check database {copy} and folder {folder.FullName}.", error);
            }
        }
    }

    private static async Task<T> WithRestoreAsync<T>(SqlConnection control, string name, string backup,
        string folder, Func<SqlConnection, Task<T>> inspect)
    {
        if (!name.StartsWith(CopyPrefix, StringComparison.Ordinal) ||
            !Guid.TryParseExact(name[CopyPrefix.Length..], "N", out _))
            throw new InvalidOperationException("Expected a generated audit database name.");
        var moves = await ReadFileMovesAsync(control, backup, folder);
        await using var restore = Command(control,
            $"RESTORE DATABASE [{name}] FROM DISK = @path WITH CHECKSUM, {string.Join(", ", moves)};");
        AddBackupPath(restore, backup);
        try
        {
            await restore.ExecuteNonQueryAsync();
            await using var target = Connect(name);
            await target.OpenAsync();
            return await inspect(target);
        }
        finally
        {
            await using var drop = Command(control, $"IF DB_ID(@copy) IS NOT NULL DROP DATABASE [{name}];");
            drop.Parameters.Add("@copy", SqlDbType.NVarChar, 128).Value = name;
            await drop.ExecuteNonQueryAsync();
        }
    }

    private static async Task<IReadOnlyDictionary<string, long>> ReadFindingsAsync(SqlConnection target)
    {
        var auditSql = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "phase05-audit.sql"));
        await using var audit = Command(target, auditSql);
        await using var results = await audit.ExecuteReaderAsync();
        var findings = new Dictionary<string, long>();
        while (await results.ReadAsync())
            findings.Add(results.GetString(0), results.GetInt64(1));
        return findings;
    }

    private static SqlConnection Connect(string database) => new(new SqlConnectionStringBuilder
    {
        DataSource = @"(localdb)\MSSQLLocalDB",
        InitialCatalog = database,
        IntegratedSecurity = true,
        Pooling = false,
        Encrypt = SqlConnectionEncryptOption.Optional
    }.ConnectionString);

    private static SqlCommand Command(SqlConnection connection, string sql) =>
        new(sql, connection) { CommandTimeout = 300 };

    private static void AddBackupPath(SqlCommand command, string backup) =>
        command.Parameters.Add("@path", SqlDbType.NVarChar, 4000).Value = backup;

    private static async Task<List<string>> ReadFileMovesAsync(SqlConnection control, string backup, string folder)
    {
        await using var list = Command(control, "RESTORE FILELISTONLY FROM DISK = @path;");
        AddBackupPath(list, backup);
        await using var files = await list.ExecuteReaderAsync();
        var nameColumn = files.GetOrdinal("LogicalName");
        var typeColumn = files.GetOrdinal("Type");
        var moves = new List<string>();
        while (await files.ReadAsync())
        {
            var extension = files.GetString(typeColumn).Trim() switch
            {
                "D" => "mdf",
                "L" => "ldf",
                _ => throw new InvalidOperationException("This audit runner supports SQL Server data and log files only.")
            };
            var destination = Path.Combine(folder, $"copy-{moves.Count}.{extension}");
            moves.Add($"MOVE {SqlString(files.GetString(nameColumn))} TO {SqlString(destination)}");
        }
        if (moves.Count == 0)
            throw new InvalidOperationException("The backup contains no files to restore.");
        return moves;
    }

    private static string SqlString(string value) => "N'" + value.Replace("'", "''") + "'";
}
