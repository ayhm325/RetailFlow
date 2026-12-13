using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Stores;

namespace RetailFlow.Infrastructure.Persistence.Configurations;

internal sealed class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> builder)
    {
        builder.ToTable("Categories", table =>
            table.HasCheckConstraint("CK_Categories_SortOrder_NonNegative", "[SortOrder] >= 0"));

        builder.HasKey(x => x.Id);

        builder.HasAlternateKey(x => new { x.StoreId, x.Id })
            .HasName("AK_Categories_StoreId_Id");

        builder.Property(x => x.StoreId)
            .IsRequired();

        builder.Property(x => x.ParentCategoryId);

        builder.Property(x => x.NameAr)
            .HasMaxLength(150);

        builder.Property(x => x.Description)
            .HasMaxLength(500);

        builder.Property(x => x.ImageUrl)
            .HasMaxLength(1000);

        builder.Property(x => x.IconKey)
            .HasMaxLength(80);

        builder.Property(x => x.Name)
            .HasMaxLength(150)
            .IsRequired();

        builder.Property(x => x.Slug)
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(x => x.IsActive)
            .IsRequired();

        builder.Property(x => x.SortOrder)
            .IsRequired();

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasOne<Store>()
            .WithMany()
            .HasForeignKey(x => x.StoreId)
            .HasConstraintName("FK_Categories_Stores_StoreId")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.StoreId, x.Slug })
            .IsUnique()
            .HasDatabaseName("UX_Categories_StoreId_Slug");

        builder.HasOne(x => x.ParentCategory)
            .WithMany(x => x.Children)
            .HasForeignKey(x => new { x.StoreId, x.ParentCategoryId })
            .HasPrincipalKey(x => new { x.StoreId, x.Id })
            .HasConstraintName("FK_Categories_Categories_StoreId_ParentCategoryId")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.StoreId, x.ParentCategoryId, x.IsActive, x.SortOrder, x.Id })
            .HasDatabaseName("IX_Categories_StoreId_ParentCategoryId_IsActive_SortOrder_Id");
    }
}
