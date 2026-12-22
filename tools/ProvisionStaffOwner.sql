-- One-time, offline run on a reviewed development copy only. Bind these values
-- to the existing MFA-enrolled manager. The default script cannot activate anyone.
SET XACT_ABORT ON;
SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
DECLARE @tenant uniqueidentifier=NULL,@hotel uniqueidentifier=NULL,@user nvarchar(450)=NULL;
IF ISNULL(CONVERT(int,SERVERPROPERTY('IsLocalDB')),0)<>1 OR DB_NAME() NOT LIKE 'Hotel%Dev'
    THROW 51000,'Expected a development LocalDB database.',1;
BEGIN TRANSACTION;
DECLARE @scope nvarchar(36)=LOWER(CONVERT(nvarchar(36),@hotel));
IF NOT EXISTS (
    SELECT 1 FROM dbo.HotelMemberships m JOIN dbo.AspNetUsers u ON m.UserId=u.Id
    WHERE m.UserId=@user AND m.TenantId=@tenant AND m.HotelId=@hotel AND m.IsActive=1
    AND u.TwoFactorEnabled=1 AND (u.LockoutEnabled=0 OR u.LockoutEnd IS NULL OR u.LockoutEnd<=SYSDATETIMEOFFSET())
    AND EXISTS(SELECT 1 FROM dbo.AspNetUserClaims WHERE UserId=@user AND ClaimType='hotel:manage' AND ClaimValue=@scope))
    OR (SELECT COUNT(*) FROM dbo.HotelMemberships WHERE UserId=@user AND IsActive=1)<>1
    OR EXISTS(SELECT 1 FROM dbo.AspNetUserClaims WHERE ClaimValue=@scope AND ClaimType IN ('hotel:owner','hotel:managed'))
    OR EXISTS(SELECT 1 FROM dbo.StaffControl WHERE HotelId=@hotel)
    THROW 51000,'Expected one verified manager and a hotel without managed access.',1;
INSERT dbo.AspNetUserClaims(UserId,ClaimType,ClaimValue) VALUES(@user,'hotel:owner',@scope),(@user,'hotel:managed',@scope);
INSERT dbo.StaffControl(HotelId,TenantId,Revision,Document) VALUES(@hotel,@tenant,1,N'{}');
INSERT dbo.StaffHistory(TenantId,HotelId,Actor,EventName,Subject,Reason)
VALUES(@tenant,@hotel,ORIGINAL_LOGIN(),'Provisioned owner',@user,'Development owner activation');
COMMIT TRANSACTION;
