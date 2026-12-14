-- Run before migration on a protected copy of the existing 07C database.
-- No DDL or writes. Null-scope rows require separate tenancy reconciliation.
SET NOCOUNT ON;
SELECT TenantId, HotelId, RoomType, COUNT(*) AS Units,
       CASE WHEN TenantId IS NULL OR HotelId IS NULL THEN 'Unscoped'
            WHEN NULLIF(TRIM(RoomType),'') IS NULL THEN 'Unclassified'
            WHEN MIN(PriceUSD)<=0 OR MIN(Price)<=0 THEN 'Missing price'
            WHEN MIN(PriceUSD)<>MAX(PriceUSD) OR MIN(Price)<>MAX(Price) THEN 'Conflict'
            ELSE 'Review and publish' END AS Disposition,
       COUNT(DISTINCT PriceUSD) AS UsdVariants, COUNT(DISTINCT Price) AS LkrVariants
FROM dbo.Room GROUP BY TenantId, HotelId, RoomType;
SELECT r.TenantId,r.HotelId,r.RoomType,r.Id,r.RoomNo,r.PriceUSD,r.Price,
       CASE WHEN t.Id IS NULL THEN 'Unmapped' WHEN t.LegacyKey<>r.RoomType THEN 'Type mismatch'
            WHEN t.Retired=1 OR u.Retired=1 THEN 'Retired' ELSE 'Mapped' END AS Mapping,
       s.Id AS SeasonId,s.[Start],s.[End],s.USD,s.LKR,s.IncludedTaxPercent,s.Retired
FROM dbo.Room r
LEFT JOIN dbo.AccommodationUnits u ON u.RoomId=r.Id AND u.TenantId=r.TenantId AND u.HotelId=r.HotelId
LEFT JOIN dbo.AccommodationTypes t ON t.Id=u.TypeId AND t.TenantId=u.TenantId AND t.HotelId=u.HotelId
LEFT JOIN dbo.Seasons s ON s.RoomId=r.Id AND (s.TenantId=r.TenantId OR s.TenantId IS NULL AND r.TenantId IS NULL)
 AND (s.HotelId=r.HotelId OR s.HotelId IS NULL AND r.HotelId IS NULL)
ORDER BY r.TenantId,r.HotelId,r.RoomType,r.RoomNo,s.[Start];
SELECT TenantId,HotelId,Code,Version,Closed,ISJSON(Rules) AS ValidJson FROM dbo.RatePlans;
SELECT TenantId,HotelId,COUNT(*) AS UnverifiedAssignments FROM dbo.RoomReservationcs
WHERE Status=1 AND roomPrice<=0 GROUP BY TenantId,HotelId;
SELECT TenantId,HotelId,COUNT(*) AS HeldRows FROM dbo.Holds WHERE ReleasedUtc IS NULL GROUP BY TenantId,HotelId;
SELECT TenantId,HotelId,COUNT(*) AS ExistingRevisions FROM dbo.Revisions GROUP BY TenantId,HotelId;
