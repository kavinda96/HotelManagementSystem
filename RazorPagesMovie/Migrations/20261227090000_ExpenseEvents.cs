using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RazorPagesMovie.Data;
namespace RazorPagesMovie.Migrations;

[DbContext(typeof(RazorPagesMovieContext))]
[Migration("20261227090000_ExpenseEvents")]
public sealed class ExpenseEvents : Migration
{
    protected override void Up(MigrationBuilder b)=>b.Sql("""
        CREATE TABLE dbo.ExpenseEvents(
          TenantId uniqueidentifier NOT NULL, HotelId uniqueidentifier NOT NULL,
          Seq bigint IDENTITY PRIMARY KEY, CommandId uniqueidentifier NOT NULL,
          Payload nvarchar(max) NOT NULL CHECK(ISJSON(Payload)=1),
          Receipt varbinary(max) NULL CHECK(DATALENGTH(Receipt)<=2097152),
          UNIQUE(TenantId,HotelId,CommandId),
          FOREIGN KEY(TenantId,HotelId) REFERENCES dbo.Hotels(TenantId,Id));
        CREATE INDEX IX_ExpenseTimeline ON dbo.ExpenseEvents(TenantId,HotelId,Seq);
        """);
    protected override void Down(MigrationBuilder b)=>b.Sql("DROP TABLE dbo.ExpenseEvents");
}
