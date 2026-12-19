using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RazorPagesMovie.Data;

namespace RazorPagesMovie.Migrations;

[DbContext(typeof(RazorPagesMovieContext))]
[Migration("20261218090000_FinancialJournal")]
public sealed class FinancialJournal : Migration
{
    protected override void Up(MigrationBuilder builder)
    {
        builder.Sql("""
        CREATE TABLE dbo.FinancialJournal(
            Id bigint IDENTITY PRIMARY KEY,
            TenantId uniqueidentifier NOT NULL, HotelId uniqueidentifier NOT NULL,
            RequestId uniqueidentifier NOT NULL, Fingerprint char(64) NOT NULL,
            BusinessDate date NOT NULL, RecordedUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME(),
            Actor nvarchar(450) NOT NULL, Kind varchar(24) NOT NULL,
            StayId int NULL, Original bigint NULL, Currency char(3) NOT NULL,
            Rate decimal(18,6) NOT NULL CHECK(Rate>0),
            Memo nvarchar(200) NOT NULL, [Statistics] nvarchar(max) NULL CHECK([Statistics] IS NULL OR ISJSON([Statistics])=1),
            Entries nvarchar(max) NOT NULL CHECK(ISJSON(Entries)=1),
            UNIQUE(TenantId,HotelId,RequestId), UNIQUE(TenantId,HotelId,Id),
            FOREIGN KEY(TenantId,HotelId,Original) REFERENCES dbo.FinancialJournal(TenantId,HotelId,Id),
            FOREIGN KEY(TenantId,HotelId,StayId) REFERENCES dbo.Reservations(TenantId,HotelId,Id),
            CHECK(Currency IN ('USD','LKR'))
        );
        CREATE UNIQUE INDEX UX_FinanceInvoice ON dbo.FinancialJournal(TenantId,HotelId,StayId) WHERE Kind='Invoice';
        CREATE UNIQUE INDEX UX_FinanceClose ON dbo.FinancialJournal(TenantId,HotelId,BusinessDate) WHERE Kind='Close';
        CREATE UNIQUE INDEX UX_FinanceReverse ON dbo.FinancialJournal(TenantId,HotelId,Original) WHERE Kind='Reverse';
        """);
        builder.Sql("""
        CREATE TRIGGER dbo.FinanceImmutable ON dbo.FinancialJournal INSTEAD OF UPDATE, DELETE AS
        BEGIN
            THROW 51000,'Use a compensating journal.',1;
        END
        """);
    }
    protected override void Down(MigrationBuilder builder) =>
        builder.Sql("IF EXISTS(SELECT 1 FROM dbo.FinancialJournal) THROW 51000,'Preserve the financial journal.',1; DROP TABLE dbo.FinancialJournal;");
}
