using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace RetailFlow.Infrastructure.Persistence.Configurations;

internal sealed class EmailCooldownReservationConfiguration : IEntityTypeConfiguration<EmailCooldownReservation>
{
    public void Configure(EntityTypeBuilder<EmailCooldownReservation> builder)
    {
        builder.ToTable("EmailCooldownReservations", table =>
        {
            table.HasCheckConstraint(
                "CK_EmailCooldownReservations_Scope",
                "[Scope] IN (1, 2)");
            table.HasCheckConstraint(
                "CK_EmailCooldownReservations_Purpose",
                "[Purpose] IN (1, 2)");
        });

        builder.HasKey(x => new { x.Scope, x.Purpose, x.KeyHash })
            .HasName("PK_EmailCooldownReservations");

        builder.Property(x => x.Scope)
            .HasConversion<byte>()
            .HasColumnType("tinyint")
            .IsRequired();

        builder.Property(x => x.Purpose)
            .HasConversion<byte>()
            .HasColumnType("tinyint")
            .IsRequired();

        builder.Property(x => x.KeyHash)
            .HasColumnType("binary(32)")
            .IsRequired();

        builder.Property(x => x.NextAllowedAtUtc)
            .HasColumnType("datetimeoffset(3)")
            .IsRequired();

        builder.HasIndex(x => x.NextAllowedAtUtc)
            .HasDatabaseName("IX_EmailCooldownReservations_NextAllowedAtUtc");
    }
}
