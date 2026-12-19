-- LocalDB reconciliation, run privately with writes paused on either side of upgrade.
SET NOCOUNT ON;
IF NOT EXISTS (SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId='20261214081500_TypePricing')
    THROW 51000, 'Expected the TypePricing baseline or a later migration.', 1;

SELECT r.TenantId,r.HotelId,r.Id AS ReservationId,r.GuestCount,r.SelectedCurrency,
       r.CheckInDate,r.ExpectedCheckOutDate,r.status,r.validity,
       a.AssignmentRows,a.CurrentRooms,l.ProductId,v.Revisions,
       CASE WHEN r.TenantId IS NULL OR r.HotelId IS NULL THEN 'Unscoped'
            WHEN r.ExpectedCheckOutDate<=r.CheckInDate OR r.GuestCount<1 THEN 'Review dates or party'
            WHEN l.ProductId IS NOT NULL THEN 'Verify linked product and membership'
            WHEN a.CurrentRooms=0 THEN 'Review inactive or missing assignments'
            WHEN a.CurrentRooms>1 THEN 'Unknown distribution - verify manually'
            ELSE 'Verify single unit and historical prices' END AS Review
FROM dbo.Reservations r
OUTER APPLY (SELECT COUNT(*) AssignmentRows,COUNT(CASE WHEN x.Status=1 THEN 1 END) CurrentRooms
             FROM dbo.RoomReservationcs x WHERE x.ResevationId=r.Id AND x.TenantId=r.TenantId AND x.HotelId=r.HotelId) a
OUTER APPLY (SELECT COUNT(*) Revisions FROM dbo.Revisions s
             WHERE s.ReservationId=r.Id AND s.TenantId=r.TenantId AND s.HotelId=r.HotelId) v
LEFT JOIN dbo.LinkedClaims l ON l.ReservationId=r.Id AND l.TenantId=r.TenantId AND l.HotelId=r.HotelId
ORDER BY r.TenantId,r.HotelId,r.Id;

SELECT TenantId,HotelId,SelectedCurrency,COUNT_BIG(*) Stays,SUM(TotalFinalAmount) GrossControl
FROM dbo.Reservations GROUP BY TenantId,HotelId,SelectedCurrency;
SELECT TenantId,HotelId,COUNT_BIG(*) BillLines,SUM(ItemPrice) LinePriceControl
FROM dbo.BillingTransactions GROUP BY TenantId,HotelId;
SELECT TenantId,HotelId,COUNT_BIG(*) Assignments,SUM(roomPrice) AssignmentPriceControl
FROM dbo.RoomReservationcs GROUP BY TenantId,HotelId;
SELECT TenantId,HotelId,COUNT_BIG(*) UnreleasedHoldRows,
    COUNT(CASE WHEN ExpiresUtc>SYSUTCDATETIME() THEN 1 END) ActiveNow
FROM dbo.Holds WHERE ReleasedUtc IS NULL GROUP BY TenantId,HotelId;
SELECT TenantId,HotelId,COUNT_BIG(*) LinkedClaims FROM dbo.LinkedClaims GROUP BY TenantId,HotelId;
IF OBJECT_ID('dbo.CommercialBookings') IS NOT NULL
    EXEC(N'SELECT r.TenantId,r.HotelId,COUNT_BIG(*) ScopedBookings,
      COUNT_BIG(b.BookingId) Mapped,COUNT_BIG(*)-COUNT_BIG(b.BookingId) Missing
      FROM dbo.Reservations r LEFT JOIN dbo.CommercialBookings b
        ON b.TenantId=r.TenantId AND b.HotelId=r.HotelId AND b.ReservationId=r.Id
      WHERE r.TenantId IS NOT NULL AND r.HotelId IS NOT NULL GROUP BY r.TenantId,r.HotelId;

      SELECT b.TenantId,b.HotelId,b.ReservationId,b.Origin,v.RevisionId,v.AllocationEvidence,
             v.PartySize,v.Currency,l.LineId,l.Arrival,l.Departure,l.BookedTypeKey,l.ProductId,
             l.PlanVersion,c.Nights,c.Gross,c.IncludedTax,c.Supplement
      FROM dbo.CommercialBookings b
      LEFT JOIN dbo.CommercialVersions v ON v.TenantId=b.TenantId AND v.HotelId=b.HotelId
          AND v.ReservationId=b.ReservationId
      LEFT JOIN dbo.ReservationLineVersions l ON l.TenantId=v.TenantId AND l.HotelId=v.HotelId
          AND l.ReservationId=v.ReservationId AND l.RevisionId=v.RevisionId
      OUTER APPLY (SELECT COUNT(*) Nights,SUM(n.Gross) Gross,SUM(n.IncludedTax) IncludedTax,
                    SUM(n.Supplement) Supplement FROM dbo.ReservationLineNights n
                    WHERE n.TenantId=l.TenantId AND n.HotelId=l.HotelId AND n.ReservationId=l.ReservationId
                      AND n.RevisionId=l.RevisionId AND n.LineId=l.LineId) c
      ORDER BY b.TenantId,b.HotelId,b.ReservationId,v.RevisionId,l.LineId');

IF OBJECT_ID('dbo.DeskQuotes') IS NOT NULL
    EXEC(N'SELECT TenantId, HotelId, State, COUNT_BIG(*) AS Quotes,
              SUM(CASE WHEN ReservationId IS NOT NULL THEN 1 ELSE 0 END) AS Conversions
           FROM dbo.DeskQuotes GROUP BY TenantId,HotelId,State;
           SELECT TenantId,HotelId,COUNT_BIG(*) AS Policies FROM dbo.DeskPolicies GROUP BY TenantId,HotelId;
           SELECT TenantId,HotelId,Decision,COUNT_BIG(*) AS Decisions FROM dbo.DeskDecisions GROUP BY TenantId,HotelId,Decision;
           SELECT TenantId,HotelId,COUNT_BIG(*) AS ClaimNights FROM dbo.DeskClaims GROUP BY TenantId,HotelId;
           SELECT v.TenantId,v.HotelId,v.ReservationId,v.RevisionId,n.ServiceDate,v.PartySize,
               COUNT(g.Slot) AS Allocated
           FROM dbo.CommercialVersions v JOIN (
               SELECT DISTINCT TenantId,HotelId,ReservationId,RevisionId,ServiceDate FROM dbo.ReservationLineNights
           ) n ON n.TenantId=v.TenantId AND n.HotelId=v.HotelId AND n.ReservationId=v.ReservationId AND n.RevisionId=v.RevisionId
           LEFT JOIN dbo.ReservationGuestNights g ON g.TenantId=n.TenantId AND g.HotelId=n.HotelId AND
             g.ReservationId=n.ReservationId AND g.RevisionId=n.RevisionId AND g.ServiceDate=n.ServiceDate
           WHERE v.AllocationEvidence=''Allocated''
           GROUP BY v.TenantId,v.HotelId,v.ReservationId,v.RevisionId,n.ServiceDate,v.PartySize
           HAVING COUNT(g.Slot)<>v.PartySize;');
