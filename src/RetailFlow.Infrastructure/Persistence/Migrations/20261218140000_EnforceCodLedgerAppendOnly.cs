using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailFlow.Infrastructure.Persistence.Migrations;

public partial class EnforceCodLedgerAppendOnly : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE OR ALTER TRIGGER dbo.TR_CodCollectionLedgerEntries_AppendOnly
            ON dbo.CodCollectionLedgerEntries
            AFTER UPDATE, DELETE
            AS
            BEGIN
                -- Check the DML row count before SET NOCOUNT ON; SET option statements reset @@ROWCOUNT.
                IF ROWCOUNT_BIG() = 0
                    RETURN;

                SET NOCOUNT ON;

                -- A MERGE statement can delete rows and update other rows in the same
                -- statement. Detect deleted identities per row instead of relying on
                -- inserted being empty for a pure DELETE statement.
                IF EXISTS
                (
                    SELECT 1
                    FROM deleted AS d
                    WHERE NOT EXISTS
                    (
                        SELECT 1
                        FROM inserted AS i
                        WHERE i.Id = d.Id
                    )
                )
                BEGIN
                    THROW 51030, 'COD ledger entries are append-only and cannot be deleted.', 1;
                END;

                -- A ledger entry may be attached to a cash session exactly once
                -- (NULL -> session ID). All financial/audit facts remain immutable.
                IF EXISTS
                (
                    SELECT 1
                    FROM inserted AS i
                    INNER JOIN deleted AS d ON d.Id = i.Id
                    WHERE
                        (d.CashSessionId IS NOT NULL
                            AND (i.CashSessionId IS NULL OR i.CashSessionId <> d.CashSessionId))
                        OR EXISTS
                        (
                            SELECT
                                d.StoreId, d.OrderId, d.EntryType, d.ExpectedAmount,
                                d.CollectedAmount, d.CurrencyCode, d.CollectionReference,
                                d.ParentEntryId, d.ActorUserId, d.Reason,
                                d.IdempotencyKey, d.OccurredAtUtc
                            EXCEPT
                            SELECT
                                i.StoreId, i.OrderId, i.EntryType, i.ExpectedAmount,
                                i.CollectedAmount, i.CurrencyCode, i.CollectionReference,
                                i.ParentEntryId, i.ActorUserId, i.Reason,
                                i.IdempotencyKey, i.OccurredAtUtc
                        )
                )
                BEGIN
                    THROW 51031, 'COD ledger financial and audit fields are immutable. Only the initial cash-session attachment is permitted.', 1;
                END;
            END;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP TRIGGER IF EXISTS dbo.TR_CodCollectionLedgerEntries_AppendOnly;
            """);
    }
}
