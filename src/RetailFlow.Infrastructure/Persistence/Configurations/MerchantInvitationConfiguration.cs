using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;

namespace RetailFlow.Infrastructure.Persistence.Configurations;

internal sealed class MerchantInvitationConfiguration : IEntityTypeConfiguration<MerchantInvitation>
{
    public void Configure(EntityTypeBuilder<MerchantInvitation> builder)
    {
        builder.ToTable("MerchantInvitations", table =>
        {
            table.HasCheckConstraint(
                "CK_MerchantInvitations_Status",
                "[Status] IN (1, 2, 3, 4)");
            table.HasCheckConstraint(
                "CK_MerchantInvitations_Role",
                "[Role] = 2");
            table.HasCheckConstraint(
                "CK_MerchantInvitations_TokenHash_Len",
                "DATALENGTH([TokenHash]) = 32");
        });

        builder.HasKey(x => x.Id)
            .HasName("PK_MerchantInvitations");

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.StoreId)
            .IsRequired();

        builder.Property(x => x.IntendedEmail)
            .HasMaxLength(256)
            .IsRequired();

        builder.Property(x => x.NormalizedEmail)
            .HasMaxLength(256)
            .IsRequired();

        builder.Property(x => x.Role)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(x => x.InvitedByUserId)
            .IsRequired();

        builder.Property(x => x.Status)
            .HasConversion<byte>()
            .HasColumnType("tinyint")
            .IsRequired();

        builder.Property(x => x.TokenHash)
            .HasColumnType("binary(32)")
            .IsRequired();

        builder.Property(x => x.ProtectedDeliveryToken)
            .HasMaxLength(1024)
            .IsRequired(false);

        builder.Property(x => x.CreatedAtUtc)
            .HasColumnType("datetimeoffset(3)")
            .IsRequired();

        builder.Property(x => x.ExpiresAtUtc)
            .HasColumnType("datetimeoffset(3)")
            .IsRequired();

        builder.Property(x => x.AcceptedAtUtc)
            .HasColumnType("datetimeoffset(3)")
            .IsRequired(false);

        builder.Property(x => x.AcceptedUserId)
            .IsRequired(false);

        builder.Property(x => x.RevokedAtUtc)
            .HasColumnType("datetimeoffset(3)")
            .IsRequired(false);

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasIndex(x => new { x.StoreId, x.NormalizedEmail })
            .IsUnique()
            .HasFilter("[Status] = 1")
            .HasDatabaseName("UX_MerchantInvitations_StoreId_NormalizedEmail_Pending");

        builder.HasIndex(x => x.TokenHash)
            .HasDatabaseName("IX_MerchantInvitations_TokenHash");

        builder.HasIndex(x => new { x.StoreId, x.Status })
            .HasDatabaseName("IX_MerchantInvitations_StoreId_Status");

        builder.HasOne<Store>()
            .WithMany()
            .HasForeignKey(x => x.StoreId)
            .HasConstraintName("FK_MerchantInvitations_Stores_StoreId")
            .OnDelete(DeleteBehavior.Restrict);
    }
}
