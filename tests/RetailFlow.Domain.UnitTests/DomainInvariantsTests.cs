using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Fulfillment;
using RetailFlow.Domain.Inventory;
using RetailFlow.Domain.Stores;

namespace RetailFlow.Domain.UnitTests;

public sealed class DomainInvariantsTests
{
    private static readonly Currency Jod = Currency.Create("JOD", "400", 3);
    private static readonly Currency Usd = Currency.Create("USD", "840", 2);

    [Fact]
    public void ProductVariant_CombinationKeyIsUnambiguousAndNormalized()
    {
        var embeddedDelimiters = ProductVariant.BuildCombinationKey([("A", "B|C=D")]);
        var splitOptions = ProductVariant.BuildCombinationKey([("A", "B"), ("C", "D")]);

        Assert.NotEqual(embeddedDelimiters, splitOptions);
        Assert.Equal(
            ProductVariant.BuildCombinationKey([(" Size ", " Large "), ("Color", "Blue")]),
            ProductVariant.BuildCombinationKey([("color", "blue"), ("size", "large")]));
    }

    [Fact]
    public void Store_LifecycleTransitions_EnforceValidStateMachine()
    {
        var store = Store.Create(
            Guid.NewGuid(),
            "Amman Roastery",
            "Amman-Roastery",
            StoreType.Physical,
            StoreStatus.PendingApproval,
            DateTimeOffset.UtcNow);

        Assert.Equal("amman-roastery", store.Slug);
        Assert.False(store.IsPubliclyAccessible);

        store.Approve();
        Assert.Equal(StoreStatus.Active, store.Status);
        Assert.True(store.IsPubliclyAccessible);

        store.Suspend("Temporary review hold.");
        Assert.Equal(StoreStatus.Suspended, store.Status);
        Assert.False(store.IsPubliclyAccessible);

        Assert.Throws<InvalidOperationException>(() => store.Approve());
        store.Reactivate();
        Assert.Equal(StoreStatus.Active, store.Status);

        Assert.Throws<InvalidOperationException>(() => store.Reject("Invalid documents."));
    }

    [Fact]
    public void Store_UpdateBranding_NormalizesAndValidatesName()
    {
        var store = Store.Create(
            Guid.NewGuid(),
            "Old Name",
            "old-name",
            StoreType.OnlineOnly,
            StoreStatus.Active,
            DateTimeOffset.UtcNow);

        store.UpdateBranding(
            "  New Roastery  ",
            " https://cdn.example/logo.png ",
            " #1E293B ",
            " hello@example.com ",
            " +962790000000 ");

        Assert.Equal("New Roastery", store.Name);
        Assert.Equal("https://cdn.example/logo.png", store.LogoUrl);
        Assert.Equal("#1E293B", store.PrimaryColor);
        Assert.Equal("hello@example.com", store.ContactEmail);
        Assert.Equal("+962790000000", store.ContactPhone);

        store.UpdateBranding("New Roastery", "/images/roastery.svg");
        Assert.Equal("/images/roastery.svg", store.LogoUrl);

        Assert.Throws<ArgumentException>(() => store.UpdateBranding("   "));
    }

    [Theory]
    [InlineData("http://cdn.example/logo.png")]
    [InlineData("//cdn.example/logo.png")]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:image/svg+xml,<svg></svg>")]
    [InlineData("https://user:secret@cdn.example/logo.png")]
    [InlineData("/\\cdn.example/logo.png")]
    public void Store_UpdateBranding_RejectsUnsafeLogoUrls(string logoUrl)
    {
        var store = Store.Create(
            Guid.NewGuid(),
            "Roastery",
            "roastery",
            StoreType.OnlineOnly,
            StoreStatus.Active,
            DateTimeOffset.UtcNow);

        Assert.Throws<ArgumentException>(() => store.UpdateBranding("Roastery", logoUrl));
    }

