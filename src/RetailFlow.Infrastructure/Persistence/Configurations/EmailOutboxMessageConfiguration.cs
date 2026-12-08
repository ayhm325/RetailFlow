using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace RetailFlow.Infrastructure.Persistence.Configurations;

internal sealed class EmailOutboxMessageConfiguration : IEntityTypeConfiguration<EmailOutboxMessage>
{
    public void Configure(EntityTypeBuilder<EmailOutboxMessage> builder)
    {
        builder.ToTable("EmailOutboxMessages", table =>
        {
            table.HasCheckConstraint(
                "CK_EmailOutboxMessages_Purpose",
                "[Purpose] IN (1, 2, 3)");
            table.HasCheckConstraint(
                "CK_EmailOutboxMessages_Status",
                "[Status] IN (1, 2, 3, 4, 5)");
            table.HasCheckConstraint(
                "CK_EmailOutboxMessages_AttemptCount",
                "[AttemptCount] >= 0");
            table.HasCheckConstraint(
                "CK_EmailOutboxMessages_TerminalAtUtc",
                "(([Status] IN (1, 2) AND [TerminalAtUtc] IS NULL) OR ([Status] IN (3, 4, 5) AND [TerminalAtUtc] IS NOT NULL))");
        });

        builder.HasKey(x => x.Id)
            .HasName("PK_EmailOutboxMessages");

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.UserId)
            .IsRequired();

        builder.Property(x => x.StoreId)
            .IsRequired(false);

        builder.Property(x => x.Purpose)
            .HasConversion<byte>()
            .HasColumnType("tinyint")
            .IsRequired();

        builder.Property(x => x.SecurityStampHash)
            .HasColumnType("binary(32)")
            .IsRequired();

        builder.Property(x => x.Status)
            .HasConversion<byte>()
            .HasColumnType("tinyint")
            .IsRequired();

        builder.Property(x => x.CreatedAtUtc)
            .HasColumnType("datetimeoffset(3)")
            .IsRequired();

        builder.Property(x => x.NextAttemptAtUtc)
            .HasColumnType("datetimeoffset(3)")
            .IsRequired();

        builder.Property(x => x.AttemptCount)
            .IsRequired();

        builder.Property(x => x.ClaimToken)
            .IsRequired(false);

        builder.Property(x => x.LeaseExpiresAtUtc)
            .HasColumnType("datetimeoffset(3)")
            .IsRequired(false);

        builder.Property(x => x.CompletedAtUtc)
            .HasColumnType("datetimeoffset(3)")
            .IsRequired(false);

        builder.Property(x => x.DeadLetteredAtUtc)
            .HasColumnType("datetimeoffset(3)")
            .IsRequired(false);

        builder.Property(x => x.TerminalAtUtc)
            .HasColumnType("datetimeoffset(3)")
            .IsRequired(false);

        builder.Property(x => x.LastFailureCode)
            .HasMaxLength(64)
            .IsRequired(false);

        builder.HasIndex(x => new { x.Status, x.NextAttemptAtUtc })
            .HasDatabaseName("IX_EmailOutboxMessages_Status_NextAttemptAtUtc");

        builder.HasIndex(x => new { x.Status, x.LeaseExpiresAtUtc })
            .HasDatabaseName("IX_EmailOutboxMessages_Status_LeaseExpiresAtUtc");

        builder.HasIndex(x => new { x.Status, x.TerminalAtUtc, x.Id })
            .HasDatabaseName("IX_EmailOutboxMessages_Status_TerminalAtUtc_Id")
            .HasFilter("[Status] IN (3, 4, 5) AND [TerminalAtUtc] IS NOT NULL");
    }
}
