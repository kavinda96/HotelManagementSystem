param([Parameter(Mandatory)][ValidatePattern('^HotelPhase05Tenancy_[0-9a-f]{32}$')][string]$Database)
$ErrorActionPreference = 'Stop'
$connection = New-Object System.Data.SqlClient.SqlConnection "Server=(localdb)\MSSQLLocalDB;Database=$Database;Integrated Security=True;Pooling=False"
try {
    $connection.Open()
    $command = $connection.CreateCommand()
    $command.CommandText = @"
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF ISNULL(CONVERT(int, SERVERPROPERTY('IsLocalDB')), 0) <> 1 OR EXISTS (SELECT 1 FROM dbo.Tenants)
    THROW 51000, 'Expected an empty LocalDB browser fixture.', 1;
DECLARE @account nvarchar(450) = (SELECT Id FROM dbo.AspNetUsers WHERE Email = N'smoke-admin@example.invalid');
IF @account IS NULL OR (SELECT COUNT(*) FROM dbo.AspNetUsers) <> 1
    THROW 51001, 'Expected one synthetic browser account.', 1;
DECLARE @tenant uniqueidentifier = NEWID(), @first uniqueidentifier = NEWID(), @other uniqueidentifier = NEWID();
INSERT dbo.Tenants (Id, Code, Name) VALUES (@tenant, 'demo', 'Browser test');
INSERT dbo.Hotels (Id, TenantId, Code, Name, TimeZoneId) VALUES
    (@first, @tenant, 'first', 'First hotel', 'Asia/Colombo'),
    (@other, @tenant, 'other', 'Other hotel', 'Asia/Colombo');
INSERT dbo.HotelMemberships (TenantId, HotelId, UserId, IsActive) VALUES (@tenant, @first, @account, 1);
INSERT dbo.AspNetUserClaims (UserId, ClaimType, ClaimValue)
    VALUES (@account, 'hotel:manage', LOWER(CONVERT(nvarchar(36), @first)));
INSERT dbo.Food (TenantId,HotelId,FoodName,FoodDescription,FoodCode,FoodType,Price,PriceUSD,IsAvailable) VALUES
    (@tenant,@first,'Sample toast','Breakfast',701,1,300,1,1),
    (@tenant,@first,'Sample tea','Hot beverage',702,2,600,2,1);
INSERT dbo.Room (TenantId, HotelId, RoomNo, BedsCount, IsAvailable, Price, PriceUSD) VALUES
    (@tenant, @first, 'VISIBLE-101', 1, 1, 100, 1), (@tenant, @other, 'HIDDEN-202', 1, 1, 100, 1);
UPDATE dbo.Room SET RoomType='Smoke' WHERE HotelId=@first;
INSERT dbo.SysPara (TenantId, HotelId, [Key], [Value], createdDate) VALUES
    (@tenant, @first, 'HOTELNAME', 'First hotel', GETUTCDATE()),
    (@tenant, @other, 'ROOMTYPE:private', 'Hidden Lodge', GETUTCDATE()),
    (@tenant, @other, 'HOTELNAME', 'Other hotel', GETUTCDATE());
COMMIT;
"@
    [void]$command.ExecuteNonQuery()
}
finally {
    $connection.Dispose()
}
