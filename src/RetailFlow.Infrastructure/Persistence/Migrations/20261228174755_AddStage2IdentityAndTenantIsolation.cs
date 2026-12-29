using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddStage2IdentityAndTenantIsolation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_MerchantInvitations_StoreId_NormalizedEmail_Pending",
                table: "MerchantInvitations");

            migrationBuilder.AlterColumn<Guid>(
                name: "StoreId",
                table: "MerchantInvitations",
                type: "uniqueidentifier",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier");

            migrationBuilder.AddColumn<short>(
                name: "InvitationScope",
                table: "MerchantInvitations",
                type: "smallint",
                nullable: true);

            migrationBuilder.AddColumn<short>(
                name: "MerchantAccountRole",
                table: "MerchantInvitations",
                type: "smallint",
                nullable: true);

            migrationBuilder.AddColumn<short>(
                name: "StoreMembershipRole",
                table: "MerchantInvitations",
                type: "smallint",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TargetMerchantAccountId",
                table: "MerchantInvitations",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "StoreIdForForeignKey",
                table: "AspNetUsers",
                type: "uniqueidentifier",
                nullable: false,
                computedColumnSql: "ISNULL([StoreId], CONVERT(uniqueidentifier, '00000000-0000-0000-0000-000000000000'))",
                stored: true);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_AspNetUsers_StoreIdForFk_Id",
                table: "AspNetUsers",
                columns: new[] { "StoreIdForForeignKey", "Id" });

            migrationBuilder.CreateTable(
                name: "LegacyOwnerInvitationProvenance",
                columns: table => new
                {
                    InvitationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MigratedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", precision: 3, nullable: false),
                    MigrationId = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LegacyOwnerInvitationProvenance", x => x.InvitationId);
                    table.ForeignKey(
                        name: "FK_LegacyOwnerInvitationProvenance_MerchantInvitations_InvitationId",
                        column: x => x.InvitationId,
                        principalTable: "MerchantInvitations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MerchantAccountMemberships",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MerchantAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Role = table.Column<short>(type: "smallint", nullable: false),
                    Status = table.Column<short>(type: "smallint", nullable: false),
                    StatusReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    StatusChangedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", precision: 3, nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", precision: 3, nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MerchantAccountMemberships", x => x.Id);
                    table.UniqueConstraint("AK_MerchantAccountMemberships_AccountId_Id", x => new { x.MerchantAccountId, x.Id });
                    table.CheckConstraint("CK_MerchantAccountMemberships_Role", "[Role] IN (1, 2, 3)");
                    table.CheckConstraint("CK_MerchantAccountMemberships_Status", "[Status] IN (1, 2, 3)");
                    table.ForeignKey(
                        name: "FK_MerchantAccountMemberships_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MerchantAccountMemberships_MerchantAccounts_MerchantAccountId",
                        column: x => x.MerchantAccountId,
                        principalTable: "MerchantAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "StoreCustomerProfiles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AppUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DisplayName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Email = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    Phone = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", precision: 3, nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StoreCustomerProfiles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StoreCustomerProfiles_AspNetUsers_StoreId_AppUserId",
                        columns: x => new { x.StoreId, x.AppUserId },
                        principalTable: "AspNetUsers",
                        principalColumns: new[] { "StoreIdForForeignKey", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StoreCustomerProfiles_Stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "StoreMemberships",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MerchantAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MerchantAccountMembershipId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Role = table.Column<short>(type: "smallint", nullable: false),
                    Status = table.Column<short>(type: "smallint", nullable: false),
                    StatusReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    StatusChangedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", precision: 3, nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", precision: 3, nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StoreMemberships", x => x.Id);
                    table.CheckConstraint("CK_StoreMemberships_Role", "[Role] IN (1, 2)");
                    table.CheckConstraint("CK_StoreMemberships_Status", "[Status] IN (1, 2, 3)");
                    table.ForeignKey(
                        name: "FK_StoreMemberships_MerchantAccountMemberships_AccountId_MembershipId",
                        columns: x => new { x.MerchantAccountId, x.MerchantAccountMembershipId },
                        principalTable: "MerchantAccountMemberships",
                        principalColumns: new[] { "MerchantAccountId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StoreMemberships_Stores_AccountId_StoreId",
                        columns: x => new { x.MerchantAccountId, x.StoreId },
                        principalTable: "Stores",
                        principalColumns: new[] { "MerchantAccountId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MembershipAuditLogs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MerchantAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    MerchantAccountMembershipId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    StoreMembershipId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ActorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Action = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    PreviousRole = table.Column<short>(type: "smallint", nullable: true),
                    NewRole = table.Column<short>(type: "smallint", nullable: true),
                    PreviousStatus = table.Column<short>(type: "smallint", nullable: true),
                    NewStatus = table.Column<short>(type: "smallint", nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", precision: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MembershipAuditLogs", x => x.Id);
                    table.CheckConstraint("CK_MembershipAuditLogs_NewStatus", "[NewStatus] IS NULL OR [NewStatus] IN (1, 2, 3)");
                    table.CheckConstraint("CK_MembershipAuditLogs_PreviousStatus", "[PreviousStatus] IS NULL OR [PreviousStatus] IN (1, 2, 3)");
                    table.CheckConstraint("CK_MembershipAuditLogs_TargetNotNull", "[MerchantAccountMembershipId] IS NOT NULL OR [StoreMembershipId] IS NOT NULL");
                    table.ForeignKey(
                        name: "FK_MembershipAuditLogs_AspNetUsers_ActorUserId",
                        column: x => x.ActorUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MembershipAuditLogs_MerchantAccountMemberships_MembershipId",
                        column: x => x.MerchantAccountMembershipId,
                        principalTable: "MerchantAccountMemberships",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MembershipAuditLogs_MerchantAccounts_MerchantAccountId",
                        column: x => x.MerchantAccountId,
                        principalTable: "MerchantAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MembershipAuditLogs_StoreMemberships_StoreMembershipId",
                        column: x => x.StoreMembershipId,
                        principalTable: "StoreMemberships",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MembershipAuditLogs_Stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Stores_Id_NotEmpty",
                table: "Stores",
                sql: "[Id] <> '00000000-0000-0000-0000-000000000000'");

            migrationBuilder.CreateIndex(
                name: "IX_MerchantInvitations_TargetMerchantAccountId_StoreId",
                table: "MerchantInvitations",
                columns: new[] { "TargetMerchantAccountId", "StoreId" });

            migrationBuilder.CreateIndex(
                name: "UX_MerchantInvitations_Account_NormalizedEmail_Pending",
                table: "MerchantInvitations",
                columns: new[] { "TargetMerchantAccountId", "NormalizedEmail" },
                unique: true,
                filter: "[Status] = 1 AND [InvitationScope] = 1 AND [TargetMerchantAccountId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_MerchantInvitations_Store_NormalizedEmail_Pending",
                table: "MerchantInvitations",
                columns: new[] { "StoreId", "NormalizedEmail" },
                unique: true,
                filter: "[Status] = 1 AND [StoreId] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MerchantInvitations_ScopeAndRoles",
                table: "MerchantInvitations",
                sql: "([InvitationScope] IS NULL AND [StoreId] IS NOT NULL AND [MerchantAccountRole] IS NULL AND [StoreMembershipRole] IS NULL) OR ([InvitationScope] IS NOT NULL AND [InvitationScope] = 1 AND [TargetMerchantAccountId] IS NOT NULL AND [StoreId] IS NULL AND [MerchantAccountRole] IS NOT NULL AND [MerchantAccountRole] IN (1, 2, 3) AND [StoreMembershipRole] IS NULL) OR ([InvitationScope] IS NOT NULL AND [InvitationScope] = 2 AND [TargetMerchantAccountId] IS NOT NULL AND [StoreId] IS NOT NULL AND [StoreMembershipRole] IS NOT NULL AND [StoreMembershipRole] IN (1, 2) AND ([MerchantAccountRole] IS NULL OR [MerchantAccountRole] IN (1, 2, 3)))");

            migrationBuilder.CreateIndex(
                name: "IX_MembershipAuditLogs_AccountMembershipId_CreatedAtUtc",
                table: "MembershipAuditLogs",
                columns: new[] { "MerchantAccountMembershipId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_MembershipAuditLogs_ActorUserId",
                table: "MembershipAuditLogs",
                column: "ActorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_MembershipAuditLogs_MerchantAccountId_CreatedAtUtc",
                table: "MembershipAuditLogs",
                columns: new[] { "MerchantAccountId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_MembershipAuditLogs_StoreId",
                table: "MembershipAuditLogs",
                column: "StoreId");

            migrationBuilder.CreateIndex(
                name: "IX_MembershipAuditLogs_StoreMembershipId_CreatedAtUtc",
                table: "MembershipAuditLogs",
                columns: new[] { "StoreMembershipId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_MerchantAccountMemberships_UserId_Status",
                table: "MerchantAccountMemberships",
                columns: new[] { "UserId", "Status" });

            migrationBuilder.CreateIndex(
                name: "UX_MerchantAccountMemberships_MerchantAccountId_UserId",
                table: "MerchantAccountMemberships",
                columns: new[] { "MerchantAccountId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_StoreCustomerProfiles_StoreId_AppUserId",
                table: "StoreCustomerProfiles",
                columns: new[] { "StoreId", "AppUserId" },
                unique: true,
                filter: "[AppUserId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_StoreMemberships_AccountMembershipId_Status",
                table: "StoreMemberships",
                columns: new[] { "MerchantAccountMembershipId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_StoreMemberships_MerchantAccountId_MerchantAccountMembershipId",
                table: "StoreMemberships",
                columns: new[] { "MerchantAccountId", "MerchantAccountMembershipId" });

            migrationBuilder.CreateIndex(
                name: "IX_StoreMemberships_MerchantAccountId_StoreId",
                table: "StoreMemberships",
                columns: new[] { "MerchantAccountId", "StoreId" });

            migrationBuilder.CreateIndex(
                name: "UX_StoreMemberships_StoreId_AccountMembershipId",
                table: "StoreMemberships",
                columns: new[] { "StoreId", "MerchantAccountMembershipId" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_MerchantInvitations_MerchantAccounts_TargetMerchantAccountId",
                table: "MerchantInvitations",
                column: "TargetMerchantAccountId",
                principalTable: "MerchantAccounts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_MerchantInvitations_Stores_TargetMerchantAccountId_StoreId",
                table: "MerchantInvitations",
                columns: new[] { "TargetMerchantAccountId", "StoreId" },
                principalTable: "Stores",
                principalColumns: new[] { "MerchantAccountId", "Id" },
                onDelete: ReferentialAction.Restrict);

            // H23/H18: Idempotent, fail-closed backfill preserving legacy MerchantOwner (Role = 2)
            // invitations as (InvitationScope = Store(2), MerchantAccountRole = Owner(1), StoreMembershipRole = StoreManager(1))
            // with unforgeable provenance rows in dbo.LegacyOwnerInvitationProvenance.
            migrationBuilder.Sql("""
                UPDATE i
                SET
                    i.InvitationScope = 2,
                    i.TargetMerchantAccountId = s.MerchantAccountId,
                    i.MerchantAccountRole = 1,
                    i.StoreMembershipRole = 1
                FROM dbo.MerchantInvitations i
                INNER JOIN dbo.Stores s ON s.Id = i.StoreId
                WHERE i.InvitationScope IS NULL
                  AND i.StoreId IS NOT NULL
                  AND i.[Role] = 2;

                INSERT INTO dbo.LegacyOwnerInvitationProvenance (InvitationId, MigratedAtUtc, MigrationId)
                SELECT
                    i.Id,
                    SYSDATETIMEOFFSET(),
                    N'20261228174755_AddStage2IdentityAndTenantIsolation'
                FROM dbo.MerchantInvitations i
                WHERE i.InvitationScope = 2
                  AND i.MerchantAccountRole = 1
                  AND i.StoreMembershipRole = 1
                  AND i.[Role] = 2
                  AND NOT EXISTS (
                      SELECT 1
                      FROM dbo.LegacyOwnerInvitationProvenance p
                      WHERE p.InvitationId = i.Id
                  );

                IF EXISTS (
                    SELECT 1
                    FROM dbo.MerchantInvitations i
                    WHERE i.InvitationScope IS NULL
                       OR i.TargetMerchantAccountId IS NULL
                       OR (i.InvitationScope = 2
                           AND i.MerchantAccountRole = 1
                           AND i.StoreMembershipRole = 1
                           AND NOT EXISTS (
                               SELECT 1
                               FROM dbo.LegacyOwnerInvitationProvenance p
                               WHERE p.InvitationId = i.Id
                           ))
                )
                BEGIN
                    THROW 52111, 'Stage 2 MerchantInvitations backfill failed closed: unmigrated or unproven rows detected.', 1;
                END;
                """);

            // H11: Identity immutability trigger on MerchantAccountMemberships (52100)
            migrationBuilder.Sql("""
                CREATE TRIGGER dbo.TR_MerchantAccountMemberships_PreventIdentityUpdate
                ON dbo.MerchantAccountMemberships
                AFTER UPDATE
                AS
                BEGIN
                    SET NOCOUNT ON;
                    IF UPDATE(MerchantAccountId) OR UPDATE(UserId)
                    BEGIN
                        IF EXISTS (
                            SELECT 1
                            FROM inserted i
                            INNER JOIN deleted d ON d.Id = i.Id
                            WHERE i.MerchantAccountId <> d.MerchantAccountId
                               OR i.UserId <> d.UserId
                        )
                        BEGIN
                            THROW 52100, 'MerchantAccountMembership ownership columns (MerchantAccountId, UserId) are immutable.', 1;
                        END;
                    END;
                END;
                """);

            // H11: Identity immutability trigger on StoreMemberships (52101)
            migrationBuilder.Sql("""
                CREATE TRIGGER dbo.TR_StoreMemberships_PreventIdentityUpdate
                ON dbo.StoreMemberships
                AFTER UPDATE
                AS
                BEGIN
                    SET NOCOUNT ON;
                    IF UPDATE(MerchantAccountId) OR UPDATE(StoreId) OR UPDATE(MerchantAccountMembershipId)
                    BEGIN
                        IF EXISTS (
                            SELECT 1
                            FROM inserted i
                            INNER JOIN deleted d ON d.Id = i.Id
                            WHERE i.MerchantAccountId <> d.MerchantAccountId
                               OR i.StoreId <> d.StoreId
                               OR i.MerchantAccountMembershipId <> d.MerchantAccountMembershipId
                        )
                        BEGIN
                            THROW 52101, 'StoreMembership ownership columns (MerchantAccountId, StoreId, MerchantAccountMembershipId) are immutable.', 1;
                        END;
                    END;
                END;
                """);

            // H17: Hard-delete prevention trigger on MerchantAccountMemberships (52102)
            migrationBuilder.Sql("""
                CREATE TRIGGER dbo.TR_MerchantAccountMemberships_PreventDelete
                ON dbo.MerchantAccountMemberships
                AFTER DELETE
                AS
                BEGIN
                    SET NOCOUNT ON;
                    IF EXISTS (SELECT 1 FROM deleted)
                    BEGIN
                        THROW 52102, 'Hard deletes from MerchantAccountMemberships are forbidden. Use Revoked status.', 1;
                    END;
                END;
                """);

            // H17: Hard-delete prevention trigger on StoreMemberships (52103)
            migrationBuilder.Sql("""
                CREATE TRIGGER dbo.TR_StoreMemberships_PreventDelete
                ON dbo.StoreMemberships
                AFTER DELETE
                AS
                BEGIN
                    SET NOCOUNT ON;
                    IF EXISTS (SELECT 1 FROM deleted)
                    BEGIN
                        THROW 52103, 'Hard deletes from StoreMemberships are forbidden. Use Revoked status.', 1;
                    END;
                END;
                """);

            // H23: Prevent runtime inserts or updates creating legacy (Scope=2, Owner=1, StoreManager=1) without provenance row (52110)
            migrationBuilder.Sql("""
                CREATE TRIGGER dbo.TR_MerchantInvitations_GuardLegacyOwnerCombo
                ON dbo.MerchantInvitations
                AFTER INSERT, UPDATE
                AS
                BEGIN
                    SET NOCOUNT ON;
                    IF EXISTS (
                        SELECT 1
                        FROM inserted i
                        WHERE i.InvitationScope = 2
                          AND i.MerchantAccountRole = 1
                          AND i.StoreMembershipRole = 1
                          AND NOT EXISTS (
                              SELECT 1
                              FROM dbo.LegacyOwnerInvitationProvenance p
                              WHERE p.InvitationId = i.Id
                          )
                    )
                    BEGIN
                        THROW 52110, 'Legacy Owner+StoreManager invitation combination is forbidden for runtime inserts and updates.', 1;
                    END;
                END;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Fail closed before dropping tables/columns if Account-scope invitations exist.
            migrationBuilder.Sql("""
                IF EXISTS (
                    SELECT 1
                    FROM dbo.MerchantInvitations
                    WHERE [StoreId] IS NULL
                )
                BEGIN
                    THROW 52112, 'Cannot roll back Stage 2 migration while Account-scope MerchantInvitations (StoreId IS NULL) exist.', 1;
                END;
                """);

            migrationBuilder.Sql("""
                IF OBJECT_ID(N'dbo.TR_MerchantInvitations_GuardLegacyOwnerCombo', N'TR') IS NOT NULL
                    DROP TRIGGER dbo.TR_MerchantInvitations_GuardLegacyOwnerCombo;
                IF OBJECT_ID(N'dbo.TR_StoreMemberships_PreventDelete', N'TR') IS NOT NULL
                    DROP TRIGGER dbo.TR_StoreMemberships_PreventDelete;
                IF OBJECT_ID(N'dbo.TR_MerchantAccountMemberships_PreventDelete', N'TR') IS NOT NULL
                    DROP TRIGGER dbo.TR_MerchantAccountMemberships_PreventDelete;
                IF OBJECT_ID(N'dbo.TR_StoreMemberships_PreventIdentityUpdate', N'TR') IS NOT NULL
                    DROP TRIGGER dbo.TR_StoreMemberships_PreventIdentityUpdate;
                IF OBJECT_ID(N'dbo.TR_MerchantAccountMemberships_PreventIdentityUpdate', N'TR') IS NOT NULL
                    DROP TRIGGER dbo.TR_MerchantAccountMemberships_PreventIdentityUpdate;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_MerchantInvitations_MerchantAccounts_TargetMerchantAccountId",
                table: "MerchantInvitations");

            migrationBuilder.DropForeignKey(
                name: "FK_MerchantInvitations_Stores_TargetMerchantAccountId_StoreId",
                table: "MerchantInvitations");

            migrationBuilder.DropTable(
                name: "LegacyOwnerInvitationProvenance");

            migrationBuilder.DropTable(
                name: "MembershipAuditLogs");

            migrationBuilder.DropTable(
                name: "StoreCustomerProfiles");

            migrationBuilder.DropTable(
                name: "StoreMemberships");

            migrationBuilder.DropTable(
                name: "MerchantAccountMemberships");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Stores_Id_NotEmpty",
                table: "Stores");

            migrationBuilder.DropIndex(
                name: "IX_MerchantInvitations_TargetMerchantAccountId_StoreId",
                table: "MerchantInvitations");

            migrationBuilder.DropIndex(
                name: "UX_MerchantInvitations_Account_NormalizedEmail_Pending",
                table: "MerchantInvitations");

            migrationBuilder.DropIndex(
                name: "UX_MerchantInvitations_Store_NormalizedEmail_Pending",
                table: "MerchantInvitations");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MerchantInvitations_ScopeAndRoles",
                table: "MerchantInvitations");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_AspNetUsers_StoreIdForFk_Id",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "StoreIdForForeignKey",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "InvitationScope",
                table: "MerchantInvitations");

            migrationBuilder.DropColumn(
                name: "MerchantAccountRole",
                table: "MerchantInvitations");

            migrationBuilder.DropColumn(
                name: "StoreMembershipRole",
                table: "MerchantInvitations");

            migrationBuilder.DropColumn(
                name: "TargetMerchantAccountId",
                table: "MerchantInvitations");

            migrationBuilder.AlterColumn<Guid>(
                name: "StoreId",
                table: "MerchantInvitations",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "UX_MerchantInvitations_StoreId_NormalizedEmail_Pending",
                table: "MerchantInvitations",
                columns: new[] { "StoreId", "NormalizedEmail" },
                unique: true,
                filter: "[Status] = 1");
        }
    }
}
