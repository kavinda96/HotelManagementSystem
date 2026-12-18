param([Parameter(Mandatory)][ValidatePattern('^HotelPhase05Tenancy_[0-9a-f]{32}$')][string]$Database)
$ErrorActionPreference = 'Stop'
$connection = New-Object System.Data.SqlClient.SqlConnection "Server=(localdb)\MSSQLLocalDB;Database=$Database;Integrated Security=True;Pooling=False"
try {
    $connection.Open()
    $command = $connection.CreateCommand()
    $command.CommandText = @"
IF ISNULL(CONVERT(int,SERVERPROPERTY('IsLocalDB')),0) <> 1
    THROW 51000, 'LocalDB required', 1;
SELECT
 (SELECT COUNT(*) FROM dbo.Room r JOIN dbo.Hotels h ON h.Id=r.HotelId WHERE h.Code='first') AS rooms,
 (SELECT COUNT(*) FROM dbo.RoomReservationcs) AS assignments,
 (SELECT SUM(wait_time_ms) FROM sys.dm_os_wait_stats WHERE wait_type LIKE 'LCK[_]%') AS lockWaitMs,
 (SELECT SUM(num_of_reads) FROM sys.dm_io_virtual_file_stats(DB_ID(), NULL)) AS reads,
 (SELECT SUM(num_of_writes) FROM sys.dm_io_virtual_file_stats(DB_ID(), NULL)) AS writes
"@
    $reader = $command.ExecuteReader()
    if (!$reader.Read()) { throw 'Missing database metrics' }
    $stats = @{}
    for ($i = 0; $i -lt $reader.FieldCount; $i++) {
        $stats[$reader.GetName($i)] = if ($reader.IsDBNull($i)) { 0 } else { [long]$reader.GetValue($i) }
    }
    $stats | ConvertTo-Json -Compress
} finally {
    $connection.Dispose()
}
