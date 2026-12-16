using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMerchantSavedOrderViews : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MerchantSavedOrderViews",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OwnerUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    NormalizedName = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    DefinitionJson = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    DefinitionVersion = table.Column<int>(type: "int", nullable: false),
                    IsDefault = table.Column<bool>(type: "bit", nullable: false),
                    CreatedUtc = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: false),
                    UpdatedUtc = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MerchantSavedOrderViews", x => x.Id);
                    table.CheckConstraint("CK_MerchantSavedOrderViews_DefinitionVersion_Positive", "[DefinitionVersion] >= 1");
                    table.CheckConstraint("CK_MerchantSavedOrderViews_Name_NotEmpty", "LEN(LTRIM(RTRIM([Name]))) > 0");
                    table.ForeignKey(
                        name: "FK_MerchantSavedOrderViews_AspNetUsers_OwnerUserId",
                        column: x => x.OwnerUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_MerchantSavedOrderViews_Stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MerchantSavedOrderViews_OwnerUserId",
                table: "MerchantSavedOrderViews",
                column: "OwnerUserId");

            migrationBuilder.CreateIndex(
                name: "IX_MerchantSavedOrderViews_StoreId_OwnerUserId_UpdatedUtc",
                table: "MerchantSavedOrderViews",
                columns: new[] { "StoreId", "OwnerUserId", "UpdatedUtc" });

            migrationBuilder.CreateIndex(
                name: "UX_MerchantSavedOrderViews_StoreId_OwnerUserId_Default",
                table: "MerchantSavedOrderViews",
                columns: new[] { "StoreId", "OwnerUserId" },
                unique: true,
                filter: "[IsDefault] = 1");

            migrationBuilder.CreateIndex(
                name: "UX_MerchantSavedOrderViews_StoreId_OwnerUserId_NormalizedName",
                table: "MerchantSavedOrderViews",
                columns: new[] { "StoreId", "OwnerUserId", "NormalizedName" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MerchantSavedOrderViews");
        }
    }
}
