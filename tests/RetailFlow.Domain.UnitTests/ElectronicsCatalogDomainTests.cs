using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Stores;

namespace RetailFlow.Domain.UnitTests;

public sealed class ElectronicsCatalogDomainTests
{
    private static readonly Currency Jod = Currency.Create("JOD", "400", 3);

    [Fact]
    public void Brand_Create_NormalizesSlugAndOptionalFields()
    {
        var brand = Brand.Create(Guid.NewGuid(), Guid.NewGuid(), "  ASUS  ", "  ASUS ", description: "  Gaming hardware  ");

        Assert.Equal("ASUS", brand.Name);
        Assert.Equal("asus", brand.Slug);
        Assert.Equal("Gaming hardware", brand.Description);
        Assert.Null(brand.LogoUrl);
        Assert.True(brand.IsActive);
    }

    [Fact]
    public void Brand_Create_RejectsMissingTenantAndIdentity()
    {
        Assert.Throws<ArgumentException>(() => Brand.Create(Guid.NewGuid(), Guid.Empty, "ASUS", "asus"));
        Assert.Throws<ArgumentException>(() => Brand.Create(Guid.NewGuid(), Guid.NewGuid(), " ", "asus"));
        Assert.Throws<ArgumentException>(() => Brand.Create(Guid.NewGuid(), Guid.NewGuid(), "ASUS", " "));
        Assert.Throws<ArgumentOutOfRangeException>(() => Brand.Create(Guid.NewGuid(), Guid.NewGuid(), "ASUS", "asus", sortOrder: -1));
    }

    [Fact]
    public void Category_Create_SupportsHierarchyAndRejectsSelfParent()
    {
        var storeId = Guid.NewGuid();
        var parentId = Guid.NewGuid();
        var parent = Category.Create(parentId, storeId, "Accessories", "accessories",
            nameAr: "الإكسسوارات", iconKey: "keyboard");
        var child = Category.Create(Guid.NewGuid(), storeId, "Gaming Mice", "gaming-mice", parentCategoryId: parent.Id);

        Assert.Null(parent.ParentCategoryId);
        Assert.Equal("الإكسسوارات", parent.NameAr);
        Assert.Equal("keyboard", parent.IconKey);
        Assert.Equal(parent.Id, child.ParentCategoryId);
        var invalidId = Guid.NewGuid();
        Assert.Throws<ArgumentException>(() => Category.Create(invalidId, storeId,
            "Invalid", "invalid", parentCategoryId: invalidId));
    }

    [Fact]
    public void Category_Update_RejectsSelfParent()
    {
        var category = Category.Create(Guid.NewGuid(), Guid.NewGuid(), "Accessories", "accessories");
        Assert.Throws<ArgumentException>(() => category.Update("Accessories", "accessories", true, 0,
            parentCategoryId: category.Id));
        Assert.Throws<ArgumentOutOfRangeException>(() => category.Update("Accessories", "accessories", true, -1));
    }

    [Fact]
    public void ProductSpecification_NormalizesFacetKeysAndValues()
    {
        var specification = ProductSpecification.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "Processor", "  CPU   Brand ", "  Intel   Core i7  ", 10);

        Assert.Equal("Processor", specification.GroupName);
        Assert.Equal("CPU Brand", specification.NormalizedName);
        Assert.Equal("INTEL CORE I7", specification.NormalizedValue);
    }

    [Fact]
    public void ProductSpecification_RejectsEmptyValues()
    {
        Assert.Throws<ArgumentException>(() => ProductSpecification.Create(Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), " ", "CPU", "Intel"));
        Assert.Throws<ArgumentException>(() => ProductSpecification.Create(Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), "Processor", " ", "Intel"));
        Assert.Throws<ArgumentException>(() => ProductSpecification.Create(Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), "Processor", "CPU", " "));
        Assert.Throws<ArgumentOutOfRangeException>(() => ProductSpecification.Create(Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), "Processor", "CPU", "Intel", -1));
    }


    [Fact]
    public void Product_Create_AcceptsRegularPriceCompatibilityAlias_WhenItExceedsSalePrice()
    {
        var store = Store.Create(Guid.NewGuid(), "Electronics", "electronics", StoreType.OnlineOnly,
            StoreStatus.Active, DateTimeOffset.UtcNow);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman",
            deliveryEnabled: true, pickupEnabled: false);

        var product = Product.Create(Guid.NewGuid(), store.Id, Guid.NewGuid(), "Gaming GPU", 500m,
            settings, Jod, ProductStatus.Draft, DateTimeOffset.UtcNow, regularPrice: 650m);

        Assert.Equal(650m, product.CompareAtPrice);
    }

    [Fact]
    public void Product_Create_RejectsRegularPriceBelowSalePrice()
    {
        var store = Store.Create(Guid.NewGuid(), "Electronics", "electronics", StoreType.OnlineOnly,
            StoreStatus.Active, DateTimeOffset.UtcNow);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman",
            deliveryEnabled: true, pickupEnabled: false);

        Assert.Throws<ArgumentOutOfRangeException>(() => Product.Create(Guid.NewGuid(), store.Id,
            Guid.NewGuid(), "Gaming GPU", 500m, settings, Jod, ProductStatus.Draft,
            DateTimeOffset.UtcNow, regularPrice: 450m));
    }
}
