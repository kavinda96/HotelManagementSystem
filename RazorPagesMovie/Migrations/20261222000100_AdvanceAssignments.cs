using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RazorPagesMovie.Data;
namespace RazorPagesMovie.Migrations;

[DbContext(typeof(RazorPagesMovieContext))]
[Migration("20261223090000_AdvanceAssignments")]
public sealed class AdvanceAssignments : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE dbo.AdvanceAssignments (
                TenantId uniqueidentifier NOT NULL, HotelId uniqueidentifier NOT NULL,
                ReceiptId bigint NOT NULL, SourceStay int NOT NULL, TargetStay int NOT NULL,
                Actor nvarchar(450) NOT NULL, RequestId uniqueidentifier NOT NULL,
                RecordedUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME(),
                PRIMARY KEY(TenantId,HotelId,ReceiptId), UNIQUE(TenantId,HotelId,RequestId),
                FOREIGN KEY(TenantId,HotelId,SourceStay) REFERENCES dbo.Reservations(TenantId,HotelId,Id),
                FOREIGN KEY(TenantId,HotelId,TargetStay) REFERENCES dbo.Reservations(TenantId,HotelId,Id),
                FOREIGN KEY(ReceiptId) REFERENCES dbo.StayReceipts(Id),
                CHECK(SourceStay<>TargetStay)
            );
            CREATE INDEX IX_AdvanceAssignments_Target ON dbo.AdvanceAssignments(TenantId,HotelId,TargetStay);
            """);
        migrationBuilder.Sql("""
            CREATE VIEW dbo.EffectiveStayReceipts AS
            SELECT p.TenantId,p.HotelId,COALESCE(m.TargetStay,p.StayId) AS StayId,p.Id,p.Original,p.RequestId,p.Fingerprint,p.Currency,p.Tender,p.Kind,
                p.Amount,p.RecordedUtc,p.Memo,p.Actor
            FROM dbo.StayReceipts p
            LEFT JOIN dbo.AdvanceAssignments m ON m.TenantId=p.TenantId AND m.HotelId=p.HotelId
                AND m.SourceStay=p.StayId AND m.ReceiptId=p.Original
            UNION ALL
            SELECT p.TenantId,p.HotelId,a.SourceStay,-p.Id,p.Id,a.RequestId,p.Fingerprint,p.Currency,'Credit','MoveDeposit',
                -p.Amount,a.RecordedUtc,'',a.Actor
            FROM dbo.AdvanceAssignments a JOIN dbo.StayReceipts p
            ON p.TenantId=a.TenantId AND p.HotelId=a.HotelId AND p.Id=a.ReceiptId AND p.StayId=a.SourceStay
            UNION ALL
            SELECT p.TenantId,p.HotelId,a.TargetStay,p.Id,NULL,a.RequestId,p.Fingerprint,p.Currency,p.Tender,'ReceiveDeposit',
                p.Amount,a.RecordedUtc,'',a.Actor
            FROM dbo.AdvanceAssignments a JOIN dbo.StayReceipts p
            ON p.TenantId=a.TenantId AND p.HotelId=a.HotelId AND p.Id=a.ReceiptId AND p.StayId=a.SourceStay
            """);
    }
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF EXISTS(SELECT 1 FROM dbo.AdvanceAssignments) THROW 51000,'Transfers exist. Preserve their history.',1;
            DROP VIEW dbo.EffectiveStayReceipts;
            DROP TABLE dbo.AdvanceAssignments;
            """);
    }
}
