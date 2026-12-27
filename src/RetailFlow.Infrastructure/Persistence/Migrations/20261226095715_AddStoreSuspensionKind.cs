using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddStoreSuspensionKind : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<short>(
                name: "SuspensionKind",
                table: "Stores",
                type: "smallint",
                nullable: false,
                defaultValue: (short)0);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Stores_SuspensionKind",
                table: "Stores",
                sql: "[SuspensionKind] IN (0, 1, 2, 3)");

            // Preserve historical suspended stores without inferring Temporary vs. Security.
            // StoreStatus.Suspended = 3, StoreSuspensionKind.LegacyUnknown = 3.
            migrationBuilder.Sql(
                "UPDATE [dbo].[Stores] SET [SuspensionKind] = 3 WHERE [Status] = 3 AND [SuspensionKind] = 0;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Stores_SuspensionKind",
                table: "Stores");

            migrationBuilder.DropColumn(
                name: "SuspensionKind",
                table: "Stores");
        }
    }
}
