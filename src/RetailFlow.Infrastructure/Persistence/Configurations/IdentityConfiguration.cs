using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Infrastructure.Persistence.Configurations;

internal sealed class RetailFlowIdentityUserConfiguration : IEntityTypeConfiguration<RetailFlowIdentityUser>
{
    public void Configure(EntityTypeBuilder<RetailFlowIdentityUser> builder)
    {
        builder.ToTable("AspNetUsers", table =>
        {
            table.HasCheckConstraint(
                "CK_AspNetUsers_IdentityCategory",
                "[IdentityCategory] IN (1, 2, 3, 4, 5)");
        });

        builder.Property(x => x.StoreId);
        var storeIdForFk = builder.Property(x => x.StoreIdForForeignKey)
            .HasComputedColumnSql(
                "ISNULL([StoreId], CONVERT(uniqueidentifier, '00000000-0000-0000-0000-000000000000'))",
                stored: true)
            .ValueGeneratedOnAdd()
            .IsRequired();
        storeIdForFk.Metadata.SetBeforeSaveBehavior(Microsoft.EntityFrameworkCore.Metadata.PropertySaveBehavior.Ignore);
        storeIdForFk.Metadata.SetAfterSaveBehavior(Microsoft.EntityFrameworkCore.Metadata.PropertySaveBehavior.Ignore);
        builder.Property(x => x.Email).HasMaxLength(256).IsRequired();
        builder.Property(x => x.NormalizedEmail).HasMaxLength(256).IsRequired();
        builder.Property(x => x.DisplayName).HasMaxLength(150).IsRequired();
        builder.Property(x => x.IsActive).IsRequired();
        builder.Property(x => x.IdentityCategory)
            .HasConversion<short>()
            .HasDefaultValue(IdentityCategory.Customer)
            .IsRequired();
        builder.Property(x => x.CreatedAtUtc).HasColumnType("datetimeoffset(3)").IsRequired();
        builder.Property(x => x.MfaEnrollmentStatus).HasConversion<int>().IsRequired();
        builder.Property(x => x.MfaPendingExpiresAtUtc).HasColumnType("datetimeoffset(3)");
        builder.Property(x => x.ProtectedPendingAuthenticatorKey).HasMaxLength(1024);
        builder.Property(x => x.MfaFailedAttempts).IsRequired();
        builder.Property(x => x.MfaLockoutEndUtc).HasColumnType("datetimeoffset(3)");
        builder.Property(x => x.LastUsedTotpTimeStep);

        // Multiple Scoped Identities (ADR-024): same email is allowed across different stores
        // and across distinct IdentityCategories within the same store (e.g., Customer + StoreManager
        // or Customer + StoreStaff as separate UserIds), while remaining unique per (StoreId, IdentityCategory, NormalizedEmail).
        builder.HasIndex(x => new { x.StoreId, x.IdentityCategory, x.NormalizedEmail })
            .IsUnique()
            .HasFilter("[StoreId] IS NOT NULL")
            .HasDatabaseName("UX_AspNetUsers_StoreId_Category_NormalizedEmail");

        builder.HasIndex(x => x.NormalizedEmail)
            .IsUnique()
            .HasFilter("[StoreId] IS NULL")
            .HasDatabaseName("UX_AspNetUsers_Platform_NormalizedEmail");

        builder.HasAlternateKey(x => new { x.StoreIdForForeignKey, x.Id })
            .HasName("AK_AspNetUsers_StoreIdForFk_Id");

        builder.HasOne<Store>()
            .WithMany()
            .HasForeignKey(x => x.StoreId)
            .HasConstraintName("FK_AspNetUsers_Stores_StoreId")
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SessionTicketConfiguration : IEntityTypeConfiguration<SessionTicket>
{
    public void Configure(EntityTypeBuilder<SessionTicket> builder)
    {
        builder.ToTable("SessionTickets");
        builder.HasKey(x => x.Key);
        builder.Property(x => x.Key).HasMaxLength(256).IsRequired();
        builder.Property(x => x.UserId).IsRequired();
        builder.Property(x => x.StoreId);
        builder.Property(x => x.MerchantAccountId);
        builder.Property(x => x.Value).IsRequired();
        builder.Property(x => x.ExpiresAtUtc).HasColumnType("datetimeoffset(3)").IsRequired();
        builder.Property(x => x.LastSeenAtUtc).HasColumnType("datetimeoffset(3)").IsRequired();
        builder.Property(x => x.CreatedAtUtc).HasColumnType("datetimeoffset(3)").IsRequired();
        builder.Property(x => x.AbsoluteExpiresAtUtc).HasColumnType("datetimeoffset(3)").IsRequired();
        builder.Property<byte[]>("RowVersion").IsRowVersion();

        builder.HasIndex(x => x.ExpiresAtUtc)
            .HasDatabaseName("IX_SessionTickets_ExpiresAtUtc");

        builder.HasIndex(x => x.AbsoluteExpiresAtUtc)
            .HasDatabaseName("IX_SessionTickets_AbsoluteExpiresAtUtc");

        builder.HasOne<RetailFlowIdentityUser>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .HasConstraintName("FK_SessionTickets_AspNetUsers_UserId")
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Store>()
            .WithMany()
            .HasForeignKey(x => x.StoreId)
            .HasConstraintName("FK_SessionTickets_Stores_StoreId")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<MerchantAccount>()
            .WithMany()
            .HasForeignKey(x => x.MerchantAccountId)
            .HasConstraintName("FK_SessionTickets_MerchantAccounts_MerchantAccountId")
            .OnDelete(DeleteBehavior.NoAction);
    }
}

internal sealed class MfaChallengeConfiguration : IEntityTypeConfiguration<MfaChallenge>
{
    public void Configure(EntityTypeBuilder<MfaChallenge> builder)
    {
        builder.ToTable("MfaChallenges");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.TokenHash)
            .HasMaxLength(32)
            .IsFixedLength()
            .IsRequired();

        builder.Property(x => x.Purpose)
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.CreatedAtUtc)
            .IsRequired();

        builder.Property(x => x.ExpiresAtUtc)
            .IsRequired();

        builder.HasIndex(x => x.TokenHash)
            .IsUnique()
            .HasDatabaseName("UX_MfaChallenges_TokenHash");

        builder.HasIndex(x => x.ExpiresAtUtc)
            .HasDatabaseName("IX_MfaChallenges_ExpiresAtUtc");

        builder.HasIndex(x => new { x.UserId, x.StoreId })
            .HasDatabaseName("IX_MfaChallenges_UserId_StoreId");

        builder.HasOne<RetailFlowIdentityUser>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .HasConstraintName("FK_MfaChallenges_AspNetUsers_UserId")
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Store>()
            .WithMany()
            .HasForeignKey(x => x.StoreId)
            .HasConstraintName("FK_MfaChallenges_Stores_StoreId")
            .OnDelete(DeleteBehavior.NoAction);
    }
}
