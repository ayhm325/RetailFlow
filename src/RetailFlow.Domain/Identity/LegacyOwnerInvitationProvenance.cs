namespace RetailFlow.Domain.Identity;

/// <summary>
/// Read-only migration provenance table (H23). Only <c>retailflow_migrator</c> may insert;
/// <c>retailflow_runtime_role</c> has <c>DENY INSERT, UPDATE, DELETE</c>.
/// </summary>
public sealed class LegacyOwnerInvitationProvenance
{
    public const int MaxMigrationIdLength = 150;

    private LegacyOwnerInvitationProvenance()
    {
        MigrationId = string.Empty;
    }

    public Guid InvitationId { get; private set; }

    public DateTimeOffset MigratedAtUtc { get; private set; }

    public string MigrationId { get; private set; }

    public static LegacyOwnerInvitationProvenance Create(
        Guid invitationId,
        DateTimeOffset migratedAtUtc,
        string migrationId)
    {
        if (invitationId == Guid.Empty)
        {
            throw new ArgumentException("InvitationId cannot be empty.", nameof(invitationId));
        }

        if (string.IsNullOrWhiteSpace(migrationId))
        {
            throw new ArgumentException("MigrationId is required.", nameof(migrationId));
        }

        var trimmed = migrationId.Trim();
        if (trimmed.Length > MaxMigrationIdLength)
        {
            throw new ArgumentException(
                $"MigrationId cannot exceed {MaxMigrationIdLength} characters.",
                nameof(migrationId));
        }

        return new LegacyOwnerInvitationProvenance
        {
            InvitationId = invitationId,
            MigratedAtUtc = migratedAtUtc.ToUniversalTime(),
            MigrationId = trimmed
        };
    }
}
