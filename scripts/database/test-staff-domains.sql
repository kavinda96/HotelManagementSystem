-- sqlcmd -b -S "(localdb)\MSSQLLocalDB" -d <disposable migrated test DB> -i scripts/database/test-staff-domains.sql
-- Apply staff-domains.sql to the test DB first. No hotel or user creation.
SET NOCOUNT ON;
IF ISNULL(CONVERT(int,SERVERPROPERTY('IsLocalDB')),0)<>1 OR DB_NAME() NOT LIKE 'HotelPhase05Tenancy[_]%'
 THROW 51000,'Disposable LocalDB tenancy fixture required.',1;
DECLARE @t uniqueidentifier,@h uniqueidentifier,@other uniqueidentifier,@otherHotel uniqueidentifier;
SELECT TOP(1) @t=TenantId,@h=Id FROM dbo.Hotels;
SELECT TOP(1) @other=TenantId,@otherHotel=Id FROM dbo.Hotels WHERE TenantId<>@t;
IF @other IS NULL OR EXISTS(SELECT 1 FROM dbo.KeeperStaffDomains) THROW 51000,'Need two test tenants and empty address table.',1;
BEGIN TRANSACTION;
EXEC dbo.SetKeeperStaffDomain @t,@h,'example-one',1,'test';
EXEC dbo.SetKeeperStaffDomain @t,@h,'example-two',1,'test','example-one';
EXEC dbo.SetKeeperStaffDomain @t,@h,'example-two',0,'test','example-two';
IF EXISTS(SELECT 1 FROM dbo.KeeperStaffDomains WHERE Active=1) OR
 (SELECT COUNT(*) FROM dbo.KeeperStaffDomainHistory WHERE HotelId=@h)<>3 THROW 51000,'Suspension or history failed.',1;
ROLLBACK;
BEGIN TRY
 BEGIN TRANSACTION;
 EXEC dbo.SetKeeperStaffDomain @t,@h,'example-one',1,'test';
 EXEC dbo.SetKeeperStaffDomain @other,@otherHotel,'example-one',1,'test';
 THROW 51000,'Duplicate accepted.',1;
END TRY
BEGIN CATCH
 IF @@TRANCOUNT>0 ROLLBACK;
 IF ERROR_NUMBER() NOT IN (2601,2627) THROW;
END CATCH;
BEGIN TRY
 BEGIN TRANSACTION;
 EXEC dbo.SetKeeperStaffDomain @other,@h,'example-one',1,'test';
 THROW 51000,'Cross-tenant mapping accepted.',1;
END TRY
BEGIN CATCH
 IF @@TRANCOUNT>0 ROLLBACK;
 IF ERROR_NUMBER()<>547 THROW;
END CATCH;
PRINT 'Address constraints passed';
