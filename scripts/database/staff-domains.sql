-- Review and rehearse on a restored copy first. Run as schema owner with sqlcmd -b or SSMS.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
CREATE TABLE dbo.KeeperStaffDomains(
 Slug varchar(63) COLLATE Latin1_General_100_BIN2 NOT NULL PRIMARY KEY,
 TenantId uniqueidentifier NOT NULL, HotelId uniqueidentifier NOT NULL,
 Active bit NOT NULL, Retired bit NOT NULL,
 FOREIGN KEY(TenantId,HotelId) REFERENCES dbo.Hotels(TenantId,Id),
 CHECK(Active=0 OR Retired=0),
 CHECK(DATALENGTH(Slug) BETWEEN 1 AND 63 AND Slug NOT LIKE '%[^a-z0-9-]%'
 AND Slug NOT LIKE '-%' AND Slug NOT LIKE '%-' AND Slug NOT LIKE 'xn--%'
 AND Slug NOT IN ('admin','api','app','support','status','docs','mail','notify','www','smtp','imap','pop','pop3',
 'autodiscover','autoconfig','webmail','asuid','ns1','ns2','ftp','localhost','booking'))
);
CREATE UNIQUE INDEX UX_KeeperStaffCurrent ON dbo.KeeperStaffDomains(TenantId,HotelId) WHERE Retired=0;
CREATE TABLE dbo.KeeperStaffDomainHistory(
 Id bigint IDENTITY PRIMARY KEY, RecordedUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME(),
 Actor sysname NOT NULL DEFAULT ORIGINAL_LOGIN(), TenantId uniqueidentifier NOT NULL, HotelId uniqueidentifier NOT NULL,
 PreviousSlug varchar(63), Slug varchar(63) NOT NULL, Active bit NOT NULL, Reason nvarchar(300) NOT NULL
);
CREATE ROLE KeeperDomainOperator;
COMMIT;
GO
CREATE OR ALTER PROCEDURE dbo.SetKeeperStaffDomain
 @Tenant uniqueidentifier,@Hotel uniqueidentifier,@Slug nvarchar(4000),@Active bit,
 @Reason nvarchar(300),@ExpectedSlug varchar(63)=NULL
AS
BEGIN
 SET NOCOUNT ON;
 SET XACT_ABORT ON;
 IF @Slug IS NULL OR DATALENGTH(@Slug) NOT BETWEEN 2 AND 126
 OR @Slug COLLATE Latin1_General_100_BIN2 LIKE '%[^a-z0-9-]%' OR LEN(@Slug)*2<>DATALENGTH(@Slug)
 OR NULLIF(TRIM(@Reason),'') IS NULL OR @Active IS NULL THROW 51000,'Invalid address or reason.',1;
 BEGIN TRANSACTION;
 DECLARE @old varchar(63);
 SELECT @old=Slug FROM dbo.KeeperStaffDomains WITH(UPDLOCK,HOLDLOCK)
 WHERE TenantId=@Tenant AND HotelId=@Hotel AND Retired=0;
 IF ISNULL(@old,'')<>ISNULL(@ExpectedSlug,'') THROW 51001,'Refresh current address first.',1;
 IF @old=@Slug
    UPDATE dbo.KeeperStaffDomains SET Active=@Active WHERE Slug=@old;
 ELSE
 BEGIN
    UPDATE dbo.KeeperStaffDomains SET Active=0,Retired=1 WHERE Slug=@old;
    INSERT dbo.KeeperStaffDomains(Slug,TenantId,HotelId,Active,Retired) VALUES(@Slug,@Tenant,@Hotel,@Active,0);
 END;
 INSERT dbo.KeeperStaffDomainHistory(TenantId,HotelId,PreviousSlug,Slug,Active,Reason)
 VALUES(@Tenant,@Hotel,@old,@Slug,@Active,@Reason);
 COMMIT;
END;
GO
GRANT EXECUTE ON dbo.SetKeeperStaffDomain TO KeeperDomainOperator;
GRANT SELECT ON dbo.KeeperStaffDomains TO KeeperDomainOperator;
GO
-- Platform operators only. Never accept hotel identity from the public site.
CREATE OR ALTER PROCEDURE dbo.PreviewKeeperStaffDomain
 @Tenant uniqueidentifier,@Hotel uniqueidentifier,@Requested nvarchar(4000)=NULL
AS
BEGIN
 SET NOCOUNT ON;
 DECLARE @name nvarchar(200),@label nvarchar(4000)='',@i int=1,@ch nchar(1);
 SELECT @name=LOWER(Name) FROM dbo.Hotels WHERE TenantId=@Tenant AND Id=@Hotel;
 IF @name IS NULL THROW 51002,'Verify hotel ownership.',1;
 WHILE @i<=LEN(@name) AND LEN(@label)<63
 BEGIN
   SET @ch=SUBSTRING(@name,@i,1);
   IF @ch COLLATE Latin1_General_100_BIN2 LIKE '[a-z0-9]' SET @label+=@ch;
   SET @i+=1;
 END;
 SET @label=COALESCE(LOWER(TRIM(@Requested)),@label);
 IF DATALENGTH(@label) NOT BETWEEN 2 AND 126 OR @label COLLATE Latin1_General_100_BIN2 LIKE '%[^a-z0-9-]%'
 OR @label LIKE '-%' OR @label LIKE '%-' OR @label LIKE 'xn--%'
 OR @label IN ('admin','api','app','support','status','docs','mail','notify','www','smtp','imap','pop','pop3',
 'autodiscover','autoconfig','webmail','asuid','ns1','ns2','ftp','localhost','booking')
 THROW 51003,'Select another ASCII staff label.',1;
 SELECT @name HotelName,@label SuggestedSlug, CONCAT('https://',@label,'.keeper.lk/') ProposedUrl,
 CASE WHEN EXISTS(SELECT 1 FROM dbo.KeeperStaffDomains WHERE Slug=@label) THEN 0 ELSE 1 END Available,
 (SELECT Slug FROM dbo.KeeperStaffDomains WHERE TenantId=@Tenant AND HotelId=@Hotel AND Retired=0) CurrentSlug;
END;
GO
GRANT EXECUTE ON dbo.PreviewKeeperStaffDomain TO KeeperDomainOperator;
GO
