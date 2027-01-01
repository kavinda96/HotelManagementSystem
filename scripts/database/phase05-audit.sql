-- Aggregate diagnostics for a disposable LocalDB copy of the Phase 04 schema.
SET NOCOUNT ON;

IF ISNULL(CONVERT(int, SERVERPROPERTY('IsLocalDB')), 0) <> 1
    OR LEFT(DB_NAME(), LEN(N'HotelPhase05Audit_')) <> N'HotelPhase05Audit_'
    THROW 51000, 'Run the audit only on a disposable LocalDB copy named HotelPhase05Audit_*.', 1;

WITH ActiveStays AS (
    SELECT a.Id, a.RoomId, a.ResevationId,
           CONVERT(date, a.CheckInDate) AS Arrival,
           CONVERT(date, a.CheckOutDate) AS Departure
    FROM dbo.RoomReservationcs a
    INNER JOIN dbo.Reservations r ON r.Id = a.ResevationId
    WHERE a.Status = 1 AND r.validity = 1 AND r.status IN (0, 1)
),
ActiveLedger AS (
    SELECT InvoiceNo, SUM(ItemPrice * ItemQty) AS NetAmount
    FROM dbo.BillingTransactions
    WHERE tranStatus = 1
    GROUP BY InvoiceNo
)
SELECT CheckName, FindingCount
FROM (
    SELECT 'Assignments without reservation' AS CheckName, COUNT_BIG(*) AS FindingCount
    FROM dbo.RoomReservationcs a
    WHERE NOT EXISTS (SELECT 1 FROM dbo.Reservations r WHERE r.Id = a.ResevationId)
    UNION ALL
    SELECT 'Assignments without room', COUNT_BIG(*)
    FROM dbo.RoomReservationcs a
    WHERE NOT EXISTS (SELECT 1 FROM dbo.Room m WHERE m.Id = a.RoomId)
    UNION ALL
    SELECT 'Active reservations without active assignment', COUNT_BIG(*)
    FROM dbo.Reservations r
    WHERE r.validity = 1 AND r.status IN (0, 1)
      AND NOT EXISTS (
          SELECT 1 FROM dbo.RoomReservationcs a WHERE a.ResevationId = r.Id AND a.Status = 1
      )
    UNION ALL
    SELECT 'Invalid reservation date intervals', COUNT_BIG(*)
    FROM dbo.Reservations
    WHERE CONVERT(date, ExpectedCheckOutDate) <= CONVERT(date, CheckInDate)
    UNION ALL
    SELECT 'Invalid assignment date intervals', COUNT_BIG(*)
    FROM dbo.RoomReservationcs
    WHERE CONVERT(date, CheckOutDate) <= CONVERT(date, CheckInDate)
    UNION ALL
    SELECT 'Duplicate active reservation-room groups', COUNT_BIG(*)
    FROM (
        SELECT ResevationId, RoomId FROM dbo.RoomReservationcs
        WHERE Status = 1
        GROUP BY ResevationId, RoomId HAVING COUNT_BIG(*) > 1
    ) duplicate
    UNION ALL
    SELECT 'Overlapping active stay pairs', COUNT_BIG(*)
    FROM ActiveStays a
    INNER JOIN ActiveStays b ON b.RoomId = a.RoomId AND b.Id > a.Id AND b.ResevationId <> a.ResevationId
    WHERE a.Arrival < a.Departure AND b.Arrival < b.Departure
      AND a.Arrival < b.Departure AND b.Arrival < a.Departure
    UNION ALL
    SELECT 'Inactive reservations with active assignment', COUNT_BIG(*)
    FROM dbo.Reservations r
    WHERE r.validity IN (2, 3) AND EXISTS (
        SELECT 1 FROM dbo.RoomReservationcs a WHERE a.ResevationId = r.Id AND a.Status = 1
    )
    UNION ALL
    SELECT 'Unexpected reservation status or validity', COUNT_BIG(*)
    FROM dbo.Reservations WHERE status NOT IN (0, 1, 2, 3) OR validity NOT IN (1, 2, 3) OR (validity = 3 AND status <> 2)
    UNION ALL
    SELECT 'Unexpected assignment status', COUNT_BIG(*)
    FROM dbo.RoomReservationcs WHERE Status NOT IN (1, 2)
    UNION ALL
    SELECT 'Billing lines without invoice reference', COUNT_BIG(*)
    FROM dbo.BillingTransactions WHERE InvoiceNo IS NULL
    UNION ALL
    SELECT 'Billing lines with missing reservation', COUNT_BIG(*)
    FROM dbo.BillingTransactions b
    WHERE b.InvoiceNo IS NOT NULL
      AND NOT EXISTS (SELECT 1 FROM dbo.Reservations r WHERE r.Id = b.InvoiceNo)
    UNION ALL
    SELECT 'Finalized net total differs from active ledger', COUNT_BIG(*)
    FROM dbo.Reservations r LEFT JOIN ActiveLedger l ON l.InvoiceNo = r.Id
    WHERE r.validity = 1 AND r.status = 3 AND r.TotalFinalAmount <> COALESCE(l.NetAmount, 0)
    UNION ALL
    SELECT 'Notes without reservation', COUNT_BIG(*)
    FROM dbo.ReservationNotes n
    WHERE NOT EXISTS (SELECT 1 FROM dbo.Reservations r WHERE r.Id = n.ReservationId)
    UNION ALL
    SELECT 'Missing third-party handler references', COUNT_BIG(*)
    FROM dbo.Reservations r
    WHERE r.ThirdPartyHandlerId IS NOT NULL
      AND NOT EXISTS (SELECT 1 FROM dbo.ThirdPartyHandlers h WHERE h.Id = r.ThirdPartyHandlerId)
    UNION ALL
    SELECT 'Duplicate legacy user identifier groups', COUNT_BIG(*)
    FROM (SELECT SecondaryUserId FROM dbo.AspNetUsers GROUP BY SecondaryUserId HAVING COUNT_BIG(*) > 1) duplicate
    UNION ALL
    SELECT 'Missing or ambiguous legacy reservation author', COUNT_BIG(*)
    FROM dbo.Reservations r
    WHERE NULLIF(TRIM(r.UserId), N'') IS NOT NULL
      AND (SELECT COUNT_BIG(*) FROM dbo.AspNetUsers u WHERE u.SecondaryUserId = TRY_CONVERT(int, r.UserId)) <> 1
    UNION ALL
    SELECT 'Missing or ambiguous legacy note author', COUNT_BIG(*)
    FROM dbo.ReservationNotes n
    WHERE (SELECT COUNT_BIG(*) FROM dbo.AspNetUsers u WHERE u.SecondaryUserId = n.AddedUserId) <> 1
    UNION ALL
    SELECT 'Duplicate normalized room number groups', COUNT_BIG(*)
    FROM (SELECT TRIM(RoomNo) AS RoomNumber FROM dbo.Room
          WHERE NULLIF(TRIM(RoomNo), N'') IS NOT NULL
          GROUP BY TRIM(RoomNo) HAVING COUNT_BIG(*) > 1) duplicate
    UNION ALL
    SELECT 'Blank room numbers', COUNT_BIG(*) FROM dbo.Room WHERE NULLIF(TRIM(RoomNo), N'') IS NULL
    UNION ALL
    SELECT 'Duplicate normalized hotel setting key groups', COUNT_BIG(*)
    FROM (SELECT TRIM([Key]) AS SettingKey FROM dbo.SysPara
          GROUP BY TRIM([Key]) HAVING COUNT_BIG(*) > 1) duplicate
) findings
ORDER BY CheckName;
