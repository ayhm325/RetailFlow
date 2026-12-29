using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using RetailFlow.Domain.Identity;

namespace RetailFlow.Infrastructure.Persistence.Configurations;

internal sealed class LegacyOwnerInvitationProvenanceConfiguration : IEntityTypeConfiguration<LegacyOwnerInvitationProvenance>
{
    public void Configure(EntityTypeBuilder<LegacyOwnerInvitationProvenance> builder)
    {
        builder.ToTable("LegacyOwnerInvitationProvenance");

        builder.HasKey(x => x.InvitationId)
            .HasName("PK_LegacyOwnerInvitationProvenance");

        builder.Property(x => x.InvitationId)
            .ValueGeneratedNever();

        builder.Property(x => x.MigratedAtUtc)
            .HasPrecision(3)
            .IsRequired();

        builder.Property(x => x.MigrationId)
            .HasMaxLength(LegacyOwnerInvitationProvenance.MaxMigrationIdLength)
            .IsRequired();

        builder.HasOne<MerchantInvitation>()
            .WithMany()
            .HasForeignKey(x => x.InvitationId)
            .HasConstraintName("FK_LegacyOwnerInvitationProvenance_MerchantInvitations_InvitationId")
            .OnDelete(DeleteBehavior.Restrict);
    }
}
