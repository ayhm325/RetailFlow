using Microsoft.EntityFrameworkCore;

using RetailFlow.Api.Catalog;
using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Catalog;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests;

/// <summary>
/// SQL Server integration coverage for the database-backed sitemap query boundaries.
/// These tests exercise the AnyAsync overflow probes that serializer-only tests cannot cover.
/// </summary>
public sealed class StorefrontSitemapSqlIntegrationTests : IClassFixture<CatalogSqlTestFixture>
{
    private readonly CatalogSqlTestFixture _fixture;

    public StorefrontSitemapSqlIntegrationTests(CatalogSqlTestFixture fixture) =>
        _fixture = fixture;

    [Fact]
    public async Task ExactStoreUrlBoundary_WithNoAdditionalCatalogRows_IsNotTruncated()
    {
        var store = await SeedStoreAsync();

        try
        {
            await using var db = _fixture.CreateDbContext();
            var result = await StorefrontSeoEndpoints.BuildBoundedSitemapXmlAsync(
                "https://shop.example.test",
                new StorefrontSeoQueryService(db),
                CancellationToken.None,
                maxUrls: 10);

            Assert.Equal(10, result.UrlCount);
            Assert.False(result.Truncated);
            Assert.DoesNotContain("/category/", result.Xml, StringComparison.Ordinal);
            Assert.DoesNotContain("/products/", result.Xml, StringComparison.Ordinal);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task ExactStoreUrlBoundary_WithEligibleCategory_ReportsTruncation()
    {
        var store = await SeedStoreAsync();

        try
        {
            await SeedCategoryAsync(store, "eligible-category");

            await using var db = _fixture.CreateDbContext();
            var result = await StorefrontSeoEndpoints.BuildBoundedSitemapXmlAsync(
                "https://shop.example.test",
                new StorefrontSeoQueryService(db),
                CancellationToken.None,
                maxUrls: 10);

            Assert.Equal(10, result.UrlCount);
            Assert.True(result.Truncated);
            Assert.DoesNotContain("/category/eligible-category", result.Xml, StringComparison.Ordinal);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task ExactCategoryBoundary_WithEligibleProduct_ReportsTruncation()
    {
        var store = await SeedStoreAsync();

        try
        {
            var category = await SeedCategoryAsync(store, "eligible-category");
            var product = await SeedProductAsync(store, category);

            await using var db = _fixture.CreateDbContext();
            var result = await StorefrontSeoEndpoints.BuildBoundedSitemapXmlAsync(
                "https://shop.example.test",
                new StorefrontSeoQueryService(db),
                CancellationToken.None,
                maxUrls: 11);

            Assert.Equal(11, result.UrlCount);
            Assert.True(result.Truncated);
            Assert.Contains("/category/eligible-category", result.Xml, StringComparison.Ordinal);
            Assert.DoesNotContain($"/products/{product.Id}", result.Xml, StringComparison.Ordinal);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task CategoryQueryOverflow_EmitsOnlyAvailableCapacityInStableOrder()
    {
        var store = await SeedStoreAsync();

        try
        {
            await SeedCategoryAsync(store, "alpha-category");
            await SeedCategoryAsync(store, "zeta-category");

            await using var db = _fixture.CreateDbContext();
            var result = await StorefrontSeoEndpoints.BuildBoundedSitemapXmlAsync(
                "https://shop.example.test",
                new StorefrontSeoQueryService(db),
                CancellationToken.None,
                maxUrls: 11);

            Assert.Equal(11, result.UrlCount);
            Assert.True(result.Truncated);
            Assert.Contains("/category/alpha-category", result.Xml, StringComparison.Ordinal);
            Assert.DoesNotContain("/category/zeta-category", result.Xml, StringComparison.Ordinal);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task ProductQueryOverflow_EmitsOnlyAvailableCapacity()
    {
        var store = await SeedStoreAsync();

        try
        {
            var category = await SeedCategoryAsync(store, "products-category");
            var firstId = Guid.Parse("00000000-0000-0000-0000-000000000001");
            var secondId = Guid.Parse("00000000-0000-0000-0000-000000000002");
            await SeedProductAsync(store, category, firstId);
            await SeedProductAsync(store, category, secondId);

            await using var db = _fixture.CreateDbContext();
            var result = await StorefrontSeoEndpoints.BuildBoundedSitemapXmlAsync(
                "https://shop.example.test",
                new StorefrontSeoQueryService(db),
                CancellationToken.None,
                maxUrls: 12);

            Assert.Equal(12, result.UrlCount);
            Assert.True(result.Truncated);
            Assert.Equal(
                1,
                new[] { firstId, secondId }.Count(id =>
                    result.Xml.Contains($"/products/{id}", StringComparison.Ordinal)));
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    private async Task<RetailFlow.Domain.Stores.Store> SeedStoreAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var store = RetailFlow.Domain.Stores.Store.Create(
            Guid.NewGuid(),
            $"Sitemap Store {suffix}",
            $"sitemap-{suffix}",
            StoreType.Physical,
            StoreStatus.Active,
            DateTimeOffset.UtcNow);

        await using var db = _fixture.CreateDbContext();
        var currency = await db.Currencies.SingleAsync(x => x.Code == "JOD");
        var settings = StoreSettings.Create(
            Guid.NewGuid(),
            store,
            currency,
            "Asia/Amman",
            deliveryEnabled: true,
            pickupEnabled: true);

        db.Stores.Add(store);
        db.StoreSettings.Add(settings);
        await db.SaveChangesAsync();
        return store;
    }

    private async Task<Category> SeedCategoryAsync(
        RetailFlow.Domain.Stores.Store store,
        string slug)
    {
        var category = Category.Create(Guid.NewGuid(), store.Id, slug, slug, isActive: true, sortOrder: 1);

        await using var db = _fixture.CreateDbContext();
        db.Categories.Add(category);
        await db.SaveChangesAsync();
        return category;
    }

    private async Task<Product> SeedProductAsync(
        RetailFlow.Domain.Stores.Store store,
        Category category,
        Guid? productId = null)
    {
        await using var db = _fixture.CreateDbContext();
        var settings = await db.StoreSettings.SingleAsync(x => x.StoreId == store.Id);
        var currency = await db.Currencies.SingleAsync(x => x.Code == "JOD");
        var product = Product.Create(
            productId ?? Guid.NewGuid(),
            store.Id,
            category.Id,
            $"Sitemap Product {Guid.NewGuid():N}",
            10m,
            settings,
            currency,
            ProductStatus.Published,
            DateTimeOffset.UtcNow);

        db.Products.Add(product);
        await db.SaveChangesAsync();
        return product;
    }
}
