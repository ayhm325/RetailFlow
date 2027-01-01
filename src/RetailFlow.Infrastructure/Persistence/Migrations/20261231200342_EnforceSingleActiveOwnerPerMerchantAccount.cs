using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EnforceSingleActiveOwnerPerMerchantAccount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Pre-flight reconciliation checks (zero auto-backfill / zero auto-revoke, per ADR-022).
            // Run scripts/ops/audit-owner-governance-conflicts.sql first to inspect all conflict rows.
            migrationBuilder.Sql("""
                -- 1. Multiple active Owner memberships for one MerchantAccount
                IF EXISTS (
                    SELECT 1
                    FROM [dbo].[MerchantAccountMemberships]
                    WHERE [Role] = 1 AND [Status] = 1
                    GROUP BY [MerchantAccountId]
                    HAVING COUNT(*) > 1
                )
                BEGIN
                    THROW 52122, 'Reconciliation required: duplicate active Owner memberships exist.', 1;
                END;

                -- 2. Active Owner membership without FoundingOwnerMembershipId designation
                IF EXISTS (
                    SELECT 1
                    FROM [dbo].[MerchantAccountMemberships] m
                    INNER JOIN [dbo].[MerchantAccounts] ma ON ma.[Id] = m.[MerchantAccountId]
                    WHERE m.[Role] = 1 AND m.[Status] = 1
                      AND ma.[FoundingOwnerMembershipId] IS NULL
                )
                BEGIN
                    THROW 52122, 'Reconciliation required: active Owner membership exists without FoundingOwnerMembershipId.', 1;
                END;

                -- 3. Active Owner membership does not match FoundingOwnerMembershipId
                IF EXISTS (
                    SELECT 1
                    FROM [dbo].[MerchantAccountMemberships] m
                    INNER JOIN [dbo].[MerchantAccounts] ma ON ma.[Id] = m.[MerchantAccountId]
                    WHERE m.[Role] = 1 AND m.[Status] = 1
                      AND ma.[FoundingOwnerMembershipId] <> m.[Id]
                )
                BEGIN
                    THROW 52122, 'Reconciliation required: active Owner membership mismatches FoundingOwnerMembershipId.', 1;
                END;

                -- 4. Reverse check: FoundingOwnerMembershipId points to missing, non-Owner, or non-Active membership
                IF EXISTS (
                    SELECT 1
                    FROM [dbo].[MerchantAccounts] ma
                    WHERE ma.[FoundingOwnerMembershipId] IS NOT NULL
                      AND NOT EXISTS (
                          SELECT 1
                          FROM [dbo].[MerchantAccountMemberships] m
                          WHERE m.[MerchantAccountId] = ma.[Id]
                            AND m.[Id] = ma.[FoundingOwnerMembershipId]
                            AND m.[Role] = 1
                            AND m.[Status] = 1
                      )
                )
                BEGIN
                    THROW 52122, 'Reconciliation required: invalid FoundingOwnerMembershipId designation.', 1;
                END;
                """);

            migrationBuilder.CreateIndex(
                name: "UX_MerchantAccountMemberships_MerchantAccountId_ActiveOwner",
                table: "MerchantAccountMemberships",
                column: "MerchantAccountId",
                unique: true,
                filter: "[Role] = 1 AND [Status] = 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // B-14: Forward-only migration — never drop the protective filtered unique index on rollback.
            throw new InvalidOperationException(
                "Forward-only migration: dropping UX_MerchantAccountMemberships_MerchantAccountId_ActiveOwner is prohibited.");
        }
    }
}
