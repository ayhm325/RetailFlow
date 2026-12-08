using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WP03_AddMerchantInvitations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_EmailOutboxMessages_Purpose",
                table: "EmailOutboxMessages");

            migrationBuilder.CreateTable(
                name: "MerchantInvitations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IntendedEmail = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    NormalizedEmail = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    Role = table.Column<int>(type: "int", nullable: false),
                    InvitedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Status = table.Column<byte>(type: "tinyint", nullable: false),
                    TokenHash = table.Column<byte[]>(type: "binary(32)", nullable: false),
                    ProtectedDeliveryToken = table.Column<string>(type: "nvarchar(1024)", maxLength: 1024, nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: false),
                    ExpiresAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: false),
                    AcceptedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: true),
                    AcceptedUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RevokedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MerchantInvitations", x => x.Id);
                    table.CheckConstraint("CK_MerchantInvitations_Role", "[Role] = 2");
                    table.CheckConstraint("CK_MerchantInvitations_Status", "[Status] IN (1, 2, 3, 4)");
                    table.CheckConstraint("CK_MerchantInvitations_TokenHash_Len", "DATALENGTH([TokenHash]) = 32");
                    table.ForeignKey(
                        name: "FK_MerchantInvitations_Stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_EmailOutboxMessages_Purpose",
                table: "EmailOutboxMessages",
                sql: "[Purpose] IN (1, 2, 3)");

            migrationBuilder.CreateIndex(
                name: "IX_MerchantInvitations_StoreId_Status",
                table: "MerchantInvitations",
                columns: new[] { "StoreId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_MerchantInvitations_TokenHash",
                table: "MerchantInvitations",
                column: "TokenHash");

            migrationBuilder.CreateIndex(
                name: "UX_MerchantInvitations_StoreId_NormalizedEmail_Pending",
                table: "MerchantInvitations",
                columns: new[] { "StoreId", "NormalizedEmail" },
                unique: true,
                filter: "[Status] = 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MerchantInvitations");

            migrationBuilder.DropCheckConstraint(
                name: "CK_EmailOutboxMessages_Purpose",
                table: "EmailOutboxMessages");

            migrationBuilder.AddCheckConstraint(
                name: "CK_EmailOutboxMessages_Purpose",
                table: "EmailOutboxMessages",
                sql: "[Purpose] IN (1, 2)");
        }
    }
}