    [Fact]
    public void Store_UpdateBranding_EnforcesLogoUrlStorageLimit()
    {
        var store = Store.Create(
            Guid.NewGuid(),
            "Roastery",
            "roastery",
            StoreType.OnlineOnly,
            StoreStatus.Active,
            DateTimeOffset.UtcNow);
        var maximumLengthLogoUrl = "/" + new string('a', Store.MaxLogoUrlLength - 1);

        store.UpdateBranding("Roastery", maximumLengthLogoUrl);
        Assert.Equal(maximumLengthLogoUrl, store.LogoUrl);

        var oversizedLogoUrl = "/" + new string('a', Store.MaxLogoUrlLength);
        Assert.Throws<ArgumentException>(() => store.UpdateBranding("Roastery", oversizedLogoUrl));
    }

    [Fact]
    public void StoreSettings_OnlineOnly_RejectsPublicAddressAndPickup()
    {
        var onlineStore = Store.Create(
            Guid.NewGuid(),
            "Cloud Shop",
            "cloud-shop",
            StoreType.OnlineOnly,
            StoreStatus.Active,
            DateTimeOffset.UtcNow);

        Assert.Throws<InvalidOperationException>(() => StoreSettings.Create(
            Guid.NewGuid(),
            onlineStore,
            Jod,
            "Asia/Amman",
            deliveryEnabled: true,
            pickupEnabled: false,
            publicAddress: "123 Main St",
            fulfillmentAddress: "Warehouse 4"));

        var settings = StoreSettings.Create(
            Guid.NewGuid(),
            onlineStore,
            Jod,
            "Asia/Amman",
            deliveryEnabled: true,
            pickupEnabled: false,
            publicAddress: null,
            fulfillmentAddress: "Warehouse 4");

        Assert.Null(settings.PublicAddress);
        Assert.Equal("Warehouse 4", settings.FulfillmentAddress);

        Assert.Throws<InvalidOperationException>(() =>
            settings.UpdateAddresses(onlineStore, "123 Main St", "Warehouse 5"));
    }

    [Fact]
    public void Product_UpdateDetails_AndLifecycle_EnforceCurrencyPrecisionAndTransitions()
    {
        var store = Store.Create(
            Guid.NewGuid(),
            "Roastery",
            "roastery",
            StoreType.Physical,
            StoreStatus.Active,
            DateTimeOffset.UtcNow);
        var settings = StoreSettings.Create(
            Guid.NewGuid(),
            store,
            Jod,
            "Asia/Amman",
            deliveryEnabled: true,
            pickupEnabled: true);

        var product = Product.Create(
            Guid.NewGuid(),
            store.Id,
            Guid.NewGuid(),
            "Espresso",
            12.345m,
            settings,
            Jod,
            ProductStatus.Draft,
            DateTimeOffset.UtcNow,
            "Dark roast",
            "ESP-01");

        product.Publish();
        Assert.Equal(ProductStatus.Published, product.Status);

        product.UpdateDetails(
            product.CategoryId,
            "Espresso Reserve",
            15.500m,
            settings,
            Jod,
            "Single origin",
            "ESP-02");

        Assert.Equal("Espresso Reserve", product.Name);
        Assert.Equal(15.500m, product.Price);
        Assert.Equal("ESP-02", product.Sku);

        Assert.Throws<ArgumentException>(() =>
            product.UpdateDetails(product.CategoryId, "Bad Currency", 10.00m, settings, Usd));
        Assert.Throws<ArgumentException>(() =>
            product.UpdateDetails(product.CategoryId, "Bad Precision", 10.1234m, settings, Jod));

        product.Archive();
        Assert.Equal(ProductStatus.Archived, product.Status);

        product.MoveToDraft();
        Assert.Equal(ProductStatus.Draft, product.Status);
    }

    [Fact]
    public void InventoryItem_SetAndAdjustOnHand_EnforceReservedInvariant()
    {
        var item = InventoryItem.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            onHand: 10,
            reserved: 4);

        Assert.Equal(6, item.Available);

        item.SetOnHand(8);
        Assert.Equal(4, item.Available);

        item.AdjustOnHand(-4);
        Assert.Equal(4, item.OnHand);
        Assert.Equal(0, item.Available);

        Assert.Throws<InventoryOnHandBelowReservedException>(() => item.SetOnHand(3));
        Assert.Throws<InventoryOnHandBelowReservedException>(() => item.AdjustOnHand(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => item.SetOnHand(-1));
    }

