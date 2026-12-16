using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddFinancialLedgerAndSessions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CashReconciliationSessions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SessionReference = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Status = table.Column<byte>(type: "tinyint", nullable: false),
                    CurrencyCode = table.Column<string>(type: "nvarchar(8)", maxLength: 8, nullable: false),
                    ExpectedAmount = table.Column<decimal>(type: "decimal(18,3)", precision: 18, scale: 3, nullable: false),
                    CountedRemittedAmount = table.Column<decimal>(type: "decimal(18,3)", precision: 18, scale: 3, nullable: false),
                    VarianceAmount = table.Column<decimal>(type: "decimal(18,3)", precision: 18, scale: 3, nullable: false),
                    VarianceReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    OpenedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OpenedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ClosedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ClosedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CashReconciliationSessions", x => x.Id);
                    table.CheckConstraint("CK_CashReconciliationSessions_Counted_NonNegative", "[CountedRemittedAmount] >= 0");
                    table.ForeignKey(
                        name: "FK_CashReconciliationSessions_Stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CodCollectionLedgerEntries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EntryType = table.Column<byte>(type: "tinyint", nullable: false),
                    ExpectedAmount = table.Column<decimal>(type: "decimal(18,3)", precision: 18, scale: 3, nullable: false),
                    CollectedAmount = table.Column<decimal>(type: "decimal(18,3)", precision: 18, scale: 3, nullable: false),
                    CurrencyCode = table.Column<string>(type: "nvarchar(8)", maxLength: 8, nullable: false),
                    CollectionReference = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    ParentEntryId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CashSessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ActorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    IdempotencyKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    OccurredAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CodCollectionLedgerEntries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CodCollectionLedgerEntries_CashReconciliationSessions_CashSessionId",
                        column: x => x.CashSessionId,
                        principalTable: "CashReconciliationSessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CodCollectionLedgerEntries_Orders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CodCollectionLedgerEntries_Stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CashReconciliationSessions_StoreId_Status_OpenedAtUtc",
                table: "CashReconciliationSessions",
                columns: new[] { "StoreId", "Status", "OpenedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "UX_CashReconciliationSessions_StoreId_SessionReference",
                table: "CashReconciliationSessions",
                columns: new[] { "StoreId", "SessionReference" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CodCollectionLedger_StoreId_OrderId_OccurredAtUtc",
                table: "CodCollectionLedgerEntries",
                columns: new[] { "StoreId", "OrderId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_CodCollectionLedgerEntries_CashSessionId",
                table: "CodCollectionLedgerEntries",
                column: "CashSessionId");

            migrationBuilder.CreateIndex(
                name: "IX_CodCollectionLedgerEntries_OrderId",
                table: "CodCollectionLedgerEntries",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "UX_CodCollectionLedger_StoreId_CollectionReference",
                table: "CodCollectionLedgerEntries",
                columns: new[] { "StoreId", "CollectionReference" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_CodCollectionLedger_StoreId_IdempotencyKey",
                table: "CodCollectionLedgerEntries",
                columns: new[] { "StoreId", "IdempotencyKey" },
                unique: true,
                filter: "[IdempotencyKey] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CodCollectionLedgerEntries");

            migrationBuilder.DropTable(
                name: "CashReconciliationSessions");
        }
    }
}
