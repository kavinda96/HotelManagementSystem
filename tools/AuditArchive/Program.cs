using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.SqlClient;

// Operator-only, read-only snapshots. Never delete source events or overwrite an archive.
try
{
    if (args is ["self-test"])
    {
        var secret=RandomNumberGenerator.GetBytes(32);
        var data="synthetic audit"u8.ToArray();
        var box=Seal(secret,data);
        if (!Open(secret,box).SequenceEqual(data)) return 1;
        box[^1]^=1;
        try { Open(secret,box); return 1; }
        catch (CryptographicException) { Console.WriteLine("Round trip and tamper rejection passed."); return 0; }
    }
    if (args is ["verify",var file])
    {
        using var archive=JsonDocument.Parse(Open(Key(),File.ReadAllBytes(file)));
        Console.WriteLine($"Verified {archive.RootElement.GetProperty("events").GetArrayLength()} events.");
        return 0;
    }
    if (args.Length is <4 or >5 || !Guid.TryParse(args[0],out var tenant) || !Guid.TryParse(args[1],out var hotel)
        || tenant==Guid.Empty || hotel==Guid.Empty || !DateTime.TryParseExact(args[2],"yyyy-MM-dd",CultureInfo.InvariantCulture,
            DateTimeStyles.None,out var start) || start>=DateTime.UtcNow.Date || !int.TryParse(args[3],out var limit) || limit<1)
    {
        Console.Error.WriteLine("Supply tenant hotel UTC-day warning-MiB [new-archive-file], verify file, or self-test.");
        return 1;
    }
    using var db=new SqlConnection(Environment.GetEnvironmentVariable("KEEPER_AUDIT_READONLY"));
    db.Open();
    using var cmd=db.CreateCommand();
    cmd.Parameters.Add("@tenant",SqlDbType.UniqueIdentifier).Value=tenant;
    cmd.Parameters.Add("@hotel",SqlDbType.UniqueIdentifier).Value=hotel;
    cmd.Parameters.Add("@start",SqlDbType.DateTime2).Value=start;
    cmd.Parameters.Add("@end",SqlDbType.DateTime2).Value=start.AddDays(1);
    cmd.CommandText="""
        SELECT COUNT_BIG(*),COALESCE(SUM(CONVERT(bigint,DATALENGTH(Document))),0)
        FROM dbo.AuditEvents WHERE TenantId=@tenant AND HotelId=@hotel
        """;
    long bytes;
    using (var summary=cmd.ExecuteReader())
    {
        summary.Read();
        bytes=summary.GetInt64(1);
        Console.WriteLine($"Hotel events {summary.GetInt64(0)}, document bytes {bytes}.");
    }
    if (args.Length==5)
    {
        var key=Key();
        cmd.CommandText="""
            SELECT Id,AtUtc,Document FROM dbo.AuditEvents
            WHERE TenantId=@tenant AND HotelId=@hotel AND AtUtc>=@start AND AtUtc<@end
            ORDER BY AtUtc,Id
            """;
        using var rows=cmd.ExecuteReader();
        using var buffer=new MemoryStream();
        using (var json=new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteString("tenant",tenant);
            json.WriteString("hotel",hotel);
            json.WriteString("utcDay",args[2]);
            json.WriteStartArray("events");
            while (rows.Read())
            {
                json.WriteStartObject();
                json.WriteNumber("id",rows.GetInt64(0));
                json.WriteString("atUtc",rows.GetDateTime(1));
                json.WriteString("document",rows.GetString(2));
                json.WriteEndObject();
                if (json.BytesCommitted+json.BytesPending>64L*1024*1024)
                    throw new InvalidOperationException("Daily limit exceeded.");
            }
            json.WriteEndArray();
            json.WriteEndObject();
        }
        var snapshot=buffer.ToArray();
        var path=Path.GetFullPath(args[4]);
        var tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            File.WriteAllBytes(tmp,Seal(key,snapshot));
            if (!Open(key,File.ReadAllBytes(tmp)).SequenceEqual(snapshot)) return 1;
            File.Move(tmp,path);
        }
        finally { File.Delete(tmp); }
        Console.WriteLine("Encrypted daily snapshot verified.");
    }
    if (bytes<limit*1024L*1024) return 0;
    Console.Error.WriteLine("Audit storage threshold reached.");
    return 2;
}
catch (Exception error)
{
    Console.Error.WriteLine($"Audit operation failed ({error.GetType().Name}). Check access, key, size and destination.");
    return 1;
}

static byte[] Key()
{
    var key=Convert.FromBase64String(Environment.GetEnvironmentVariable("KEEPER_ARCHIVE_KEY")??"");
    return key.Length==32 ? key : throw new InvalidOperationException();
}

static byte[] Seal(byte[] key,byte[] data)
{
    using var cipher=new AesGcm(key,16);
    var box=new byte[data.Length+28];
    RandomNumberGenerator.Fill(box.AsSpan(0,12));
    cipher.Encrypt(box.AsSpan(0,12),data,box.AsSpan(28),box.AsSpan(12,16),"KEEPER audit v1"u8);
    return box;
}

static byte[] Open(byte[] key,byte[] box)
{
    using var cipher=new AesGcm(key,16);
    var data=new byte[box.Length-28];
    cipher.Decrypt(box.AsSpan(0,12),box.AsSpan(28),box.AsSpan(12,16),data,"KEEPER audit v1"u8);
    return data;
}