    [Fact]
    public void DeliveryZone_EnforcesStoreCurrencyPrecisionAndNonNegativeFee()
    {
        var store = Store.Create(
            Guid.NewGuid(),
            "Roastery",
            "roastery",
            StoreType.Physical,
            StoreStatus.Active,
            DateTimeOffset.UtcNow);
        var settings = StoreSettings.Create(
            Guid.NewGuid(),
            store,
            Jod,
            "Asia/Amman",
            deliveryEnabled: true,
            pickupEnabled: true);

        var zone = DeliveryZone.Create(
            Guid.NewGuid(),
            store.Id,
            "  West Amman ",
            2.500m,
            settings,
            Jod,
            DateTimeOffset.UtcNow);

        Assert.Equal("West Amman", zone.Name);
        Assert.Equal("WEST AMMAN", zone.NormalizedName);
        Assert.Equal(2.500m, zone.FlatFee);
        Assert.True(zone.IsEnabled);

        zone.SetEnabled(false);
        Assert.False(zone.IsEnabled);

        zone.UpdateFee(3.250m, settings, Jod);
        Assert.Equal(3.250m, zone.FlatFee);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            zone.UpdateFee(-1.000m, settings, Jod));
        Assert.Throws<ArgumentException>(() =>
            zone.UpdateFee(1.2345m, settings, Jod));
    }

    [Fact]
    public void Store_InvalidRepeatedOrForbiddenLifecycleTransitions_Throw()
    {
        var pending = Store.Create(Guid.NewGuid(), "Pending", "pending", StoreType.OnlineOnly, StoreStatus.PendingApproval, DateTimeOffset.UtcNow);
        Assert.Throws<InvalidOperationException>(() => pending.Suspend("Compliance hold."));

        pending.Reject("Incomplete documents.");
        Assert.Equal(StoreStatus.Rejected, pending.Status);
        Assert.Throws<InvalidOperationException>(() => pending.Approve());
        Assert.Throws<InvalidOperationException>(() => pending.Reject("Already rejected."));

        var active = Store.Create(Guid.NewGuid(), "Active", "active", StoreType.OnlineOnly, StoreStatus.PendingApproval, DateTimeOffset.UtcNow);
        active.Approve();
        Assert.Throws<InvalidOperationException>(() => active.Approve());
    }

    [Fact]
    public void ProductImage_EnforcesHttpHttpsUrlLengthAltTextAndNonNegativeSortOrder()
    {
        var storeId = Guid.NewGuid();
        var productId = Guid.NewGuid();

        var valid = ProductImage.Create(Guid.NewGuid(), storeId, productId, " https://cdn.example/img.jpg ", 0, "  Front view  ");
        Assert.Equal("https://cdn.example/img.jpg", valid.ImageUrl);
        Assert.Equal("Front view", valid.AltText);

        Assert.Throws<ArgumentException>(() => ProductImage.Create(Guid.NewGuid(), storeId, productId, "javascript:alert(1)"));
        Assert.Throws<ArgumentException>(() => ProductImage.Create(Guid.NewGuid(), storeId, productId, "/relative/path.png"));
        Assert.Throws<ArgumentException>(() => ProductImage.Create(Guid.NewGuid(), storeId, productId, "https://cdn.example/" + new string('a', 1000)));
        Assert.Throws<ArgumentException>(() => ProductImage.Create(Guid.NewGuid(), storeId, productId, "https://cdn.example/a.png", 0, new string('b', 251)));
        Assert.Throws<ArgumentOutOfRangeException>(() => ProductImage.Create(Guid.NewGuid(), storeId, productId, "https://cdn.example/a.png", -1));
    }
    [Fact]
    public void CatalogEntities_ValidateStorefrontTaxonomyBrandsAndSpecifications()
    {
        var storeId = Guid.NewGuid();
        var rootId = Guid.NewGuid();
        var root = Category.Create(rootId, storeId, "Motherboards", "motherboards", sortOrder: 10);
        var child = Category.Create(Guid.NewGuid(), storeId, "AMD Motherboards", "amd-motherboards",
            sortOrder: 20, parentCategoryId: root.Id, description: "AMD chipset boards");

        Assert.Equal(root.Id, child.ParentCategoryId);
        Assert.Equal("amd-motherboards", child.Slug);
        Assert.Throws<ArgumentException>(() => Category.Create(Guid.NewGuid(), storeId, "Bad", "bad",
            parentCategoryId: Guid.NewGuid(), imageUrl: "javascript:alert(1)"));
        Assert.Throws<ArgumentOutOfRangeException>(() => Category.Create(Guid.NewGuid(), storeId, "Bad", "bad", sortOrder: -1));

        var brand = Brand.Create(Guid.NewGuid(), storeId, "  ASUS ", " ASUS ",
            "https://cdn.example.com/asus.svg", isActive: true, sortOrder: 10);
        Assert.Equal("ASUS", brand.Name);
        Assert.Equal("asus", brand.Slug);
        Assert.Throws<ArgumentException>(() => Brand.Create(Guid.NewGuid(), storeId, "Bad", "bad", "data:image/svg+xml,x"));
        Assert.Throws<ArgumentOutOfRangeException>(() => Brand.Create(Guid.NewGuid(), storeId, "Bad", "bad", sortOrder: -1));

        var specification = ProductSpecification.Create(Guid.NewGuid(), storeId, Guid.NewGuid(),
            "Processor", "Model", "AMD Ryzen 7 7800X3D", sortOrder: 1);
        Assert.Equal("AMD Ryzen 7 7800X3D", specification.Value);
        Assert.Throws<ArgumentOutOfRangeException>(() => ProductSpecification.Create(Guid.NewGuid(), storeId,
            Guid.NewGuid(), "Processor", "Model", "Ryzen", sortOrder: -1));
    }

    [Fact]
    public void Product_CompareAtPriceMustBeGreaterThanSalePrice()
    {
        var store = Store.Create(Guid.NewGuid(), "Computer Store", "computer-store", StoreType.OnlineOnly,
            StoreStatus.Active, DateTimeOffset.UtcNow);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman",
            deliveryEnabled: true, pickupEnabled: false);
        var product = Product.Create(Guid.NewGuid(), store.Id, Guid.NewGuid(), "Graphics Card", 499.000m,
            settings, Jod, ProductStatus.Draft, DateTimeOffset.UtcNow,
            compareAtPrice: 549.000m, isFeatured: true, warranty: "2 Years");

        Assert.Equal(549.000m, product.CompareAtPrice);
        Assert.True(product.IsFeatured);
        Assert.Equal("2 Years", product.Warranty);
        Assert.Throws<ArgumentOutOfRangeException>(() => Product.Create(Guid.NewGuid(), store.Id, Guid.NewGuid(),
            "Invalid Price", 499.000m, settings, Jod, ProductStatus.Draft, DateTimeOffset.UtcNow,
            compareAtPrice: 499.000m));
    }

    [Fact]
    public void StoreSettings_BadgePolicy_ValidatesBoundsAndDefaults()
    {
        var store = Store.Create(Guid.NewGuid(), "Badge Store", "badge-store", StoreType.OnlineOnly,
            StoreStatus.Active, DateTimeOffset.UtcNow);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman",
            deliveryEnabled: true, pickupEnabled: false);

        Assert.Equal(14, settings.NewProductBadgeDays);
        Assert.Equal(5, settings.MinDiscountBadgePercent);

        settings.UpdateBadgePolicy(0, 10);
        Assert.Equal(0, settings.NewProductBadgeDays);
        Assert.Equal(10, settings.MinDiscountBadgePercent);

        Assert.Throws<ArgumentOutOfRangeException>(() => settings.UpdateBadgePolicy(-1, 5));
        Assert.Throws<ArgumentOutOfRangeException>(() => settings.UpdateBadgePolicy(91, 5));
        Assert.Throws<ArgumentOutOfRangeException>(() => settings.UpdateBadgePolicy(14, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => settings.UpdateBadgePolicy(14, 91));
    }
}
