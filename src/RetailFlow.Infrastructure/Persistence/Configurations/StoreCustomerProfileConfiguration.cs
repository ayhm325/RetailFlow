using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Infrastructure.Persistence.Configurations;

internal sealed class StoreCustomerProfileConfiguration : IEntityTypeConfiguration<StoreCustomerProfile>
{
    public void Configure(EntityTypeBuilder<StoreCustomerProfile> builder)
    {
        builder.ToTable("StoreCustomerProfiles");

        builder.HasKey(x => x.Id)
            .HasName("PK_StoreCustomerProfiles");

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.StoreId)
            .IsRequired();

        builder.Property(x => x.AppUserId)
            .IsRequired(false);

        builder.Property(x => x.DisplayName)
            .HasMaxLength(StoreCustomerProfile.MaxDisplayNameLength)
            .IsRequired();

        builder.Property(x => x.Email)
            .HasMaxLength(StoreCustomerProfile.MaxEmailLength);

        builder.Property(x => x.Phone)
            .HasMaxLength(StoreCustomerProfile.MaxPhoneLength);

        builder.Property(x => x.CreatedAtUtc)
            .HasPrecision(3)
            .IsRequired();

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasIndex(x => new { x.StoreId, x.AppUserId })
            .IsUnique()
            .HasFilter("[AppUserId] IS NOT NULL")
            .HasDatabaseName("UX_StoreCustomerProfiles_StoreId_AppUserId");

        builder.HasOne<Store>()
            .WithMany()
            .HasForeignKey(x => x.StoreId)
            .HasConstraintName("FK_StoreCustomerProfiles_Stores_StoreId")
            .OnDelete(DeleteBehavior.Restrict);

        // H22: composite FK ensures non-null AppUserId belongs to exact same StoreId
        // and can never link to a PlatformAdmin (whose StoreIdForForeignKey is sentinel empty GUID).
        builder.HasOne<RetailFlowIdentityUser>()
            .WithMany()
            .HasForeignKey(x => new { x.StoreId, x.AppUserId })
            .HasPrincipalKey(u => new { u.StoreIdForForeignKey, u.Id })
            .HasConstraintName("FK_StoreCustomerProfiles_AspNetUsers_StoreId_AppUserId")
            .OnDelete(DeleteBehavior.Restrict);
    }
}
