using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMerchantAccountsAndStoreOwnership : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MerchantAccounts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Status = table.Column<short>(type: "smallint", nullable: false, defaultValue: (short)1),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", precision: 3, nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MerchantAccounts", x => x.Id);
                    table.CheckConstraint("CK_MerchantAccounts_Status", "[Status] IN (1, 2, 3)");
                });

            migrationBuilder.AddColumn<Guid>(
                name: "MerchantAccountId",
                table: "Stores",
                type: "uniqueidentifier",
                nullable: true);

            // Stage 1 additive 1:1 legacy Store -> distinct MerchantAccount backfill.
            // Never merges Stores by name, slug, or email; never reuses Store.Id as MerchantAccount.Id.
            migrationBuilder.Sql(@"
DECLARE @StoreBackfill TABLE (
    StoreId uniqueidentifier NOT NULL PRIMARY KEY,
    MerchantAccountId uniqueidentifier NOT NULL UNIQUE,
    StoreName nvarchar(200) NOT NULL,
    CreatedAtUtc datetimeoffset(3) NOT NULL
);

INSERT INTO @StoreBackfill (StoreId, MerchantAccountId, StoreName, CreatedAtUtc)
SELECT s.Id, NEWID(), s.Name, s.CreatedAtUtc
FROM dbo.Stores AS s
WHERE s.MerchantAccountId IS NULL;

INSERT INTO dbo.MerchantAccounts (Id, Name, Status, CreatedAtUtc)
SELECT b.MerchantAccountId, b.StoreName, CAST(1 AS smallint), b.CreatedAtUtc
FROM @StoreBackfill AS b;

UPDATE s
SET s.MerchantAccountId = b.MerchantAccountId
FROM dbo.Stores AS s
INNER JOIN @StoreBackfill AS b ON b.StoreId = s.Id
WHERE s.MerchantAccountId IS NULL;

IF EXISTS (SELECT 1 FROM dbo.Stores WHERE MerchantAccountId IS NULL)
BEGIN
    THROW 51000, 'Stage 1 backfill failed: one or more Stores remain without a MerchantAccountId.', 1;
END
");

            migrationBuilder.AlterColumn<Guid>(
                name: "MerchantAccountId",
                table: "Stores",
                type: "uniqueidentifier",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Stores_MerchantAccountId_Id",
                table: "Stores",
                columns: new[] { "MerchantAccountId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_Stores_MerchantAccounts_MerchantAccountId",
                table: "Stores",
                column: "MerchantAccountId",
                principalTable: "MerchantAccounts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Stores_MerchantAccounts_MerchantAccountId",
                table: "Stores");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Stores_MerchantAccountId_Id",
                table: "Stores");

            migrationBuilder.DropColumn(
                name: "MerchantAccountId",
                table: "Stores");

            migrationBuilder.DropTable(
                name: "MerchantAccounts");
        }
    }
}
