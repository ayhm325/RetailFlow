using Microsoft.EntityFrameworkCore.Migrations;

namespace RetailFlow.Infrastructure.Persistence.Migrations;

public sealed partial class AddOrderCustomerPhoneForPublicTracking : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "CustomerPhone",
            table: "Orders",
            type: "nvarchar(24)",
            maxLength: 24,
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "CustomerPhone",
            table: "Orders");
    }
}
