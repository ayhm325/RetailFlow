using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace RetailFlow.Infrastructure.Persistence.Configurations;

internal sealed class EmailSuppressionConfiguration : IEntityTypeConfiguration<EmailSuppression>
{
    public void Configure(EntityTypeBuilder<EmailSuppression> builder)
    {
        builder.ToTable("EmailSuppressions");

        builder.HasKey(x => x.RecipientKeyHash)
            .HasName("PK_EmailSuppressions");

        builder.Property(x => x.RecipientKeyHash)
            .HasColumnType("binary(32)")
            .IsRequired();

        builder.Property(x => x.EventType)
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.MessageId)
            .HasMaxLength(256);

        builder.Property(x => x.Reason)
            .HasMaxLength(512);

        builder.Property(x => x.CreatedAtUtc)
            .HasColumnType("datetimeoffset(3)")
            .IsRequired();

        builder.Property(x => x.UpdatedAtUtc)
            .HasColumnType("datetimeoffset(3)")
            .IsRequired();

        builder.HasIndex(x => x.UpdatedAtUtc)
            .HasDatabaseName("IX_EmailSuppressions_UpdatedAtUtc");
    }
}
