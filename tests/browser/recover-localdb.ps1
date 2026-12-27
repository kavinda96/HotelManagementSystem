param([Parameter(Mandatory)][ValidatePattern('^HotelPhase05Tenancy_[0-9a-f]{32}$')][string]$Database)
$ErrorActionPreference='Stop'
$copy='KeeperRestore_'+[guid]::NewGuid().ToString('N')
$directory=Join-Path ([IO.Path]::GetTempPath()) $copy
$null=New-Item -ItemType Directory -Path $directory
$path=$directory.Replace("'","''")
$connection=New-Object System.Data.SqlClient.SqlConnection 'Server=(localdb)\MSSQLLocalDB;Database=master;Integrated Security=True;Pooling=False'
function Invoke-RecoverySql([string]$Sql){
    $command=$connection.CreateCommand()
    $command.CommandTimeout=120
    $command.CommandText=$Sql
    try { $null=$command.ExecuteNonQuery() } finally { $command.Dispose() }
}
$created=$false
try {
    $connection.Open()
    Invoke-RecoverySql @"
IF ISNULL(CONVERT(int,SERVERPROPERTY('IsLocalDB')),0)<>1 OR DB_ID('$copy') IS NOT NULL
 OR NOT EXISTS(SELECT 1 FROM [$Database].dbo.Tenants WHERE Code='demo')
 THROW 51000,'Synthetic LocalDB only.',1;
BACKUP DATABASE [$Database] TO DISK=N'$path\fixture.bak' WITH COPY_ONLY,CHECKSUM;
RESTORE VERIFYONLY FROM DISK=N'$path\fixture.bak' WITH CHECKSUM;
DECLARE @data sysname,@log sysname;
SELECT @data=name FROM sys.master_files WHERE database_id=DB_ID('$Database') AND type=0;
SELECT @log=name FROM sys.master_files WHERE database_id=DB_ID('$Database') AND type=1;
RESTORE DATABASE [$copy] FROM DISK=N'$path\fixture.bak'
 WITH MOVE @data TO N'$path\copy.mdf', MOVE @log TO N'$path\copy.ldf', CHECKSUM;
"@
    $created=$true
    Invoke-RecoverySql @"
DBCC CHECKDB ([$copy]) WITH NO_INFOMSGS, ALL_ERRORMSGS;
IF NOT EXISTS(SELECT 1 FROM [$copy].dbo.HotelMemberships)
 OR EXISTS(SELECT TenantId,Id,Code FROM [$Database].dbo.Hotels EXCEPT SELECT TenantId,Id,Code FROM [$copy].dbo.Hotels)
 OR EXISTS(SELECT MigrationId FROM [$Database].dbo.__EFMigrationsHistory EXCEPT SELECT MigrationId FROM [$copy].dbo.__EFMigrationsHistory)
 THROW 51001,'Restored fixture mismatch.',1;
"@
    Write-Output 'Synthetic LocalDB backup, restore and integrity checks passed.'
} finally {
    try {
        if($created){ Invoke-RecoverySql "DROP DATABASE [$copy]" }
    } finally { $connection.Dispose() }
    Remove-Item -LiteralPath $directory -Recurse -Force
}
