using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RazorPagesMovie.Data;

namespace RazorPagesMovie.Migrations;

[DbContext(typeof(RazorPagesMovieContext))]
[Migration("20261221090000_StayReceipts")]
public sealed class StayReceipts : Migration
{
    protected override void Up(MigrationBuilder builder)
    {
        builder.Sql("""
        CREATE TABLE dbo.StayReceipts(
            Id bigint IDENTITY PRIMARY KEY,
            TenantId uniqueidentifier NOT NULL, HotelId uniqueidentifier NOT NULL,
            RequestId uniqueidentifier NOT NULL, Fingerprint char(64) NOT NULL,
            BusinessDate date NOT NULL, RecordedUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME(),
            Actor nvarchar(450) NOT NULL, Kind varchar(24) NOT NULL,
            StayId int NOT NULL, Original bigint NULL, Currency char(3) NOT NULL,
            Tender varchar(8) NOT NULL, Amount decimal(18,2) NOT NULL, Memo nvarchar(200) NOT NULL,
            UNIQUE(TenantId,HotelId,RequestId), UNIQUE(TenantId,HotelId,StayId,Currency,Tender,Id),
            FOREIGN KEY(TenantId,HotelId,StayId,Currency,Tender,Original)
                REFERENCES dbo.StayReceipts(TenantId,HotelId,StayId,Currency,Tender,Id),
            FOREIGN KEY(TenantId,HotelId,StayId) REFERENCES dbo.Reservations(TenantId,HotelId,Id),
            CHECK(Currency IN ('USD','LKR') AND Tender IN ('Cash','Card','Bank')),
            CHECK((Kind IN ('Pay','Deposit') AND Original IS NULL AND Amount>0)
               OR (Kind IN ('Refund','RefundDeposit') AND Original IS NOT NULL AND Amount<0))
        );
        """);
        builder.Sql("""
        CREATE TRIGGER dbo.ReceiptImmutable ON dbo.StayReceipts INSTEAD OF UPDATE, DELETE AS
        BEGIN
            THROW 51000,'Record a linked refund instead.',1;
        END
        """);
    }
    protected override void Down(MigrationBuilder builder) =>
        builder.Sql("IF EXISTS(SELECT 1 FROM dbo.StayReceipts) THROW 51000,'Preserve payment history.',1; DROP TABLE dbo.StayReceipts;");
}
