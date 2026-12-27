using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RazorPagesMovie.Data;
namespace RazorPagesMovie.Migrations;

[DbContext(typeof(RazorPagesMovieContext))]
[Migration("20261228090000_StockLedger")]
public sealed class StockLedger : Migration
{
    protected override void Up(MigrationBuilder b)=>b.Sql("""
        CREATE TABLE dbo.StockEvents(
            TenantId uniqueidentifier NOT NULL, HotelId uniqueidentifier NOT NULL,
            Revision int NOT NULL, CommandId uniqueidentifier NOT NULL,
            Payload nvarchar(max) NOT NULL CHECK(ISJSON(Payload)=1),
            PRIMARY KEY(TenantId,HotelId,Revision),
            UNIQUE(TenantId,HotelId,CommandId),
            FOREIGN KEY(TenantId,HotelId) REFERENCES dbo.Hotels(TenantId,Id));
        """);
    protected override void Down(MigrationBuilder b)=>b.Sql("DROP TABLE dbo.StockEvents");
}
