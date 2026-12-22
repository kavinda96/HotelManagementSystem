param([Parameter(Mandatory)][ValidatePattern('^HotelPhase05Tenancy_[0-9a-f]{32}$')][string]$Database)
$ErrorActionPreference='Stop'
$connection=New-Object System.Data.SqlClient.SqlConnection "Server=(localdb)\MSSQLLocalDB;Database=$Database;Integrated Security=True;Pooling=False"
try {
    $connection.Open()
    $command=$connection.CreateCommand()
    $command.CommandText=@'
IF ISNULL(CONVERT(int,SERVERPROPERTY('IsLocalDB')),0)<>1 THROW 51000,'Fixture only.',1;
INSERT dbo.AspNetUserClaims(UserId,ClaimType,ClaimValue)
SELECT u.Id,'hotel:owner',LOWER(CONVERT(nvarchar(36),h.Id))
FROM dbo.AspNetUsers u JOIN dbo.HotelMemberships m ON m.UserId=u.Id
JOIN dbo.Hotels h ON h.TenantId=m.TenantId AND h.Id=m.HotelId
WHERE u.Email='smoke-admin@example.invalid' AND m.IsActive=1 AND h.Code='first' AND u.TwoFactorEnabled=1;
IF @@ROWCOUNT<>1 THROW 51000,'Expected one synthetic owner.',1;
'@
    [void]$command.ExecuteNonQuery()
} finally { $connection.Dispose() }
