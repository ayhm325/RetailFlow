using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMerchantAccountFoundingOwnerGovernance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "FoundingOwnerMembershipId",
                table: "MerchantAccounts",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_MerchantAccounts_Id_FoundingOwnerMembershipId",
                table: "MerchantAccounts",
                columns: new[] { "Id", "FoundingOwnerMembershipId" });

            migrationBuilder.AddForeignKey(
                name: "FK_MerchantAccounts_FoundingOwnerMembership",
                table: "MerchantAccounts",
                columns: new[] { "Id", "FoundingOwnerMembershipId" },
                principalTable: "MerchantAccountMemberships",
                principalColumns: new[] { "MerchantAccountId", "Id" },
                onDelete: ReferentialAction.Restrict);

            // Phase 2.2: Validate non-null Founding Owner designation references a same-account active Owner (52120)
            migrationBuilder.Sql("""
                CREATE TRIGGER dbo.TR_MerchantAccounts_ValidateFoundingOwner
                ON dbo.MerchantAccounts
                AFTER INSERT, UPDATE
                AS
                BEGIN
                    SET NOCOUNT ON;
                    IF NOT UPDATE(FoundingOwnerMembershipId)
                    BEGIN
                        RETURN;
                    END;

                    IF EXISTS (
                        SELECT 1
                        FROM inserted i
                        WHERE i.FoundingOwnerMembershipId IS NOT NULL
                          AND NOT EXISTS (
                              SELECT 1
                              FROM dbo.MerchantAccountMemberships m
                              WHERE m.MerchantAccountId = i.Id
                                AND m.Id = i.FoundingOwnerMembershipId
                                AND m.[Role] = 1
                                AND m.[Status] = 1
                          )
                    )
                    BEGIN
                        THROW 52120, 'Founding Owner membership must belong to the same MerchantAccount and have Role=Owner and Status=Active.', 1;
                    END;
                END;
                """);

            // Phase 2.2: Protect designated Founding Owner from demotion, suspension, or revocation (52121)
            migrationBuilder.Sql("""
                CREATE TRIGGER dbo.TR_MerchantAccountMemberships_ProtectFoundingOwner
                ON dbo.MerchantAccountMemberships
                AFTER UPDATE
                AS
                BEGIN
                    SET NOCOUNT ON;
                    IF NOT (UPDATE([Role]) OR UPDATE([Status]))
                    BEGIN
                        RETURN;
                    END;

                    IF EXISTS (
                        SELECT 1
                        FROM inserted i
                        INNER JOIN deleted d ON d.Id = i.Id
                        INNER JOIN dbo.MerchantAccounts ma
                            ON ma.Id = d.MerchantAccountId
                           AND ma.FoundingOwnerMembershipId = d.Id
                        WHERE i.[Role] <> 1
                           OR i.[Status] <> 1
                    )
                    BEGIN
                        THROW 52121, 'Cannot demote, suspend, or revoke the designated Founding Owner membership. Replace Founding Owner first.', 1;
                    END;
                END;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF OBJECT_ID(N'dbo.TR_MerchantAccountMemberships_ProtectFoundingOwner', N'TR') IS NOT NULL
                    DROP TRIGGER dbo.TR_MerchantAccountMemberships_ProtectFoundingOwner;
                IF OBJECT_ID(N'dbo.TR_MerchantAccounts_ValidateFoundingOwner', N'TR') IS NOT NULL
                    DROP TRIGGER dbo.TR_MerchantAccounts_ValidateFoundingOwner;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_MerchantAccounts_FoundingOwnerMembership",
                table: "MerchantAccounts");

            migrationBuilder.DropIndex(
                name: "IX_MerchantAccounts_Id_FoundingOwnerMembershipId",
                table: "MerchantAccounts");

            migrationBuilder.DropColumn(
                name: "FoundingOwnerMembershipId",
                table: "MerchantAccounts");
        }
    }
}
