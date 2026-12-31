using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BackfillUserIdentityCategories : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Backfill pre-existing users whose IdentityCategory defaulted to 1 (Customer) in migration #57.
            migrationBuilder.Sql(@"
UPDATE u
SET u.[IdentityCategory] = 5
FROM [dbo].[AspNetUsers] u
INNER JOIN [dbo].[AspNetUserRoles] ur ON ur.[UserId] = u.[Id]
INNER JOIN [dbo].[AspNetRoles] r ON r.[Id] = ur.[RoleId]
WHERE u.[StoreId] IS NULL
  AND r.[NormalizedName] = N'PLATFORMADMIN'
  AND u.[IdentityCategory] <> 5;

UPDATE u
SET u.[IdentityCategory] = 2
FROM [dbo].[AspNetUsers] u
INNER JOIN [dbo].[MerchantAccountMemberships] mam ON mam.[UserId] = u.[Id] AND mam.[Status] = 1
INNER JOIN [dbo].[MerchantAccounts] ma ON ma.[FoundingOwnerMembershipId] = mam.[Id]
WHERE u.[StoreId] IS NULL
  AND u.[IdentityCategory] = 1;

UPDATE u
SET u.[IdentityCategory] = 3
FROM [dbo].[AspNetUsers] u
INNER JOIN [dbo].[MerchantAccountMemberships] mam ON mam.[UserId] = u.[Id] AND mam.[Status] = 1
INNER JOIN [dbo].[StoreMemberships] sm ON sm.[MerchantAccountMembershipId] = mam.[Id] AND sm.[StoreId] = u.[StoreId] AND sm.[Status] = 1 AND sm.[Role] = 1
WHERE u.[StoreId] IS NOT NULL
  AND u.[IdentityCategory] = 1;

UPDATE u
SET u.[IdentityCategory] = 4
FROM [dbo].[AspNetUsers] u
INNER JOIN [dbo].[MerchantAccountMemberships] mam ON mam.[UserId] = u.[Id] AND mam.[Status] = 1
INNER JOIN [dbo].[StoreMemberships] sm ON sm.[MerchantAccountMembershipId] = mam.[Id] AND sm.[StoreId] = u.[StoreId] AND sm.[Status] = 1 AND sm.[Role] = 2
WHERE u.[StoreId] IS NOT NULL
  AND u.[IdentityCategory] = 1;
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Data correction migration; intentionally no-op to avoid reverting existing users back to Customer (1).
        }
    }
}
