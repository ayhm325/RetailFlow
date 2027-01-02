using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

using RetailFlow.Api.Hosting;
using RetailFlow.Api.IntegrationTests.Helpers;
using RetailFlow.Application.Catalog;
using RetailFlow.Application.Common;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Fulfillment;
using RetailFlow.Domain.Inventory;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Catalog;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests;

public sealed class PublicStoreCatalogIntegrationTests : IClassFixture<CatalogSqlTestFixture>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly Currency Usd = Currency.Create("USD", "840", 2);
    private static readonly Currency Eur = Currency.Create("EUR", "978", 2);
    private static readonly Currency Jod = Currency.Create("JOD", "400", 3);
    private static readonly Currency Kwd = Currency.Create("KWD", "414", 3);
    private static readonly Currency Sar = Currency.Create("SAR", "682", 2);
    private static readonly Currency Jpy = Currency.Create("JPY", "392", 0);

    private readonly CatalogSqlTestFixture _fixture;

    public PublicStoreCatalogIntegrationTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task ActiveStore_ReturnsCategoriesAndProducts()
    {
        var suffix = NewSuffix();
        var (store, settings) = CreateStoreWithSettings($"Active Store {suffix}", $"active-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, Usd);
        var category = Category.Create(Guid.NewGuid(), store.Id, "Electronics", $"electronics-{suffix}", isActive: true, sortOrder: 1);
        var product = Product.Create(Guid.NewGuid(), store.Id, category.Id, "Wireless Mouse", 29.99m, settings, Usd, ProductStatus.Published, DateTimeOffset.UtcNow, description: "Ergonomic wireless mouse", sku: $"SKU-{suffix}-1");
        var image = ProductImage.Create(Guid.NewGuid(), store.Id, product.Id, "https://cdn.example.com/mouse.png", sortOrder: 0, altText: "Wireless Mouse");
        var inventory = InventoryItem.Create(Guid.NewGuid(), store.Id, product.Id, onHand: 12, reserved: 2);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            db.Categories.Add(category);
            db.Products.Add(product);
            db.ProductImages.Add(image);
            db.InventoryItems.Add(inventory);
            await db.SaveChangesAsync();
        }

        try
        {
            using var client = _fixture.CreateHttpsClient();

            using var catResponse = await client.GetAsync($"/api/stores/{store.Slug}/catalog/categories");
            Assert.Equal(HttpStatusCode.OK, catResponse.StatusCode);
            var catPayload = await catResponse.Content.ReadFromJsonAsync<CatalogCategoriesResponse>(JsonOptions);
            Assert.NotNull(catPayload);
            Assert.Equal(store.Name, catPayload.StoreName);
            Assert.Equal(store.Slug, catPayload.StoreSlug);
            Assert.Single(catPayload.Categories);
            Assert.Equal(category.Id, catPayload.Categories[0].Id);

            using var listResponse = await client.GetAsync($"/api/stores/{store.Slug}/catalog/products");
            Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
            var listPayload = await listResponse.Content.ReadFromJsonAsync<CatalogProductsResponse>(JsonOptions);
            Assert.NotNull(listPayload);
            Assert.Equal(1, listPayload.TotalCount);
            var summary = Assert.Single(listPayload.Items);
            Assert.Equal(product.Id, summary.Id);
            Assert.Equal("USD", summary.CurrencyCode);
            Assert.Equal("https://cdn.example.com/mouse.png", summary.PrimaryImageUrl);
            Assert.True(summary.IsAvailable);

            using var detailResponse = await client.GetAsync($"/api/stores/{store.Slug}/catalog/products/{product.Id}");
            Assert.Equal(HttpStatusCode.OK, detailResponse.StatusCode);
            var detailPayload = await detailResponse.Content.ReadFromJsonAsync<CatalogProductDetailsDto>(JsonOptions);
            Assert.NotNull(detailPayload);
            Assert.Equal(product.Id, detailPayload.Id);
            Assert.Equal("USD", detailPayload.CurrencyCode);
            Assert.True(detailPayload.IsAvailable);
            Assert.Single(detailPayload.Images);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task CustomerSavedProducts_ConcurrentMerges_RespectOwnerQuotaAndAreIdempotent()
    {
        var suffix = NewSuffix();
        var (store, settings) = CreateStoreWithSettings(
            $"Saved Products Store {suffix}",
            $"saved-products-{suffix}",
            StoreType.OnlineOnly,
            StoreStatus.Active,
            Jod);
        var category = Category.Create(
            Guid.NewGuid(),
            store.Id,
            "Saved Products",
            $"saved-products-cat-{suffix}",
            isActive: true,
            sortOrder: 1);
        var products = Enumerable.Range(0, 103)
            .Select(index => Product.Create(
                Guid.NewGuid(),
                store.Id,
                category.Id,
                $"Saved Product {index}",
                5m + index,
                settings,
                Jod,
                ProductStatus.Published,
                DateTimeOffset.UtcNow,
                sku: $"SAVED-{suffix}-{index}"))
            .ToArray();
        var customerId = Guid.NewGuid();
        var duplicateCustomerId = Guid.NewGuid();

        try
        {
            await using (var seedDb = _fixture.CreateDbContext())
            {
                seedDb.Stores.Add(store);
                seedDb.StoreSettings.Add(settings);
                seedDb.Categories.Add(category);
                seedDb.Products.AddRange(products);
                seedDb.CustomerSavedProducts.AddRange(products
                    .Take(99)
                    .Select((product, index) => CustomerSavedProduct.Create(
                        store.Id,
                        customerId,
                        product.Id,
                        DateTimeOffset.UtcNow.AddSeconds(-index))));
                await seedDb.SaveChangesAsync();
            }

            var storeContext = new StoreRequestContext(
                store.Id,
                store.Name,
                store.Slug,
                store.StoreType,
                settings.CurrencyCode,
                store.MerchantAccountId,
                MerchantAccountStatus.Active);

            async Task<IReadOnlyList<CatalogProductSummaryDto>> MergeAsync(
                Guid targetCustomerId,
                IReadOnlyList<Guid> ids)
            {
                await using var db = _fixture.CreateDbContext();
                var service = new CustomerSavedProductService(db, TimeProvider.System);
                return await service.MergeSavedProductsAsync(
                    storeContext,
                    targetCustomerId,
                    ids,
                    CancellationToken.None);
            }

            var quotaRace = await Task.WhenAll(
                MergeAsync(customerId, [products[99].Id, products[100].Id]),
                MergeAsync(customerId, [products[101].Id, products[102].Id]));

            await using (var verifyDb = _fixture.CreateDbContext())
            {
                var savedIds = await verifyDb.CustomerSavedProducts
                    .AsNoTracking()
                    .Where(item => item.StoreId == store.Id && item.CustomerId == customerId)
                    .Select(item => item.ProductId)
                    .ToListAsync();

                Assert.Equal(100, savedIds.Count);
                Assert.Single(savedIds.Intersect(products.Skip(99).Select(product => product.Id)));
                Assert.All(quotaRace, result => Assert.Equal(100, result.Count));
            }

            var duplicateSave = await Task.WhenAll(
                MergeAsync(duplicateCustomerId, [products[102].Id]),
                MergeAsync(duplicateCustomerId, [products[102].Id]));

            await using (var verifyDb = _fixture.CreateDbContext())
            {
                var duplicateRows = await verifyDb.CustomerSavedProducts
                    .AsNoTracking()
                    .CountAsync(item =>
                        item.StoreId == store.Id &&
                        item.CustomerId == duplicateCustomerId &&
                        item.ProductId == products[102].Id);
                Assert.Equal(1, duplicateRows);
                Assert.All(duplicateSave, result => Assert.Single(result));
            }
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task StorefrontCatalog_ReturnsNestedCategoriesBrandsDiscountsAndSpecifications()
    {
        var suffix = NewSuffix();
        var (store, settings) = CreateStoreWithSettings($"Hardware Store {suffix}", $"hardware-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, Jod);
        var motherboards = Category.Create(Guid.NewGuid(), store.Id, "Motherboards", $"motherboards-{suffix}", true, 10);
        var amdBoards = Category.Create(Guid.NewGuid(), store.Id, "AMD Motherboards", $"amd-motherboards-{suffix}", true, 10,
            parentCategoryId: motherboards.Id);
        var brand = Brand.Create(Guid.NewGuid(), store.Id, "ASUS", $"asus-{suffix}", "https://cdn.example.com/asus.svg");
        var product = Product.Create(Guid.NewGuid(), store.Id, amdBoards.Id, "ASUS TUF B650-PLUS", 179.000m,
            settings, Jod, ProductStatus.Published, DateTimeOffset.UtcNow,
            description: "AMD B650 ATX motherboard", sku: $"ASUS-{suffix}", brandId: brand.Id,
            compareAtPrice: 219.000m, isFeatured: true, warranty: "2 years");
        var inventory = InventoryItem.Create(Guid.NewGuid(), store.Id, product.Id, onHand: 8, reserved: 1);
        var image = ProductImage.Create(Guid.NewGuid(), store.Id, product.Id,
            "https://cdn.example.com/asus-b650.webp", sortOrder: 0, altText: "ASUS TUF B650-PLUS");
        var specification = ProductSpecification.Create(Guid.NewGuid(), store.Id, product.Id,
            "Processor Compatibility", "Socket", "AM5", 1);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            db.Categories.AddRange(motherboards, amdBoards);
            db.Brands.Add(brand);
            db.Products.Add(product);
            db.InventoryItems.Add(inventory);
            db.ProductImages.Add(image);
            db.ProductSpecifications.Add(specification);
            await db.SaveChangesAsync();
        }

        try
        {
            using var client = _fixture.CreateHttpsClient();
            var categories = await client.GetFromJsonAsync<CatalogCategoriesResponse>(
                $"/api/stores/{store.Slug}/catalog/categories", JsonOptions);
            Assert.NotNull(categories);
            Assert.Equal(amdBoards.Id, Assert.Single(categories!.Categories, item => item.Id == amdBoards.Id).Id);
            Assert.Equal(motherboards.Id, categories.Categories.Single(item => item.Id == amdBoards.Id).ParentCategoryId);
            Assert.Equal(1, categories.Categories.Single(item => item.Id == motherboards.Id).ProductCount);
            Assert.Equal(1, categories.Categories.Single(item => item.Id == amdBoards.Id).ProductCount);
            Assert.Equal(image.ImageUrl,
                categories.Categories.Single(item => item.Id == motherboards.Id).FeaturedProductImageUrl);
            Assert.Equal(image.ImageUrl,
                categories.Categories.Single(item => item.Id == amdBoards.Id).FeaturedProductImageUrl);

            var brands = await client.GetFromJsonAsync<IReadOnlyList<StoreBrandDto>>(
                $"/api/stores/{store.Slug}/catalog/brands", JsonOptions);
            Assert.NotNull(brands);
            Assert.Equal(brand.Id, Assert.Single(brands!).Id);

            var products = await client.GetFromJsonAsync<CatalogProductsResponse>(
                $"/api/stores/{store.Slug}/catalog/products?categorySlug={motherboards.Slug}&manufacturer={brand.Slug}&onSale=true&featuredOnly=true",
                JsonOptions);
            Assert.NotNull(products);
            var summary = Assert.Single(products!.Items);
            Assert.Equal(product.Id, summary.Id);
            Assert.Equal(brand.Name, summary.BrandName);
            Assert.Equal(219.000m, summary.RegularPrice);
            Assert.True(summary.IsFeatured);

            var filters = await client.GetFromJsonAsync<CatalogFilterFacetsDto>(
                $"/api/stores/{store.Slug}/catalog/filters?categorySlug={motherboards.Slug}", JsonOptions);
            Assert.NotNull(filters);
            Assert.Equal(179.000m, filters!.PriceRange.Min);
            Assert.Contains(filters.Manufacturers, item => item.Value == brand.Slug);
            Assert.DoesNotContain(filters.CpuBrands, item => item.Value == "AM5");

            var details = await client.GetFromJsonAsync<CatalogProductDetailsDto>(
                $"/api/stores/{store.Slug}/catalog/products/{product.Id}", JsonOptions);
            Assert.NotNull(details);
            Assert.Equal("2 years", details!.Warranty);
            Assert.Contains(details.SpecificationGroups!, group =>
                group.Title == "Processor Compatibility" && group.Items.Any(item => item.Label == "Socket" && item.Value == "AM5"));
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task PublicCatalog_HidesActiveChildWhenAncestorIsInactive()
    {
        var suffix = NewSuffix();
        var (store, settings) = CreateStoreWithSettings($"Nested Store {suffix}", $"nested-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, Jod);
        var inactiveParent = Category.Create(Guid.NewGuid(), store.Id, "Accessories", $"accessories-{suffix}", false, 1);
        var activeChild = Category.Create(Guid.NewGuid(), store.Id, "Gaming Mice", $"gaming-mice-{suffix}", true, 1,
            parentCategoryId: inactiveParent.Id);
        var brand = Brand.Create(Guid.NewGuid(), store.Id, "Logitech", $"logitech-{suffix}");
        var product = Product.Create(Guid.NewGuid(), store.Id, activeChild.Id, "Gaming Mouse", 25.000m,
            settings, Jod, ProductStatus.Published, DateTimeOffset.UtcNow, brandId: brand.Id);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            db.Categories.AddRange(inactiveParent, activeChild);
            db.Brands.Add(brand);
            db.Products.Add(product);
            await db.SaveChangesAsync();
        }

        try
        {
            using var client = _fixture.CreateHttpsClient();
            var categories = await client.GetFromJsonAsync<CatalogCategoriesResponse>(
                $"/api/stores/{store.Slug}/catalog/categories", JsonOptions);
            Assert.NotNull(categories);
            Assert.Empty(categories!.Categories);

            var products = await client.GetFromJsonAsync<CatalogProductsResponse>(
                $"/api/stores/{store.Slug}/catalog/products", JsonOptions);
            Assert.NotNull(products);
            Assert.Empty(products!.Items);

            using var details = await client.GetAsync($"/api/stores/{store.Slug}/catalog/products/{product.Id}");
            Assert.Equal(HttpStatusCode.NotFound, details.StatusCode);

            var brands = await client.GetFromJsonAsync<IReadOnlyList<StoreBrandDto>>(
                $"/api/stores/{store.Slug}/catalog/brands", JsonOptions);
            Assert.NotNull(brands);
            Assert.Equal(0, Assert.Single(brands!).ProductCount);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task UnknownSlug_Returns404ProblemDetails()
    {
        using var client = _fixture.CreateHttpsClient();
        var unknownSlug = $"missing-{NewSuffix()}";

        foreach (var path in new[]
        {
            $"/api/stores/{unknownSlug}/catalog/categories",
            $"/api/stores/{unknownSlug}/catalog/products",
            $"/api/stores/{unknownSlug}/catalog/products/{Guid.NewGuid()}"
        })
        {
            using var response = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
            var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
            Assert.NotNull(problem);
            Assert.Equal(404, problem.Status);
        }
    }

    [Theory]
    [InlineData(StoreStatus.PendingApproval)]
    [InlineData(StoreStatus.Suspended)]
    [InlineData(StoreStatus.Rejected)]
    public async Task NonActiveStores_Return404ProblemDetails(StoreStatus status)
    {
        var suffix = NewSuffix();
        var (store, settings) = CreateStoreWithSettings($"Inactive Store {suffix}", $"inactive-{suffix}", StoreType.Physical, status, Sar);
        var category = Category.Create(Guid.NewGuid(), store.Id, "Cat", $"cat-{suffix}", true, 1);
        var product = Product.Create(Guid.NewGuid(), store.Id, category.Id, "Prod", 10m, settings, Sar, ProductStatus.Published, DateTimeOffset.UtcNow);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            db.Categories.Add(category);
            db.Products.Add(product);
            await db.SaveChangesAsync();
        }

        try
        {
            using var client = _fixture.CreateHttpsClient();

            foreach (var path in new[]
            {
                $"/api/stores/{store.Slug}/catalog/categories",
                $"/api/stores/{store.Slug}/catalog/products",
                $"/api/stores/{store.Slug}/catalog/products/{product.Id}"
            })
            {
                using var response = await client.GetAsync(path);
                Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            }
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task Categories_ReturnOnlyActiveOrderedCategoriesForTargetStore()
    {
        var suffix = NewSuffix();
        var (storeA, settingsA) = CreateStoreWithSettings("Store A", $"store-a-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, Usd);
        var (storeB, settingsB) = CreateStoreWithSettings("Store B", $"store-b-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, Eur);

        var catA2 = Category.Create(Guid.NewGuid(), storeA.Id, "Zeta", $"zeta-{suffix}", true, 2);
        var catA1b = Category.Create(Guid.NewGuid(), storeA.Id, "Beta", $"beta-{suffix}", true, 1);
        var catA1a = Category.Create(Guid.NewGuid(), storeA.Id, "Alpha", $"alpha-{suffix}", true, 1);
        var catAInactive = Category.Create(Guid.NewGuid(), storeA.Id, "Hidden", $"hidden-{suffix}", false, 0);
        var catB = Category.Create(Guid.NewGuid(), storeB.Id, "OtherStore", $"other-{suffix}", true, 0);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.AddRange(storeA, storeB);
            db.StoreSettings.AddRange(settingsA, settingsB);
            db.Categories.AddRange(catA2, catA1b, catA1a, catAInactive, catB);
            await db.SaveChangesAsync();
        }

        try
        {
            using var client = _fixture.CreateHttpsClient();
            using var response = await client.GetAsync($"/api/stores/{storeA.Slug}/catalog/categories");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            var payload = await response.Content.ReadFromJsonAsync<CatalogCategoriesResponse>(JsonOptions);
            Assert.NotNull(payload);
            Assert.Equal(
                [catA1a.Id, catA1b.Id, catA2.Id],
                payload.Categories.Select(c => c.Id).ToArray());
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeA.Id, storeB.Id);
        }
    }

    [Fact]
    public async Task Products_ExcludeDraftArchivedInactiveCategoryAndOtherStoreProducts_AndReactivateCleanly()
    {
        var suffix = NewSuffix();
        var (storeA, settingsA) = CreateStoreWithSettings("Store A", $"vis-a-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, Usd);
        var (storeB, settingsB) = CreateStoreWithSettings("Store B", $"vis-b-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, Eur);

        var catActiveA = Category.Create(Guid.NewGuid(), storeA.Id, "General", $"gen-a-{suffix}", true, 1);
        var catInactiveA = Category.Create(Guid.NewGuid(), storeA.Id, "Hidden", $"hid-a-{suffix}", false, 2);
        var catB = Category.Create(Guid.NewGuid(), storeB.Id, "General", $"gen-b-{suffix}", true, 1);

        var publishedA = Product.Create(Guid.NewGuid(), storeA.Id, catActiveA.Id, "Published A", 15m, settingsA, Usd, ProductStatus.Published, DateTimeOffset.UtcNow);
        var publishedInInactiveCatA = Product.Create(Guid.NewGuid(), storeA.Id, catInactiveA.Id, "Hidden Cat Product", 15m, settingsA, Usd, ProductStatus.Published, DateTimeOffset.UtcNow);
        var draftA = Product.Create(Guid.NewGuid(), storeA.Id, catActiveA.Id, "Draft A", 15m, settingsA, Usd, ProductStatus.Draft, DateTimeOffset.UtcNow);
        var archivedA = Product.Create(Guid.NewGuid(), storeA.Id, catActiveA.Id, "Archived A", 15m, settingsA, Usd, ProductStatus.Archived, DateTimeOffset.UtcNow);
        var publishedB = Product.Create(Guid.NewGuid(), storeB.Id, catB.Id, "Published B", 15m, settingsB, Eur, ProductStatus.Published, DateTimeOffset.UtcNow);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.AddRange(storeA, storeB);
            db.StoreSettings.AddRange(settingsA, settingsB);
            db.Categories.AddRange(catActiveA, catInactiveA, catB);
            db.Products.AddRange(publishedA, publishedInInactiveCatA, draftA, archivedA, publishedB);
            await db.SaveChangesAsync();
        }

        try
        {
            using var client = _fixture.CreateHttpsClient();

            var listPayload = await client.GetFromJsonAsync<CatalogProductsResponse>(
                $"/api/stores/{storeA.Slug}/catalog/products",
                JsonOptions);
            Assert.NotNull(listPayload);
            var single = Assert.Single(listPayload.Items);
            Assert.Equal(publishedA.Id, single.Id);

            foreach (var hiddenId in new[] { publishedInInactiveCatA.Id, draftA.Id, archivedA.Id, publishedB.Id })
            {
                using var detailResp = await client.GetAsync($"/api/stores/{storeA.Slug}/catalog/products/{hiddenId}");
                Assert.Equal(HttpStatusCode.NotFound, detailResp.StatusCode);
            }

            var byInactiveId = await client.GetFromJsonAsync<CatalogProductsResponse>(
                $"/api/stores/{storeA.Slug}/catalog/products?categoryId={catInactiveA.Id}",
                JsonOptions);
            Assert.NotNull(byInactiveId);
            Assert.Empty(byInactiveId.Items);

            var byInactiveSlug = await client.GetFromJsonAsync<CatalogProductsResponse>(
                $"/api/stores/{storeA.Slug}/catalog/products?categorySlug={catInactiveA.Slug}",
                JsonOptions);
            Assert.NotNull(byInactiveSlug);
            Assert.Empty(byInactiveSlug.Items);

            await using (var db = _fixture.CreateDbContext())
            {
                await db.Categories
                    .Where(c => c.Id == catInactiveA.Id)
                    .ExecuteUpdateAsync(s => s.SetProperty(c => c.IsActive, true));
            }

            var reactivatedList = await client.GetFromJsonAsync<CatalogProductsResponse>(
                $"/api/stores/{storeA.Slug}/catalog/products",
                JsonOptions);
            Assert.NotNull(reactivatedList);
            Assert.Equal(2, reactivatedList.TotalCount);
            Assert.Contains(reactivatedList.Items, i => i.Id == publishedInInactiveCatA.Id);

            using var reactivatedDetails = await client.GetAsync($"/api/stores/{storeA.Slug}/catalog/products/{publishedInInactiveCatA.Id}");
            Assert.Equal(HttpStatusCode.OK, reactivatedDetails.StatusCode);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeA.Id, storeB.Id);
        }
    }

    [Fact]
    public async Task Products_SearchFilterSortAndPagination_BehaveDeterministically()
    {
        var suffix = NewSuffix();
        var (store, settings) = CreateStoreWithSettings("Catalog Store", $"cat-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, Eur);
        var catBooks = Category.Create(Guid.NewGuid(), store.Id, "Books", $"books-{suffix}", true, 1);
        var catGear = Category.Create(Guid.NewGuid(), store.Id, "Gear", $"gear-{suffix}", true, 2);

        var t0 = new DateTimeOffset(2026, 1, 1, 10, 0, 0, TimeSpan.Zero);
        var p1 = Product.Create(Guid.NewGuid(), store.Id, catBooks.Id, "Alpha Book", 30m, settings, Eur, ProductStatus.Published, t0, sku: $"BK-{suffix}-01");
        var p2 = Product.Create(Guid.NewGuid(), store.Id, catBooks.Id, "Gamma Guide", 10m, settings, Eur, ProductStatus.Published, t0.AddMinutes(1), sku: $"BK-{suffix}-02");
        var p3 = Product.Create(Guid.NewGuid(), store.Id, catGear.Id, "Beta Lamp", 20m, settings, Eur, ProductStatus.Published, t0.AddMinutes(2), sku: $"GR-{suffix}-03");
        var p4 = Product.Create(Guid.NewGuid(), store.Id, catGear.Id, "Delta Mug", 5m, settings, Eur, ProductStatus.Published, t0.AddMinutes(3), sku: $"GR-{suffix}-04");

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            db.Categories.AddRange(catBooks, catGear);
            db.Products.AddRange(p1, p2, p3, p4);
            await db.SaveChangesAsync();
        }

        try
        {
            using var client = _fixture.CreateHttpsClient();

            var skuResult = await client.GetFromJsonAsync<CatalogProductsResponse>(
                $"/api/stores/{store.Slug}/catalog/products?search=gr-{suffix}-03",
                JsonOptions);
            Assert.NotNull(skuResult);
            Assert.Equal([p3.Id], skuResult.Items.Select(i => i.Id).ToArray());

            var catIdResult = await client.GetFromJsonAsync<CatalogProductsResponse>(
                $"/api/stores/{store.Slug}/catalog/products?categoryId={catBooks.Id}&sort=price_asc",
                JsonOptions);
            Assert.NotNull(catIdResult);
            Assert.Equal([p2.Id, p1.Id], catIdResult.Items.Select(i => i.Id).ToArray());

            var matchingCatResult = await client.GetFromJsonAsync<CatalogProductsResponse>(
                $"/api/stores/{store.Slug}/catalog/products?categoryId={catBooks.Id}&categorySlug={catBooks.Slug}",
                JsonOptions);
            Assert.NotNull(matchingCatResult);
            Assert.Equal(2, matchingCatResult.TotalCount);

            var conflictingCatResult = await client.GetFromJsonAsync<CatalogProductsResponse>(
                $"/api/stores/{store.Slug}/catalog/products?categoryId={catBooks.Id}&categorySlug={catGear.Slug}",
                JsonOptions);
            Assert.NotNull(conflictingCatResult);
            Assert.Empty(conflictingCatResult.Items);

            var page1 = await client.GetFromJsonAsync<CatalogProductsResponse>(
                $"/api/stores/{store.Slug}/catalog/products?sort=price_desc&page=1&pageSize=2",
                JsonOptions);
            Assert.NotNull(page1);
            Assert.Equal(4, page1.TotalCount);
            Assert.Equal(2, page1.TotalPages);
            Assert.Equal([p1.Id, p3.Id], page1.Items.Select(i => i.Id).ToArray());

            var page2 = await client.GetFromJsonAsync<CatalogProductsResponse>(
                $"/api/stores/{store.Slug}/catalog/products?sort=price_desc&page=2&pageSize=2",
                JsonOptions);
            Assert.NotNull(page2);
            Assert.Equal([p2.Id, p4.Id], page2.Items.Select(i => i.Id).ToArray());

            var page3 = await client.GetFromJsonAsync<CatalogProductsResponse>(
                $"/api/stores/{store.Slug}/catalog/products?sort=name_asc&page=3&pageSize=2",
                JsonOptions);
            Assert.NotNull(page3);
            Assert.Empty(page3.Items);
            Assert.Equal(4, page3.TotalCount);

            var maxPage = await client.GetFromJsonAsync<CatalogProductsResponse>(
                $"/api/stores/{store.Slug}/catalog/products?page={int.MaxValue}&pageSize=50",
                JsonOptions);
            Assert.NotNull(maxPage);
            Assert.Equal(int.MaxValue, maxPage.Page);
            Assert.Empty(maxPage.Items);
            Assert.Equal(4, maxPage.TotalCount);

            var nameDesc = await client.GetFromJsonAsync<CatalogProductsResponse>(
                $"/api/stores/{store.Slug}/catalog/products?categorySlug={catBooks.Slug}&sort=name_desc",
                JsonOptions);
            Assert.NotNull(nameDesc);
            Assert.Equal([p2.Id, p1.Id], nameDesc.Items.Select(i => i.Id).ToArray());
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task RandomCatalogSort_UsesSeededSqlPaging_AndIsStableAcrossPages()
    {
        var suffix = NewSuffix();
        var now = new DateTimeOffset(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);
        var (store, settings) = CreateStoreWithSettings(
            "Random Catalog Store",
            $"random-{suffix}",
            StoreType.OnlineOnly,
            StoreStatus.Active,
            Eur);
        var category = Category.Create(
            Guid.NewGuid(),
            store.Id,
            "Random Category",
            $"random-cat-{suffix}",
            true,
            1);
        var products = Enumerable.Range(1, 24)
            .Select(index => Product.Create(
                Guid.NewGuid(),
                store.Id,
                category.Id,
                $"Random Product {index:D2}",
                10m + index,
                settings,
                Eur,
                ProductStatus.Published,
                now.AddMinutes(index),
                sku: $"RND-{suffix}-{index:D2}"))
            .ToArray();

        await using (var seedDb = _fixture.CreateDbContext())
        {
            seedDb.Stores.Add(store);
            seedDb.StoreSettings.Add(settings);
            seedDb.Categories.Add(category);
            seedDb.Products.AddRange(products);
            await seedDb.SaveChangesAsync();
        }

        try
        {
            var counter = new RandomizedCatalogQueryCounter();
            var options = new DbContextOptionsBuilder<RetailFlowDbContext>()
                .UseSqlServer(_fixture.ConnectionString)
                .AddInterceptors(counter)
                .Options;

            await using var measuredDb = new RetailFlowDbContext(options);
            var service = new PublicCatalogQueryService(measuredDb);
            var storeContext = new StoreRequestContext(
                store.Id,
                store.Name,
                store.Slug,
                store.StoreType,
                settings.CurrencyCode,
                store.MerchantAccountId,
                MerchantAccountStatus.Active);
            const int seed = 481516;
            const int pageSize = 5;

            var firstPage = await service.GetProductsAsync(
                storeContext,
                new CatalogProductsQuery(
                    1, pageSize, null, null, null, CatalogSortOption.Random, Seed: seed),
                CancellationToken.None);
            var secondPage = await service.GetProductsAsync(
                storeContext,
                new CatalogProductsQuery(
                    2, pageSize, null, null, null, CatalogSortOption.Random, Seed: seed),
                CancellationToken.None);
            var repeatedFirstPage = await service.GetProductsAsync(
                storeContext,
                new CatalogProductsQuery(
                    1, pageSize, null, null, null, CatalogSortOption.Random, Seed: seed),
                CancellationToken.None);

            var firstIds = firstPage.Items.Select(item => item.Id).ToArray();
            var secondIds = secondPage.Items.Select(item => item.Id).ToArray();
            Assert.Equal(pageSize, firstIds.Length);
            Assert.Equal(pageSize, secondIds.Length);
            Assert.Equal(24, firstPage.TotalCount);
            Assert.Equal(firstIds, repeatedFirstPage.Items.Select(item => item.Id).ToArray());
            Assert.Empty(firstIds.Intersect(secondIds));

            // One server-side CHECKSUM ordering + OFFSET/FETCH page query per request.
            // There is no separate all-product-ID materialization for random sorting.
            Assert.Equal(3, counter.RandomizedPageCommands);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    private sealed class RandomizedCatalogQueryCounter : DbCommandInterceptor
    {
        public int RandomizedPageCommands { get; private set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            var commandText = command.CommandText.TrimStart();
            if (commandText.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase)
                && commandText.Contains("CHECKSUM(", StringComparison.OrdinalIgnoreCase)
                && commandText.Contains("OFFSET", StringComparison.OrdinalIgnoreCase))
            {
                RandomizedPageCommands++;
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    [Fact]
    public async Task Inventory_ProjectsAvailabilityFromOnHandMinusReservedAndMissingRow()
    {
        var suffix = NewSuffix();
        var (store, settings) = CreateStoreWithSettings("Inv Store", $"inv-{suffix}", StoreType.Physical, StoreStatus.Active, Usd);
        var category = Category.Create(Guid.NewGuid(), store.Id, "Cat", $"inv-cat-{suffix}", true, 1);

        var availableProd = Product.Create(Guid.NewGuid(), store.Id, category.Id, "Available", 10m, settings, Usd, ProductStatus.Published, DateTimeOffset.UtcNow);
        var reservedOutProd = Product.Create(Guid.NewGuid(), store.Id, category.Id, "ReservedOut", 10m, settings, Usd, ProductStatus.Published, DateTimeOffset.UtcNow);
        var noInventoryProd = Product.Create(Guid.NewGuid(), store.Id, category.Id, "NoInventory", 10m, settings, Usd, ProductStatus.Published, DateTimeOffset.UtcNow);

        var availableInventory = InventoryItem.Create(Guid.NewGuid(), store.Id, availableProd.Id, onHand: 10, reserved: 3);
        var reservedOutInventory = InventoryItem.Create(Guid.NewGuid(), store.Id, reservedOutProd.Id, onHand: 5, reserved: 5);

        Assert.Equal(7, availableInventory.Available);
        Assert.Equal(0, reservedOutInventory.Available);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            db.Categories.Add(category);
            db.Products.AddRange(availableProd, reservedOutProd, noInventoryProd);
            db.InventoryItems.AddRange(availableInventory, reservedOutInventory);
            await db.SaveChangesAsync();
        }

        try
        {
            using var client = _fixture.CreateHttpsClient();

            var availableDetails = await client.GetFromJsonAsync<CatalogProductDetailsDto>(
                $"/api/stores/{store.Slug}/catalog/products/{availableProd.Id}",
                JsonOptions);
            Assert.NotNull(availableDetails);
            Assert.True(availableDetails.IsAvailable);

            var reservedOutDetails = await client.GetFromJsonAsync<CatalogProductDetailsDto>(
                $"/api/stores/{store.Slug}/catalog/products/{reservedOutProd.Id}",
                JsonOptions);
            Assert.NotNull(reservedOutDetails);
            Assert.False(reservedOutDetails.IsAvailable);

            var noInvDetails = await client.GetFromJsonAsync<CatalogProductDetailsDto>(
                $"/api/stores/{store.Slug}/catalog/products/{noInventoryProd.Id}",
                JsonOptions);
            Assert.NotNull(noInvDetails);
            Assert.False(noInvDetails.IsAvailable);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public void ProductCreation_EnforcesStoreSettingsCurrencyPrecisionAndTenantMatch()
    {
        var (jodStore, jodSettings) = CreateStoreWithSettings("JOD Store", "jod-s", StoreType.OnlineOnly, StoreStatus.Active, Jod);
        var (kwdStore, kwdSettings) = CreateStoreWithSettings("KWD Store", "kwd-s", StoreType.OnlineOnly, StoreStatus.Active, Kwd);
        var (usdStore, usdSettings) = CreateStoreWithSettings("USD Store", "usd-s", StoreType.OnlineOnly, StoreStatus.Active, Usd);
        var (eurStore, eurSettings) = CreateStoreWithSettings("EUR Store", "eur-s", StoreType.OnlineOnly, StoreStatus.Active, Eur);
        var (jpyStore, jpySettings) = CreateStoreWithSettings("JPY Store", "jpy-s", StoreType.OnlineOnly, StoreStatus.Active, Jpy);

        var catId = Guid.NewGuid();

        var jodProd = Product.Create(Guid.NewGuid(), jodStore.Id, catId, "JOD Item", 10.125m, jodSettings, Jod, ProductStatus.Published, DateTimeOffset.UtcNow);
        var kwdProd = Product.Create(Guid.NewGuid(), kwdStore.Id, catId, "KWD Item", 4.250m, kwdSettings, Kwd, ProductStatus.Published, DateTimeOffset.UtcNow);
        var usdProd = Product.Create(Guid.NewGuid(), usdStore.Id, catId, "USD Item", 10.25m, usdSettings, Usd, ProductStatus.Published, DateTimeOffset.UtcNow);
        var eurProd = Product.Create(Guid.NewGuid(), eurStore.Id, catId, "EUR Item", 9.99m, eurSettings, Eur, ProductStatus.Published, DateTimeOffset.UtcNow);
        var jpyProd = Product.Create(Guid.NewGuid(), jpyStore.Id, catId, "JPY Item", 1000m, jpySettings, Jpy, ProductStatus.Published, DateTimeOffset.UtcNow);

        Assert.Equal(10.125m, jodProd.Price);
        Assert.Equal(4.250m, kwdProd.Price);
        Assert.Equal(10.25m, usdProd.Price);
        Assert.Equal(9.99m, eurProd.Price);
        Assert.Equal(1000m, jpyProd.Price);

        // Excess decimal places rejected without rounding
        Assert.Throws<ArgumentException>(() => Product.Create(Guid.NewGuid(), jodStore.Id, catId, "Bad JOD", 10.1234m, jodSettings, Jod, ProductStatus.Published, DateTimeOffset.UtcNow));
        Assert.Throws<ArgumentException>(() => Product.Create(Guid.NewGuid(), kwdStore.Id, catId, "Bad KWD", 4.2501m, kwdSettings, Kwd, ProductStatus.Published, DateTimeOffset.UtcNow));
        Assert.Throws<ArgumentException>(() => Product.Create(Guid.NewGuid(), usdStore.Id, catId, "Bad USD", 10.251m, usdSettings, Usd, ProductStatus.Published, DateTimeOffset.UtcNow));
        Assert.Throws<ArgumentException>(() => Product.Create(Guid.NewGuid(), eurStore.Id, catId, "Bad EUR", 9.999m, eurSettings, Eur, ProductStatus.Published, DateTimeOffset.UtcNow));
        Assert.Throws<ArgumentException>(() => Product.Create(Guid.NewGuid(), jpyStore.Id, catId, "Bad JPY", 1000.5m, jpySettings, Jpy, ProductStatus.Published, DateTimeOffset.UtcNow));

        // USD store cannot create product using JOD precision/currency
        Assert.Throws<ArgumentException>(() => Product.Create(Guid.NewGuid(), usdStore.Id, catId, "Mismatch", 1.234m, usdSettings, Jod, ProductStatus.Published, DateTimeOffset.UtcNow));

        // StoreSettings belonging to another Store cannot be used
        Assert.Throws<ArgumentException>(() => Product.Create(Guid.NewGuid(), usdStore.Id, catId, "Cross Settings", 10.125m, jodSettings, Jod, ProductStatus.Published, DateTimeOffset.UtcNow));

        // Negative price rejected
        Assert.Throws<ArgumentOutOfRangeException>(() => Product.Create(Guid.NewGuid(), usdStore.Id, catId, "Neg", -0.01m, usdSettings, Usd, ProductStatus.Published, DateTimeOffset.UtcNow));
    }

    [Fact]
    public async Task StoreSettings_PickupAllowedOnlyForPhysicalStores()
    {
        var suffix = NewSuffix();
        var physicalStore = Store.Create(Guid.NewGuid(), "Physical", $"phys-{suffix}", StoreType.Physical, StoreStatus.Active, DateTimeOffset.UtcNow);
        var onlineStore = Store.Create(Guid.NewGuid(), "Online", $"onl-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, DateTimeOffset.UtcNow);

        // All 4 combinations:
        var physWithPickup = StoreSettings.Create(Guid.NewGuid(), physicalStore, Usd, "UTC", deliveryEnabled: true, pickupEnabled: true);
        var physWithoutPickup = StoreSettings.Create(Guid.NewGuid(), physicalStore, Usd, "UTC", deliveryEnabled: true, pickupEnabled: false);
        var onlineWithoutPickup = StoreSettings.Create(Guid.NewGuid(), onlineStore, Usd, "UTC", deliveryEnabled: true, pickupEnabled: false);

        Assert.True(physWithPickup.PickupEnabled);
        Assert.False(physWithoutPickup.PickupEnabled);
        Assert.False(onlineWithoutPickup.PickupEnabled);

        Assert.Throws<InvalidOperationException>(() =>
            StoreSettings.Create(Guid.NewGuid(), onlineStore, Usd, "UTC", deliveryEnabled: true, pickupEnabled: true));

        // UpdateFulfillmentOptions enforces ST-03 and StoreId match
        Assert.Throws<InvalidOperationException>(() =>
            onlineWithoutPickup.UpdateFulfillmentOptions(onlineStore, deliveryEnabled: true, pickupEnabled: true));
        Assert.Throws<ArgumentException>(() =>
            onlineWithoutPickup.UpdateFulfillmentOptions(physicalStore, deliveryEnabled: true, pickupEnabled: true));

        // Persistence round-trip succeeds for valid combinations
        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.AddRange(physicalStore, onlineStore);
            db.StoreSettings.AddRange(physWithPickup, onlineWithoutPickup);
            await db.SaveChangesAsync();
        }

        await _fixture.DeleteStoresAsync(physicalStore.Id, onlineStore.Id);
    }

    [Fact]
    public async Task CurrencyAndStoreSettings_SqlConstraintsAndLifecycle_EnforceIntegrity()
    {
        await using (var db = _fixture.CreateDbContext())
        {
            var seededCodes = await db.Currencies.AsNoTracking().Select(c => c.Code).ToListAsync();
            Assert.Contains("JOD", seededCodes);
            Assert.Contains("USD", seededCodes);
            Assert.Contains("KWD", seededCodes);
            Assert.Contains("JPY", seededCodes);
        }

        var inactiveCurrency = Currency.Create("XTS", "963", 2, isActive: false);
        var dummyStore = Store.Create(Guid.NewGuid(), "Dummy", $"dum-{NewSuffix()}", StoreType.OnlineOnly, StoreStatus.Active, DateTimeOffset.UtcNow);
        Assert.Throws<InvalidOperationException>(() =>
            StoreSettings.Create(Guid.NewGuid(), dummyStore, inactiveCurrency, "UTC", true, false));

        var suffix = NewSuffix();
        var tempCurrencyCode = string.Concat(
            'Z',
            (char)('A' + (suffix[0] % 26)),
            (char)('A' + (suffix[1] % 26)));
        var tempNumericCode = "991";
        var tempCurrency = Currency.Create(tempCurrencyCode, tempNumericCode, 3, isActive: true);
        var (store, settings) = CreateStoreWithSettings("Temp Curr Store", $"tcurr-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, tempCurrency);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Currencies.Add(tempCurrency);
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            await db.SaveChangesAsync();
        }

        try
        {
            // Duplicate StoreSettings.StoreId rejected
            await using (var db = _fixture.CreateDbContext())
            {
                db.StoreSettings.Add(StoreSettings.Create(Guid.NewGuid(), store, Usd, "UTC", false, false));
                await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            }

            // Duplicate NumericCode rejected by UX_Currencies_NumericCode
            await using (var db = _fixture.CreateDbContext())
            {
                await Assert.ThrowsAsync<SqlException>(() =>
                    db.Database.ExecuteSqlInterpolatedAsync(
                        $"INSERT INTO Currencies (Code, NumericCode, MinorUnit, IsActive) VALUES ('ZZZ', {tempNumericCode}, 2, 1)"));
            }

            // Lowercase Code rejected by CK_Currencies_Code_Format (binary collation)
            await using (var db = _fixture.CreateDbContext())
            {
                await Assert.ThrowsAsync<SqlException>(() =>
                    db.Database.ExecuteSqlInterpolatedAsync(
                        $"INSERT INTO Currencies (Code, NumericCode, MinorUnit, IsActive) VALUES ('abc', '992', 2, 1)"));
            }

            // Deleting referenced currency rejected by FK_StoreSettings_Currencies_CurrencyCode
            await using (var db = _fixture.CreateDbContext())
            {
                await Assert.ThrowsAsync<SqlException>(() =>
                    db.Database.ExecuteSqlInterpolatedAsync(
                        $"DELETE FROM Currencies WHERE Code = {tempCurrencyCode}"));
            }

            // Invalid currency MinorUnit (>4) rejected by SQL CHECK constraint
            await using (var db = _fixture.CreateDbContext())
            {
                await Assert.ThrowsAsync<SqlException>(() =>
                    db.Database.ExecuteSqlInterpolatedAsync(
                        $"INSERT INTO Currencies (Code, NumericCode, MinorUnit, IsActive) VALUES ('BAD', '993', 5, 1)"));
            }

            // Deactivating an existing store's currency blocks new selection, but existing store still resolves
            await using (var db = _fixture.CreateDbContext())
            {
                await db.Currencies
                    .Where(c => c.Code == tempCurrencyCode)
                    .ExecuteUpdateAsync(s => s.SetProperty(c => c.IsActive, false));
            }

            using var client = _fixture.CreateHttpsClient();
            var catResp = await client.GetAsync($"/api/stores/{store.Slug}/catalog/categories");
            Assert.Equal(HttpStatusCode.OK, catResp.StatusCode);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
            await using var db = _fixture.CreateDbContext();
            await db.Currencies.Where(c => c.Code == tempCurrencyCode).ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task DatabaseConstraints_EnforceTenantIsolationAndDomainInvariants()
    {
        var suffix = NewSuffix();
        var (storeA, settingsA) = CreateStoreWithSettings("Store A", $"const-a-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, Usd);
        var (storeB, settingsB) = CreateStoreWithSettings("Store B", $"const-b-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, Eur);
        var catA = Category.Create(Guid.NewGuid(), storeA.Id, "Cat A", $"cat-a-{suffix}", true, 1);
        var catB = Category.Create(Guid.NewGuid(), storeB.Id, "Cat B", $"cat-b-{suffix}", true, 1);
        var prodA = Product.Create(Guid.NewGuid(), storeA.Id, catA.Id, "Prod A", 10m, settingsA, Usd, ProductStatus.Published, DateTimeOffset.UtcNow, sku: $"SHARED-SKU-{suffix}");

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.AddRange(storeA, storeB);
            db.StoreSettings.AddRange(settingsA, settingsB);
            db.Categories.AddRange(catA, catB);
            db.Products.Add(prodA);
            await db.SaveChangesAsync();
        }

        try
        {
            await using (var db = _fixture.CreateDbContext())
            {
                db.Stores.Add(Store.Create(Guid.NewGuid(), "Dup", storeA.Slug, StoreType.OnlineOnly, StoreStatus.Active, DateTimeOffset.UtcNow));
                await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            }

            await using (var db = _fixture.CreateDbContext())
            {
                db.Products.Add(Product.Create(Guid.NewGuid(), storeA.Id, catA.Id, "Dup Sku", 12m, settingsA, Usd, ProductStatus.Published, DateTimeOffset.UtcNow, sku: prodA.Sku));
                await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            }

            await using (var db = _fixture.CreateDbContext())
            {
                db.Products.Add(Product.Create(Guid.NewGuid(), storeB.Id, catB.Id, "Store B Same Sku", 12m, settingsB, Eur, ProductStatus.Published, DateTimeOffset.UtcNow, sku: prodA.Sku));
                db.Products.Add(Product.Create(Guid.NewGuid(), storeA.Id, catA.Id, "Null Sku 1", 12m, settingsA, Usd, ProductStatus.Published, DateTimeOffset.UtcNow));
                db.Products.Add(Product.Create(Guid.NewGuid(), storeA.Id, catA.Id, "Null Sku 2", 12m, settingsA, Usd, ProductStatus.Published, DateTimeOffset.UtcNow));
                await db.SaveChangesAsync();
            }

            await using (var db = _fixture.CreateDbContext())
            {
                db.Products.Add(Product.Create(Guid.NewGuid(), storeA.Id, catB.Id, "Cross Cat", 10m, settingsA, Usd, ProductStatus.Published, DateTimeOffset.UtcNow));
                await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            }

            await using (var db = _fixture.CreateDbContext())
            {
                db.InventoryItems.Add(InventoryItem.Create(Guid.NewGuid(), storeB.Id, prodA.Id, 5, 0));
                await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            }

            await using (var db = _fixture.CreateDbContext())
            {
                await Assert.ThrowsAsync<SqlException>(() =>
                    db.Database.ExecuteSqlInterpolatedAsync(
                        $"INSERT INTO InventoryItems (Id, StoreId, ProductId, OnHand, Reserved) VALUES ({Guid.NewGuid()}, {storeA.Id}, {prodA.Id}, -1, 0)"));

                await Assert.ThrowsAsync<SqlException>(() =>
                    db.Database.ExecuteSqlInterpolatedAsync(
                        $"INSERT INTO InventoryItems (Id, StoreId, ProductId, OnHand, Reserved) VALUES ({Guid.NewGuid()}, {storeA.Id}, {prodA.Id}, 5, -1)"));

                await Assert.ThrowsAsync<SqlException>(() =>
                    db.Database.ExecuteSqlInterpolatedAsync(
                        $"INSERT INTO InventoryItems (Id, StoreId, ProductId, OnHand, Reserved) VALUES ({Guid.NewGuid()}, {storeA.Id}, {prodA.Id}, 5, 6)"));
            }
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeA.Id, storeB.Id);
        }
    }

    [Theory]
    [InlineData("page=0", "page")]
    [InlineData("pageSize=0", "pageSize")]
    [InlineData("pageSize=51", "pageSize")]
    [InlineData("sort=invalid_sort", "sort")]
    public async Task InvalidQueryParameters_Return400ValidationProblemDetails(
        string queryString,
        string expectedKey)
    {
        var suffix = NewSuffix();
        var (store, settings) = CreateStoreWithSettings("Val Store", $"val-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, Usd);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            await db.SaveChangesAsync();
        }

        try
        {
            using var client = _fixture.CreateHttpsClient();
            using var response = await client.GetAsync($"/api/stores/{store.Slug}/catalog/products?{queryString}");

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

            var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(JsonOptions);
            Assert.NotNull(problem);
            Assert.Equal(400, problem.Status);
            Assert.True(problem.Errors.ContainsKey(expectedKey));
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task SearchOverMaxLength_Returns400ValidationProblemDetails()
    {
        var suffix = NewSuffix();
        var (store, settings) = CreateStoreWithSettings("Val Store", $"val-len-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, Usd);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            await db.SaveChangesAsync();
        }

        try
        {
            using var client = _fixture.CreateHttpsClient();
            var longSearch = new string('a', CatalogProductsQuery.MaxSearchLength + 1);
            using var response = await client.GetAsync($"/api/stores/{store.Slug}/catalog/products?search={longSearch}");

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(JsonOptions);
            Assert.NotNull(problem);
            Assert.True(problem.Errors.ContainsKey("search"));
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task ConcurrentRequests_ForDifferentStoreSlugs_RemainStrictlyIsolated()
    {
        var suffix = NewSuffix();
        var (storeA, settingsA) = CreateStoreWithSettings("Store A", $"conc-a-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, Usd);
        var (storeB, settingsB) = CreateStoreWithSettings("Store B", $"conc-b-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, Kwd);
        var catA = Category.Create(Guid.NewGuid(), storeA.Id, "Cat A", $"conc-cat-a-{suffix}", true, 1);
        var catB = Category.Create(Guid.NewGuid(), storeB.Id, "Cat B", $"conc-cat-b-{suffix}", true, 1);
        var prodA = Product.Create(Guid.NewGuid(), storeA.Id, catA.Id, "Product A", 12.50m, settingsA, Usd, ProductStatus.Published, DateTimeOffset.UtcNow);
        var prodB = Product.Create(Guid.NewGuid(), storeB.Id, catB.Id, "Product B", 4.250m, settingsB, Kwd, ProductStatus.Published, DateTimeOffset.UtcNow);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.AddRange(storeA, storeB);
            db.StoreSettings.AddRange(settingsA, settingsB);
            db.Categories.AddRange(catA, catB);
            db.Products.AddRange(prodA, prodB);
            await db.SaveChangesAsync();
        }

        try
        {
            using var client = _fixture.CreateHttpsClient();

            var tasks = Enumerable.Range(0, 10).Select(async index =>
            {
                var isA = index % 2 == 0;
                var slug = isA ? storeA.Slug : storeB.Slug;
                var expectedId = isA ? prodA.Id : prodB.Id;
                var expectedCurrency = isA ? "USD" : "KWD";
                var expectedPrice = isA ? 12.50m : 4.250m;

                var payload = await client.GetFromJsonAsync<CatalogProductsResponse>(
                    $"/api/stores/{slug}/catalog/products",
                    JsonOptions);
                Assert.NotNull(payload);
                var item = Assert.Single(payload.Items);
                Assert.Equal(expectedId, item.Id);
                Assert.Equal(expectedCurrency, item.CurrencyCode);
                Assert.Equal(expectedPrice, item.Price);
            });

            await Task.WhenAll(tasks);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeA.Id, storeB.Id);
        }
    }

    [Fact]
    public async Task ProductionHost_CatalogErrorsDoNotLeakInternalDetails()
    {
        await using var prodFactory = _fixture.CreateProductionFactory();
        using var client = TestPortalOriginsHelper.CreatePortalClient(
            prodFactory,
            RetailFlow.Api.Auth.PortalKind.Storefront,
            new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false
            });

        using var notFoundResp = await client.GetAsync($"/api/stores/missing-{NewSuffix()}/catalog/products");
        var notFoundBody = await notFoundResp.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.NotFound, notFoundResp.StatusCode);
        Assert.DoesNotContain("Exception", notFoundBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("SqlConnection", notFoundBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("RetailFlowProduct", notFoundBody, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task HealthEndpoints_LiveIsDbIndependent_AndReadyUsesOverrideEvenWithCiEnvVarPresent()
    {
        // Healthy DB -> /health/live 200, /health/ready 200
        using (var client = _fixture.CreateHttpsClient())
        {
            using var liveOk = await client.GetAsync("/health/live");
            Assert.Equal(HttpStatusCode.OK, liveOk.StatusCode);
            Assert.Equal("Healthy", await liveOk.Content.ReadAsStringAsync());

            using var readyOk = await client.GetAsync("/health/ready");
            Assert.Equal(HttpStatusCode.OK, readyOk.StatusCode);
            Assert.Equal("Healthy", await readyOk.Content.ReadAsStringAsync());
        }

        // Simulate CI environment where RETAILFLOW_CONNECTION is set in process environment,
        // and prove the test's IConfiguration override still targets the unreachable DB.
        const string unreachableConn = "Server=127.0.0.1,14399;Database=RetailFlowUnreachable;User Id=sa;Password=Invalid_123!;Connect Timeout=1;Encrypt=True;TrustServerCertificate=False";
        var originalEnv = Environment.GetEnvironmentVariable("RETAILFLOW_CONNECTION");
        try
        {
            Environment.SetEnvironmentVariable("RETAILFLOW_CONNECTION", _fixture.ConnectionString);

            await using var unreachableFactory = _fixture.CreateProductionFactory(unreachableConn);
            using var unreachableClient = TestPortalOriginsHelper.CreatePortalClient(
                unreachableFactory,
                RetailFlow.Api.Auth.PortalKind.Storefront,
                new WebApplicationFactoryClientOptions
                {
                    AllowAutoRedirect = false
                });

            using var liveStillOk = await unreachableClient.GetAsync("/health/live");
            Assert.Equal(HttpStatusCode.OK, liveStillOk.StatusCode);

            using var readyFailed = await unreachableClient.GetAsync("/health/ready");
            var readyBody = await readyFailed.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.ServiceUnavailable, readyFailed.StatusCode);
            Assert.Equal("Unhealthy", readyBody);
            Assert.DoesNotContain("14399", readyBody, StringComparison.Ordinal);
            Assert.DoesNotContain("Password", readyBody, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("ConnectionStrings", readyBody, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Environment.SetEnvironmentVariable("RETAILFLOW_CONNECTION", originalEnv);
        }
    }

    [Fact]
    public async Task DatabaseReadinessHealthCheck_PropagatesCancellation()
    {
        await using var db = _fixture.CreateDbContext();
        var check = new DatabaseReadinessHealthCheck(db);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            check.CheckHealthAsync(new HealthCheckContext(), cts.Token));
    }

    [Fact]
    public void ConnectionStringResolution_EnforcesConfigurationPriorityAndFailsFastOutsideDevelopment()
    {
        // 1. Missing both in Production -> fail fast without leaking secrets
        var prodMissingConfig = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["AllowedHosts"] = "retail.example.com" })
            .Build();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            ConnectionStringResolver.ResolveRuntime(prodMissingConfig, isDevelopment: false));
        Assert.DoesNotContain("Server=.", ex.Message, StringComparison.Ordinal);

        // 2. Whitespace RETAILFLOW_CONNECTION falls back to ConnectionStrings:RetailFlow
        var whitespacePrimary = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["RETAILFLOW_CONNECTION"] = "   ",
                ["ConnectionStrings:RetailFlow"] = "Server=cfg-host;Database=RetailFlowProduct;"
            })
            .Build();
        Assert.Equal(
            "Server=cfg-host;Database=RetailFlowProduct;",
            ConnectionStringResolver.ResolveRuntime(whitespacePrimary, isDevelopment: false));

        // 3. RETAILFLOW_CONNECTION absent uses ConnectionStrings:RetailFlow
        var absentPrimary = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:RetailFlow"] = "Server=cfg-host;Database=RetailFlowProduct;"
            })
            .Build();
        Assert.Equal(
            "Server=cfg-host;Database=RetailFlowProduct;",
            ConnectionStringResolver.ResolveRuntime(absentPrimary, isDevelopment: false));

        // 4. Non-empty RETAILFLOW_CONNECTION in IConfiguration overrides ConnectionStrings:RetailFlow
        var bothPresent = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["RETAILFLOW_CONNECTION"] = "Server=primary-host;Database=RetailFlowProduct;",
                ["ConnectionStrings:RetailFlow"] = "Server=cfg-host;Database=RetailFlowProduct;"
            })
            .Build();
        Assert.Equal(
            "Server=primary-host;Database=RetailFlowProduct;",
            ConnectionStringResolver.ResolveRuntime(bothPresent, isDevelopment: false));

        // 5. Missing both in Development -> local fallback works
        var emptyConfig = new ConfigurationBuilder().Build();
        var devConn = ConnectionStringResolver.ResolveRuntime(emptyConfig, isDevelopment: true);
        Assert.Equal(ConnectionStringResolver.DefaultLocalConnectionString, devConn);
    }

    private static (Store Store, StoreSettings Settings) CreateStoreWithSettings(
        string name,
        string slug,
        StoreType storeType,
        StoreStatus status,
        Currency currency)
    {
        var store = Store.Create(
            Guid.NewGuid(),
            name,
            slug,
            storeType,
            status,
            DateTimeOffset.UtcNow);

        var settings = StoreSettings.Create(
            Guid.NewGuid(),
            store,
            currency,
            "UTC",
            deliveryEnabled: true,
            pickupEnabled: storeType == StoreType.Physical);

        return (store, settings);
    }

    [Fact]
    public async Task PublicStoreIdentity_ReturnsBrandingAndPublicAddress_AndNeverExposesFulfillmentAddress()
    {
        var suffix = NewSuffix();
        var physicalStore = Store.Create(
            Guid.NewGuid(),
            "Amman Roastery",
            $"roastery-{suffix}",
            StoreType.Physical,
            StoreStatus.Active,
            DateTimeOffset.UtcNow);
        physicalStore.UpdateBranding(
            "Amman Roastery",
            "https://cdn.example/logo.png",
            "#1E293B",
            "hello@roastery.example",
            "+962790000001");
        var physicalSettings = StoreSettings.Create(
            Guid.NewGuid(),
            physicalStore,
            Jod,
            "Asia/Amman",
            deliveryEnabled: true,
            pickupEnabled: true,
            publicAddress: "Rainbow St 42, Amman",
            fulfillmentAddress: "INTERNAL-WAREHOUSE-BAY-9");

        var onlineStore = Store.Create(
            Guid.NewGuid(),
            "Cloud Roastery",
            $"cloud-{suffix}",
            StoreType.OnlineOnly,
            StoreStatus.Active,
            DateTimeOffset.UtcNow);
        var onlineSettings = StoreSettings.Create(
            Guid.NewGuid(),
            onlineStore,
            Usd,
            "UTC",
            deliveryEnabled: true,
            pickupEnabled: false,
            publicAddress: null,
            fulfillmentAddress: "SECRET-FULFILLMENT-DOCK-3");

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.AddRange(physicalStore, onlineStore);
            db.StoreSettings.AddRange(physicalSettings, onlineSettings);
            await db.SaveChangesAsync();
        }

        try
        {
            using var client = _fixture.CreateHttpsClient();

            using var physResponse = await client.GetAsync($"/api/stores/{physicalStore.Slug}");
            Assert.Equal(HttpStatusCode.OK, physResponse.StatusCode);
            var physRaw = await physResponse.Content.ReadAsStringAsync();
            Assert.DoesNotContain("INTERNAL-WAREHOUSE-BAY-9", physRaw, StringComparison.Ordinal);
            Assert.DoesNotContain("fulfillmentAddress", physRaw, StringComparison.OrdinalIgnoreCase);

            var physDto = System.Text.Json.JsonSerializer.Deserialize<PublicStoreIdentityDto>(physRaw, JsonOptions);
            Assert.NotNull(physDto);
            Assert.Equal("Amman Roastery", physDto.StoreName);
            Assert.Equal("JOD", physDto.CurrencyCode);
            Assert.Equal("https://cdn.example/logo.png", physDto.LogoUrl);
            Assert.Equal("#1E293B", physDto.PrimaryColor);
            Assert.True(physDto.PickupEnabled);
            Assert.Equal("Rainbow St 42, Amman", physDto.PublicAddress);

            using var onlineResponse = await client.GetAsync($"/api/stores/{onlineStore.Slug}");
            Assert.Equal(HttpStatusCode.OK, onlineResponse.StatusCode);
            var onlineRaw = await onlineResponse.Content.ReadAsStringAsync();
            Assert.DoesNotContain("SECRET-FULFILLMENT-DOCK-3", onlineRaw, StringComparison.Ordinal);

            var onlineDto = System.Text.Json.JsonSerializer.Deserialize<PublicStoreIdentityDto>(onlineRaw, JsonOptions);
            Assert.NotNull(onlineDto);
            Assert.False(onlineDto.PickupEnabled);
            Assert.Null(onlineDto.PublicAddress);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(physicalStore.Id, onlineStore.Id);
        }
    }

    [Fact]
    public async Task PublicStoreIdentity_UnknownOrNonActiveStore_Returns404ProblemDetails()
    {
        var suffix = NewSuffix();
        var (pendingStore, pendingSettings) = CreateStoreWithSettings(
            "Pending Shop",
            $"pending-id-{suffix}",
            StoreType.Physical,
            StoreStatus.PendingApproval,
            Usd);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.Add(pendingStore);
            db.StoreSettings.Add(pendingSettings);
            await db.SaveChangesAsync();
        }

        try
        {
            using var client = _fixture.CreateHttpsClient();

            using var pendingResp = await client.GetAsync($"/api/stores/{pendingStore.Slug}");
            Assert.Equal(HttpStatusCode.NotFound, pendingResp.StatusCode);
            Assert.Equal("application/problem+json", pendingResp.Content.Headers.ContentType?.MediaType);

            using var unknownResp = await client.GetAsync($"/api/stores/does-not-exist-{suffix}");
            Assert.Equal(HttpStatusCode.NotFound, unknownResp.StatusCode);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(pendingStore.Id);
        }
    }

    [Fact]
    public async Task DeliveryZones_SqlConstraints_EnforceUniqueNamePerStoreAndNonNegativeFee()
    {
        var suffix = NewSuffix();
        var (storeA, settingsA) = CreateStoreWithSettings("Zone A", $"zone-a-{suffix}", StoreType.Physical, StoreStatus.Active, Jod);
        var (storeB, settingsB) = CreateStoreWithSettings("Zone B", $"zone-b-{suffix}", StoreType.Physical, StoreStatus.Active, Jod);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.AddRange(storeA, storeB);
            db.StoreSettings.AddRange(settingsA, settingsB);
            await db.SaveChangesAsync();
        }

        try
        {
            await using (var db = _fixture.CreateDbContext())
            {
                db.DeliveryZones.Add(DeliveryZone.Create(Guid.NewGuid(), storeA.Id, "West Amman", 2.500m, settingsA, Jod, DateTimeOffset.UtcNow));
                db.DeliveryZones.Add(DeliveryZone.Create(Guid.NewGuid(), storeB.Id, "West Amman", 3.000m, settingsB, Jod, DateTimeOffset.UtcNow));
                await db.SaveChangesAsync();
            }

            // Duplicate normalized name in same store fails UX_DeliveryZones_StoreId_NormalizedName
            await using (var db = _fixture.CreateDbContext())
            {
                db.DeliveryZones.Add(DeliveryZone.Create(Guid.NewGuid(), storeA.Id, "west amman", 2.000m, settingsA, Jod, DateTimeOffset.UtcNow));
                await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            }

            // Negative fee fails CK_DeliveryZones_FlatFee_NonNegative
            await using (var db = _fixture.CreateDbContext())
            {
                var ex = await Assert.ThrowsAnyAsync<Exception>(() =>
                    db.Database.ExecuteSqlInterpolatedAsync($"""
                        INSERT INTO [DeliveryZones] ([Id], [StoreId], [Name], [NormalizedName], [FlatFee], [IsEnabled], [CreatedAtUtc])
                        VALUES ({Guid.NewGuid()}, {storeA.Id}, 'Neg', 'NEG', -1.0000, 1, SYSUTCDATETIME())
                        """));
                Assert.NotNull(ex);
            }
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeA.Id, storeB.Id);
        }
    }

    [Fact]
    public async Task PublicStoreDeliveryZones_ReturnsOnlyEnabledZonesForTargetStore()
    {
        var suffix = NewSuffix();
        var (storeA, settingsA) = CreateStoreWithSettings("Delivery A", $"deliv-a-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, Jod);
        var (storeB, settingsB) = CreateStoreWithSettings("Delivery B", $"deliv-b-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, Jod);
        var storeDisabled = Store.Create(
            Guid.NewGuid(),
            "Delivery Off",
            $"deliv-off-{suffix}",
            StoreType.OnlineOnly,
            StoreStatus.Active,
            DateTimeOffset.UtcNow);
        var settingsDisabled = StoreSettings.Create(
            Guid.NewGuid(),
            storeDisabled,
            Jod,
            "Asia/Amman",
            deliveryEnabled: false,
            pickupEnabled: false);

        var enabledZoneZ = DeliveryZone.Create(Guid.NewGuid(), storeA.Id, "Zarqa", 3.500m, settingsA, Jod, DateTimeOffset.UtcNow);
        var enabledZoneA = DeliveryZone.Create(Guid.NewGuid(), storeA.Id, "Abdoun", 2.000m, settingsA, Jod, DateTimeOffset.UtcNow);
        var disabledZone = DeliveryZone.Create(Guid.NewGuid(), storeA.Id, "Irbid", 5.000m, settingsA, Jod, DateTimeOffset.UtcNow);
        disabledZone.SetEnabled(false);

        var otherStoreZone = DeliveryZone.Create(Guid.NewGuid(), storeB.Id, "Other Store Zone", 1.500m, settingsB, Jod, DateTimeOffset.UtcNow);
        var disabledStoreModeZone = DeliveryZone.Create(Guid.NewGuid(), storeDisabled.Id, "Disabled Mode Zone", 2.000m, settingsDisabled, Jod, DateTimeOffset.UtcNow);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.AddRange(storeA, storeB, storeDisabled);
            db.StoreSettings.AddRange(settingsA, settingsB, settingsDisabled);
            db.DeliveryZones.AddRange(enabledZoneZ, enabledZoneA, disabledZone, otherStoreZone, disabledStoreModeZone);
            await db.SaveChangesAsync();
        }

        try
        {
            using var client = _fixture.CreateHttpsClient();

            var response = await client.GetAsync($"/api/stores/{storeA.Slug}/delivery-zones");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            var payload = await response.Content.ReadFromJsonAsync<PublicDeliveryZonesResponse>(JsonOptions);
            Assert.NotNull(payload);
            Assert.True(payload!.DeliveryEnabled);
            Assert.Equal("JOD", payload.CurrencyCode);
            Assert.Collection(
                payload.Zones,
                first =>
                {
                    Assert.Equal(enabledZoneA.Id, first.Id);
                    Assert.Equal("Abdoun", first.Name);
                    Assert.Equal(2.000m, first.FlatFee);
                },
                second =>
                {
                    Assert.Equal(enabledZoneZ.Id, second.Id);
                    Assert.Equal("Zarqa", second.Name);
                    Assert.Equal(3.500m, second.FlatFee);
                });

            var disabledModeResponse = await client.GetAsync($"/api/stores/{storeDisabled.Slug}/delivery-zones");
            Assert.Equal(HttpStatusCode.OK, disabledModeResponse.StatusCode);

            var disabledModePayload = await disabledModeResponse.Content.ReadFromJsonAsync<PublicDeliveryZonesResponse>(JsonOptions);
            Assert.NotNull(disabledModePayload);
            Assert.False(disabledModePayload!.DeliveryEnabled);
            Assert.Empty(disabledModePayload.Zones);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeA.Id, storeB.Id, storeDisabled.Id);
        }
    }

    [Fact]
    public async Task MerchantServices_EnforceTenantIsolationAndUpdateCatalogAndDeliveryZones()
    {
        var suffix = NewSuffix();
        var (storeA, settingsA) = CreateStoreWithSettings("Merch A", $"merch-a-{suffix}", StoreType.Physical, StoreStatus.Active, Jod);
        var (storeB, settingsB) = CreateStoreWithSettings("Merch B", $"merch-b-{suffix}", StoreType.Physical, StoreStatus.Active, Jod);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.AddRange(storeA, storeB);
            db.StoreSettings.AddRange(settingsA, settingsB);
            await db.SaveChangesAsync();
        }

        try
        {
            await using var scope = _fixture.CreateAsyncScope();
            var storeService = scope.ServiceProvider.GetRequiredService<IMerchantStoreService>();
            var catalogService = scope.ServiceProvider.GetRequiredService<IMerchantCatalogService>();

            var settingsBefore = await storeService.GetSettingsAsync(storeA.Id, CancellationToken.None);
            Assert.NotNull(settingsBefore);

            Assert.NotNull(await storeService.UpdateBrandingAsync(
                storeA.Id,
                new UpdateStoreBrandingCommand("Merch A Updated", "https://cdn.example/a.png", "#0F172A", "a@example.com", "+962790000001"),
                IfMatchPrecondition.FromVersion(settingsBefore!.StoreVersion),
                CancellationToken.None));

            Assert.NotNull(await storeService.UpdateAddressesAsync(
                storeA.Id,
                new UpdateStoreAddressesCommand("Al-Weibdeh, Amman", "Warehouse 12"),
                IfMatchPrecondition.FromVersion(settingsBefore.SettingsVersion),
                CancellationToken.None));

            var zone = await storeService.CreateDeliveryZoneAsync(
                storeA.Id,
                new CreateDeliveryZoneCommand("Shmeisani", 2.750m, true),
                CancellationToken.None);

            // Cross-tenant storeB cannot mutate storeA's zone
            var crossTenantZoneUpdate = await storeService.UpdateDeliveryZoneAsync(
                storeB.Id,
                zone.Id,
                new UpdateDeliveryZoneCommand(1.000m, false),
                IfMatchPrecondition.FromVersion(zone.Version),
                CancellationToken.None);
            Assert.Null(crossTenantZoneUpdate);

            var category = await catalogService.CreateCategoryAsync(
                storeA.Id,
                new CreateCategoryCommand("Roasts", "roasts", 1, true),
                CancellationToken.None);

            var product = await catalogService.CreateProductAsync(
                storeA.Id,
                new CreateProductCommand(category.Id, "House Blend", "Smooth roast", $"HB-{suffix}", 9.500m, ProductStatus.Draft, 12),
                CancellationToken.None);
            Assert.Equal(ProductStatus.Draft, product.Status);
            Assert.Equal(12, product.OnHand);

            // Cross-tenant storeB cannot publish or update storeA's product or stock
            Assert.Null(await catalogService.PublishProductAsync(storeB.Id, product.Id, IfMatchPrecondition.FromVersion(product.ProductVersion), CancellationToken.None));
            Assert.Null(await catalogService.SetInventoryOnHandAsync(storeB.Id, product.Id, 0, IfMatchPrecondition.FromVersion(product.InventoryVersion), CancellationToken.None));

            Assert.NotNull(await catalogService.PublishProductAsync(storeA.Id, product.Id, IfMatchPrecondition.FromVersion(product.ProductVersion), CancellationToken.None));
            Assert.NotNull(await catalogService.SetInventoryOnHandAsync(storeA.Id, product.Id, 20, IfMatchPrecondition.FromVersion(product.InventoryVersion), CancellationToken.None));

            using var client = _fixture.CreateHttpsClient();
            var catalogResponse = await client.GetAsync($"/api/stores/{storeA.Slug}/catalog/products");
            Assert.Equal(HttpStatusCode.OK, catalogResponse.StatusCode);
            var catalogPayload = await catalogResponse.Content.ReadFromJsonAsync<CatalogProductsResponse>(JsonOptions);
            Assert.NotNull(catalogPayload);
            var published = Assert.Single(catalogPayload!.Items);
            Assert.Equal(product.Id, published.Id);
            Assert.True(published.IsAvailable);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeA.Id, storeB.Id);
        }
    }

    [Fact]
    public async Task OpenApiDocument_InDevelopment_IncludesPublicEndpointsAndProblemResponses()
    {
        using var client = _fixture.CreateHttpsClient();
        using var response = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var openApiJson = await response.Content.ReadAsStringAsync();
        Assert.Contains("/api/stores/{slug}", openApiJson, StringComparison.Ordinal);
        Assert.Contains("/api/stores/{slug}/delivery-zones", openApiJson, StringComparison.Ordinal);
        Assert.Contains("/api/stores/{slug}/catalog/categories", openApiJson, StringComparison.Ordinal);
        Assert.Contains("/api/stores/{slug}/catalog/products", openApiJson, StringComparison.Ordinal);
        Assert.Contains("/api/stores/{slug}/catalog/products/{productId}", openApiJson, StringComparison.Ordinal);
        Assert.Contains("\"404\"", openApiJson, StringComparison.Ordinal);
        Assert.Contains("\"400\"", openApiJson, StringComparison.Ordinal);
        Assert.Contains("application/problem+json", openApiJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PlatformStoreLifecycle_AndProductImages_EnforceVisibilityAndTenantIsolation()
    {
        var suffix = NewSuffix();
        Guid createdStoreId = Guid.Empty;

        try
        {
            await using var scope = _fixture.CreateAsyncScope();
            var platformService = await F01bTestActorHelper.CreateAuthenticatedPlatformStoreServiceAsync(scope.ServiceProvider);
            var catalogService = scope.ServiceProvider.GetRequiredService<IMerchantCatalogService>();

            var created = await platformService.CreateStoreAsync(
                new CreateStoreCommand(
                    "Lifecycle Roastery",
                    $"lifecycle-{suffix}",
                    StoreType.Physical,
                    "JOD",
                    "Asia/Amman",
                    DeliveryEnabled: true,
                    PickupEnabled: true,
                    PublicAddress: "Amman Blvd",
                    FulfillmentAddress: "Dock 7"),
                CancellationToken.None);
            createdStoreId = created.Id;

            using var client = _fixture.CreateHttpsClient();

            // PendingApproval store is not publicly accessible
            var pendingResponse = await client.GetAsync($"/api/stores/{created.Slug}");
            Assert.Equal(HttpStatusCode.NotFound, pendingResponse.StatusCode);

            // Approve makes store publicly accessible
            Assert.True(await platformService.ApproveStoreAsync(created.Id, CancellationToken.None));
            var activeResponse = await client.GetAsync($"/api/stores/{created.Slug}");
            Assert.Equal(HttpStatusCode.OK, activeResponse.StatusCode);

            // Add category, published product, and ordered gallery images
            var category = await catalogService.CreateCategoryAsync(
                created.Id,
                new CreateCategoryCommand("Beans", "beans", 1, true),
                CancellationToken.None);
            var product = await catalogService.CreateProductAsync(
                created.Id,
                new CreateProductCommand(category.Id, "Single Origin", "Floral", $"SO-{suffix}", 14.000m, ProductStatus.Published, 5),
                CancellationToken.None);

            var img2 = await catalogService.AddProductImageAsync(
                created.Id,
                product.Id,
                new AddProductImageCommand("https://cdn.example/2.png", SortOrder: 2, AltText: "Second"),
                CancellationToken.None);
            var img1 = await catalogService.AddProductImageAsync(
                created.Id,
                product.Id,
                new AddProductImageCommand("https://cdn.example/1.png", SortOrder: 1, AltText: "First"),
                CancellationToken.None);
            Assert.NotNull(img1);
            Assert.NotNull(img2);

            await Assert.ThrowsAsync<StoreOperationException>(() => catalogService.AddProductImageAsync(
                created.Id,
                product.Id,
                new AddProductImageCommand("https://cdn.example/duplicate.png", SortOrder: 2),
                CancellationToken.None));
            var unchangedImages = await catalogService.GetProductImagesAsync(created.Id, product.Id, CancellationToken.None);
            Assert.Equal(2, unchangedImages?.Count);

            // Cross-tenant image add/remove is rejected
            Assert.Null(await catalogService.AddProductImageAsync(
                Guid.NewGuid(),
                product.Id,
                new AddProductImageCommand("https://cdn.example/x.png"),
                CancellationToken.None));
            Assert.False(await catalogService.RemoveProductImageAsync(
                Guid.NewGuid(),
                product.Id,
                img1!.Id,
                CancellationToken.None));

            var details = await client.GetFromJsonAsync<CatalogProductDetailsDto>(
                $"/api/stores/{created.Slug}/catalog/products/{product.Id}",
                JsonOptions);
            Assert.NotNull(details);
            Assert.Collection(
                details!.Images,
                first => Assert.Equal("https://cdn.example/1.png", first.ImageUrl),
                second => Assert.Equal("https://cdn.example/2.png", second.ImageUrl));

            Assert.True(await catalogService.RemoveProductImageAsync(created.Id, product.Id, img2!.Id, CancellationToken.None));

            // Suspend hides store publicly again
            Assert.True(await platformService.SuspendStoreAsync(created.Id, CancellationToken.None));
            var suspendedResponse = await client.GetAsync($"/api/stores/{created.Slug}");
            Assert.Equal(HttpStatusCode.NotFound, suspendedResponse.StatusCode);
        }
        finally
        {
            if (createdStoreId != Guid.Empty)
            {
                await _fixture.DeleteStoresAsync(createdStoreId);
            }
        }
    }

    [Fact]
    public async Task CatalogFilterFacets_CombinesPriceAndStockAggregates_IntoTwoReads()
    {
        var suffix = NewSuffix();
        var now = DateTimeOffset.UtcNow;
        var (store, settings) = CreateStoreWithSettings(
            $"Facet Aggregate {suffix}",
            $"facet-aggregate-{suffix}",
            StoreType.OnlineOnly,
            StoreStatus.Active,
            Jod);
        var category = Category.Create(
            Guid.NewGuid(),
            store.Id,
            "Facet Products",
            $"facet-products-{suffix}",
            isActive: true,
            sortOrder: 1);
        var inStockProduct = Product.Create(
            Guid.NewGuid(),
            store.Id,
            category.Id,
            "In Stock Product",
            10m,
            settings,
            Jod,
            ProductStatus.Published,
            now,
            sku: $"FACET-{suffix}-1");
        var outOfStockProduct = Product.Create(
            Guid.NewGuid(),
            store.Id,
            category.Id,
            "Out Of Stock Product",
            20m,
            settings,
            Jod,
            ProductStatus.Published,
            now,
            sku: $"FACET-{suffix}-2");

        await using (var seedDb = _fixture.CreateDbContext())
        {
            seedDb.Stores.Add(store);
            seedDb.StoreSettings.Add(settings);
            seedDb.Categories.Add(category);
            seedDb.Products.AddRange(inStockProduct, outOfStockProduct);
            seedDb.InventoryItems.AddRange(
                InventoryItem.Create(Guid.NewGuid(), store.Id, inStockProduct.Id, 5, 0),
                InventoryItem.Create(Guid.NewGuid(), store.Id, outOfStockProduct.Id, 0, 0));
            await seedDb.SaveChangesAsync();
        }

        try
        {
            var counter = new ProductSelectCommandCounter();
            var options = new DbContextOptionsBuilder<RetailFlowDbContext>()
                .UseSqlServer(_fixture.ConnectionString)
                .AddInterceptors(counter)
                .Options;

            await using var measuredDb = new RetailFlowDbContext(options);
            var service = new PublicCatalogQueryService(measuredDb);
            var storeContext = new StoreRequestContext(
                store.Id,
                store.Name,
                store.Slug,
                store.StoreType,
                settings.CurrencyCode,
                store.MerchantAccountId,
                MerchantAccountStatus.Active);

            var facets = await service.GetFilterFacetsAsync(storeContext, null, CancellationToken.None);

            Assert.Equal(10m, facets.PriceRange.Min);
            Assert.Equal(20m, facets.PriceRange.Max);
            Assert.Equal(1, facets.InStockCount);
            Assert.Equal(1, facets.OutOfStockCount);
            Assert.Equal(8, counter.ProductSelectCommands);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    private sealed class ProductSelectCommandCounter : DbCommandInterceptor
    {
        public int ProductSelectCommands { get; private set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            var commandText = command.CommandText.TrimStart();
            if (commandText.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase)
                && commandText.Contains("[Products]", StringComparison.OrdinalIgnoreCase))
            {
                ProductSelectCommands++;
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    [Fact]
    public void VisibleCategoryResolver_MemoizesAncestorChains_AndPreservesVisibilityRules()
    {
        var rootId = Guid.NewGuid();
        var childId = Guid.NewGuid();
        var grandchildId = Guid.NewGuid();
        var inactiveParentId = Guid.NewGuid();
        var hiddenChildId = Guid.NewGuid();
        var missingParentId = Guid.NewGuid();
        var missingChildId = Guid.NewGuid();
        var cycleAId = Guid.NewGuid();
        var cycleBId = Guid.NewGuid();
        var cycleChildId = Guid.NewGuid();

        var categories = new List<PublicCatalogQueryService.CategoryNode>
        {
            new(rootId, "Root", "root", 0, null, null, null, null, null, true),
            new(childId, "Child", "child", 1, rootId, null, null, null, null, true),
            new(grandchildId, "Grandchild", "grandchild", 2, childId, null, null, null, null, true),
            new(inactiveParentId, "Inactive", "inactive", 3, null, null, null, null, null, false),
            new(hiddenChildId, "Hidden child", "hidden-child", 4, inactiveParentId, null, null, null, null, true),
            new(missingChildId, "Missing parent", "missing-parent", 5, missingParentId, null, null, null, null, true),
            new(cycleAId, "Cycle A", "cycle-a", 6, cycleBId, null, null, null, null, true),
            new(cycleBId, "Cycle B", "cycle-b", 7, cycleAId, null, null, null, null, true),
            new(cycleChildId, "Cycle child", "cycle-child", 8, cycleAId, null, null, null, null, true)
        };

        // A deep active branch verifies the resolver is iterative and handles hierarchies
        // deeper than the separate saved-products traversal limit.
        var deepNodeIds = new List<Guid>();
        Guid? parentId = null;
        for (var index = 0; index < 256; index++)
        {
            var id = Guid.NewGuid();
            deepNodeIds.Add(id);
            categories.Add(new PublicCatalogQueryService.CategoryNode(id, $"Deep {index}", $"deep-{index}", index, parentId, null, null, null, null, true));
            parentId = id;
        }

        var visible = PublicCatalogQueryService.ResolveVisibleCategoryNodes(categories);
        var visibleIds = visible.Select(category => category.Id).ToHashSet();

        Assert.Contains(rootId, visibleIds);
        Assert.Contains(childId, visibleIds);
        Assert.Contains(grandchildId, visibleIds);
        Assert.DoesNotContain(inactiveParentId, visibleIds);
        Assert.DoesNotContain(hiddenChildId, visibleIds);
        Assert.DoesNotContain(missingChildId, visibleIds);
        var sharedVisibleIds = CategoryHierarchyResolver.ResolveVisibleCategoryIds(
            categories.Select(category => new CategoryHierarchyNode(
                category.Id, category.ParentCategoryId, category.IsActive)).ToArray());
        Assert.True(visibleIds.SetEquals(sharedVisibleIds));
        Assert.DoesNotContain(cycleAId, visibleIds);
        Assert.DoesNotContain(cycleBId, visibleIds);
        Assert.DoesNotContain(cycleChildId, visibleIds);
        Assert.All(deepNodeIds, id => Assert.Contains(id, visibleIds));
        Assert.Equal(3 + deepNodeIds.Count, visible.Count);

        var directCounts = new Dictionary<Guid, int>
        {
            [rootId] = 1,
            [childId] = 2,
            [grandchildId] = 3
        };
        foreach (var id in deepNodeIds)
        {
            directCounts[id] = 1;
        }

        var subtreeCounts = PublicCatalogQueryService.CalculateCategorySubtreeCounts(visible, directCounts);
        Assert.Equal(6, subtreeCounts[rootId]);
        Assert.Equal(5, subtreeCounts[childId]);
        Assert.Equal(3, subtreeCounts[grandchildId]);
        Assert.Equal(256, subtreeCounts[deepNodeIds[0]]);
    }

    private static string NewSuffix() => Guid.NewGuid().ToString("N")[..8];
}

public sealed class CatalogSqlTestFixture : IAsyncLifetime
{
    private DisposableSqlTestDatabase? _ownedDatabase;
    private WebApplicationFactory<Program>? _factory;
    private Func<Task>? _factoryDisposeOverride;

    public string ConnectionString { get; private set; } = string.Empty;
    public string DatabaseName => _ownedDatabase?.DatabaseName ?? string.Empty;
    internal DisposableSqlTestDatabase? OwnedDatabaseForTest => _ownedDatabase;

    internal static CatalogSqlTestFixture CreateForCleanupTest(
        DisposableSqlTestDatabase ownedDatabase,
        Func<Task> factoryDisposeOverride) =>
        new()
        {
            _ownedDatabase = ownedDatabase,
            _factoryDisposeOverride = factoryDisposeOverride,
            ConnectionString = ownedDatabase.TargetConnectionString
        };

    public async Task InitializeAsync()
    {
        var (ownedDatabase, isMigrated) = await MigratedSqlTestDatabaseTemplate.CreateMigratedDatabaseAsync();
        try
        {
            _ownedDatabase = ownedDatabase;
            ConnectionString = ownedDatabase.TargetConnectionString;

            _factory = new WebApplicationFactory<Program>()
                .WithWebHostBuilder(builder =>
                {
                    builder.UseEnvironment("Development");
                    builder.ConfigureAppConfiguration((_, config) =>
                    {
                        config.AddInMemoryCollection(new Dictionary<string, string?>
                        {
                            ["AllowedHosts"] = "localhost",
                            ["RETAILFLOW_CONNECTION"] = ConnectionString,
                            ["ConnectionStrings:RetailFlow"] = ConnectionString,
                            ["PlatformSecurity:RequireAdminMfa"] = "false",
                            ["PlatformSecurity:RequireMerchantMfa"] = "false",
                            ["RateLimiting:PermitLimit"] = "5000",
                            ["RateLimiting:AuthPermitLimit"] = "5000"
                        });
                    });
                });

            if (!isMigrated)
            {
                await using var db = CreateDbContext();
                await db.Database.MigrateAsync();
            }
        }
        catch (Exception initEx)
        {
            try
            {
                await DisposeAsync();
            }
            catch (Exception cleanupEx)
            {
                throw new AggregateException(
                    "Fixture initialization failed and cleanup also encountered an error.",
                    initEx,
                    cleanupEx);
            }

            throw;
        }
    }

    public async Task DisposeAsync()
    {
        Exception? factoryException = null;
        Exception? databaseException = null;

        try
        {
            if (_factoryDisposeOverride is not null)
            {
                await _factoryDisposeOverride();
                _factoryDisposeOverride = null;
            }
            else if (_factory is not null)
            {
                await _factory.DisposeAsync();
                _factory = null;
            }
        }
        catch (Exception ex)
        {
            factoryException = ex;
        }

        if (_ownedDatabase is not null)
        {
            try
            {
                await _ownedDatabase.DisposeAsync();
                if (!_ownedDatabase.OwnsDatabase)
                {
                    _ownedDatabase = null;
                }
            }
            catch (Exception ex)
            {
                databaseException = ex;
            }
        }

        if (factoryException is not null && databaseException is not null)
        {
            throw new AggregateException(
                "Both WebApplicationFactory disposal and disposable SQL database cleanup failed.",
                factoryException,
                databaseException);
        }

        if (factoryException is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(factoryException).Throw();
        }

        if (databaseException is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(databaseException).Throw();
        }
    }

    public HttpClient CreateHttpsClient()
    {
        var factory = _factory ?? throw new InvalidOperationException("Fixture is not initialized.");
        return factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });
    }

    public WebApplicationFactory<Program> CreateProductionFactory(string? connectionStringOverride = null)
    {
        var effectiveConnection = connectionStringOverride ?? ConnectionString;
        return new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Production");
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    var values = new Dictionary<string, string?>
                    {
                        ["RETAILFLOW_CONNECTION"] = effectiveConnection,
                        ["ConnectionStrings:RetailFlow"] = effectiveConnection,
                        ["Email:RequireConfiguredInProduction"] = "false"
                    };
                    TestPortalOriginsHelper.ApplyDefaultPortalOrigins(values);
                    TestDataProtectionCertHelper.ApplyTestCertificate(values);
                    TestRedisConfigurationHelper.ApplyTestRedisConfig(values);
                    config.AddInMemoryCollection(values);
                });
                TestRedisConfigurationHelper.UseInMemoryRateLimiterForTestOnly(builder);
                TestPlatformAuditLogPermissionHelper.UseAuthorizedGateForTestOnly(builder);
            });
    }

    public Microsoft.Extensions.DependencyInjection.AsyncServiceScope CreateAsyncScope()
    {
        var factory = _factory ?? throw new InvalidOperationException("Fixture is not initialized.");
        return factory.Services.CreateAsyncScope();
    }

    public RetailFlowDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<RetailFlowDbContext>()
            .UseSqlServer(ConnectionString)
            .Options;
        return new RetailFlowDbContext(options);
    }

    public async Task DeleteUsersAsync(params Guid[] userIds)
    {
        if (userIds.Length == 0)
        {
            return;
        }

        await using var db = CreateDbContext();
        await db.SessionTickets.Where(t => userIds.Contains(t.UserId)).ExecuteDeleteAsync();
        await db.Database.ExecuteSqlRawAsync(
            "DISABLE TRIGGER dbo.TR_StoreMemberships_PreventDelete ON dbo.StoreMemberships; DISABLE TRIGGER dbo.TR_MerchantAccountMemberships_PreventDelete ON dbo.MerchantAccountMemberships;");
        try
        {
            var accountMembershipIds = await db.MerchantAccountMemberships
                .Where(m => userIds.Contains(m.UserId))
                .Select(m => m.Id)
                .ToArrayAsync();
            var storeMembershipIds = accountMembershipIds.Length == 0
                ? []
                : await db.StoreMemberships
                    .Where(m => accountMembershipIds.Contains(m.MerchantAccountMembershipId))
                    .Select(m => m.Id)
                    .ToArrayAsync();

            if (storeMembershipIds.Length > 0)
            {
                await db.MembershipAuditLogs
                    .Where(x => x.StoreMembershipId.HasValue && storeMembershipIds.Contains(x.StoreMembershipId.Value))
                    .ExecuteDeleteAsync();
                await db.StoreMemberships
                    .Where(x => storeMembershipIds.Contains(x.Id))
                    .ExecuteDeleteAsync();
            }

            if (accountMembershipIds.Length > 0)
            {
                await db.MembershipAuditLogs
                    .Where(x => x.MerchantAccountMembershipId.HasValue && accountMembershipIds.Contains(x.MerchantAccountMembershipId.Value))
                    .ExecuteDeleteAsync();
                await db.MerchantAccountMemberships
                    .Where(x => accountMembershipIds.Contains(x.Id))
                    .ExecuteDeleteAsync();
            }

            await db.MembershipAuditLogs
                .Where(x => userIds.Contains(x.ActorUserId))
                .ExecuteDeleteAsync();
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync(
                "ENABLE TRIGGER dbo.TR_StoreMemberships_PreventDelete ON dbo.StoreMemberships; ENABLE TRIGGER dbo.TR_MerchantAccountMemberships_PreventDelete ON dbo.MerchantAccountMemberships;");
        }

        await db.Users.Where(u => userIds.Contains(u.Id)).ExecuteDeleteAsync();
    }

    public async Task DeleteStoresAsync(params Guid[] storeIds)
    {
        if (storeIds.Length == 0)
        {
            return;
        }

        await using var db = CreateDbContext();
        await db.MerchantNotifications.Where(x => storeIds.Contains(x.StoreId)).ExecuteDeleteAsync();
        await db.MerchantNotificationOutboxMessages.Where(x => storeIds.Contains(x.StoreId)).ExecuteDeleteAsync();
        await db.CustomerReturnItems.Where(x => storeIds.Contains(x.StoreId)).ExecuteDeleteAsync();
        await db.CustomerReturns.Where(x => storeIds.Contains(x.StoreId)).ExecuteDeleteAsync();
        // Test-only cleanup for this disposable SQL database: business writes remain protected
        // by the append-only trigger; disable it only around fixture-owned row removal.
        await db.Database.ExecuteSqlRawAsync(
            "DISABLE TRIGGER dbo.TR_CodCollectionLedgerEntries_AppendOnly ON dbo.CodCollectionLedgerEntries;");
        try
        {
            await db.CodCollectionLedgerEntries.Where(x => storeIds.Contains(x.StoreId)).ExecuteDeleteAsync();
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync(
                "ENABLE TRIGGER dbo.TR_CodCollectionLedgerEntries_AppendOnly ON dbo.CodCollectionLedgerEntries;");
        }
        await db.CashReconciliationSessions.Where(x => storeIds.Contains(x.StoreId)).ExecuteDeleteAsync();
        await db.StockCountLines.Where(x => storeIds.Contains(x.StoreId)).ExecuteDeleteAsync();
        await db.StockCountSessions.Where(x => storeIds.Contains(x.StoreId)).ExecuteDeleteAsync();
        await db.MerchantSavedOrderViews.Where(x => storeIds.Contains(x.StoreId)).ExecuteDeleteAsync();
        await db.InventoryAdjustments.Where(x => storeIds.Contains(x.StoreId)).ExecuteDeleteAsync();
        await db.FulfillmentAttemptItems.Where(x => storeIds.Contains(x.StoreId)).ExecuteDeleteAsync();
        await db.FulfillmentAttempts.Where(x => storeIds.Contains(x.StoreId)).ExecuteDeleteAsync();
        await db.OrderStatusHistories.Where(x => storeIds.Contains(x.StoreId)).ExecuteDeleteAsync();
        await db.OrderItems.Where(x => storeIds.Contains(x.StoreId)).ExecuteDeleteAsync();
        // M3 (FK_CheckoutRequests_Orders_StoreId_OrderId) enforces NO ACTION, so dependent CheckoutRequests must be deleted before Orders.
        await db.CheckoutRequests.Where(x => storeIds.Contains(x.StoreId)).ExecuteDeleteAsync();
        await db.Orders.Where(x => storeIds.Contains(x.StoreId)).ExecuteDeleteAsync();
        await db.CartItems.Where(x => storeIds.Contains(x.StoreId)).ExecuteDeleteAsync();
        await db.Carts.Where(x => storeIds.Contains(x.StoreId)).ExecuteDeleteAsync();
        await db.SessionTickets.Where(x => x.StoreId.HasValue && storeIds.Contains(x.StoreId.Value)).ExecuteDeleteAsync();
        await db.MfaChallenges.Where(x => storeIds.Contains(x.StoreId)).ExecuteDeleteAsync();
        await db.MerchantInvitations.Where(x => x.StoreId.HasValue && storeIds.Contains(x.StoreId.Value)).ExecuteDeleteAsync();
        await db.MembershipAuditLogs.Where(x => x.StoreId.HasValue && storeIds.Contains(x.StoreId.Value)).ExecuteDeleteAsync();
        await db.Database.ExecuteSqlRawAsync(
            "DISABLE TRIGGER dbo.TR_StoreMemberships_PreventDelete ON dbo.StoreMemberships; DISABLE TRIGGER dbo.TR_MerchantAccountMemberships_PreventDelete ON dbo.MerchantAccountMemberships;");
        try
        {
            var storeMembershipIds = await db.StoreMemberships
                .Where(x => storeIds.Contains(x.StoreId))
                .Select(x => x.Id)
                .ToArrayAsync();
            var accountMembershipIds = await db.StoreMemberships
                .Where(x => storeIds.Contains(x.StoreId))
                .Select(x => x.MerchantAccountMembershipId)
                .Distinct()
                .ToArrayAsync();
            var storeUserIds = await db.Users
                .Where(x => x.StoreId.HasValue && storeIds.Contains(x.StoreId.Value))
                .Select(x => x.Id)
                .ToArrayAsync();

            if (storeMembershipIds.Length > 0)
            {
                await db.MembershipAuditLogs
                    .Where(x => x.StoreMembershipId.HasValue && storeMembershipIds.Contains(x.StoreMembershipId.Value))
                    .ExecuteDeleteAsync();
            }

            if (storeUserIds.Length > 0)
            {
                await db.MembershipAuditLogs
                    .Where(x => storeUserIds.Contains(x.ActorUserId))
                    .ExecuteDeleteAsync();
            }

            await db.StoreMemberships.Where(x => storeIds.Contains(x.StoreId)).ExecuteDeleteAsync();

            if (accountMembershipIds.Length > 0)
            {
                await db.MembershipAuditLogs
                    .Where(x => x.MerchantAccountMembershipId.HasValue && accountMembershipIds.Contains(x.MerchantAccountMembershipId.Value))
                    .ExecuteDeleteAsync();
                await db.MerchantAccountMemberships
                    .Where(x => accountMembershipIds.Contains(x.Id))
                    .ExecuteDeleteAsync();
            }

            if (storeUserIds.Length > 0)
            {
                var remainingAccountMemberships = await db.MerchantAccountMemberships
                    .Where(x => storeUserIds.Contains(x.UserId))
                    .Select(x => x.Id)
                    .ToArrayAsync();
                if (remainingAccountMemberships.Length > 0)
                {
                    await db.MembershipAuditLogs
                        .Where(x => x.MerchantAccountMembershipId.HasValue && remainingAccountMemberships.Contains(x.MerchantAccountMembershipId.Value))
                        .ExecuteDeleteAsync();
                    await db.MerchantAccountMemberships
                        .Where(x => remainingAccountMemberships.Contains(x.Id))
                        .ExecuteDeleteAsync();
                }
            }
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync(
                "ENABLE TRIGGER dbo.TR_StoreMemberships_PreventDelete ON dbo.StoreMemberships; ENABLE TRIGGER dbo.TR_MerchantAccountMemberships_PreventDelete ON dbo.MerchantAccountMemberships;");
        }
        await db.Users.Where(x => x.StoreId.HasValue && storeIds.Contains(x.StoreId.Value)).ExecuteDeleteAsync();
        await db.CustomerSavedProducts.Where(x => storeIds.Contains(x.StoreId)).ExecuteDeleteAsync();
        await db.ProductSpecifications.Where(x => storeIds.Contains(x.StoreId)).ExecuteDeleteAsync();
        await db.ProductImages.Where(x => storeIds.Contains(x.StoreId)).ExecuteDeleteAsync();
        await db.InventoryItems.Where(x => storeIds.Contains(x.StoreId)).ExecuteDeleteAsync();
        await db.ProductVariantOptionValues.Where(x => storeIds.Contains(x.StoreId)).ExecuteDeleteAsync();
        await db.ProductVariants.Where(x => storeIds.Contains(x.StoreId)).ExecuteDeleteAsync();
        await db.ProductOptions.Where(x => storeIds.Contains(x.StoreId)).ExecuteDeleteAsync();
        await db.Products.Where(x => storeIds.Contains(x.StoreId)).ExecuteDeleteAsync();
        await db.Brands.Where(x => storeIds.Contains(x.StoreId)).ExecuteDeleteAsync();
        await db.Categories.Where(x => storeIds.Contains(x.StoreId)).ExecuteDeleteAsync();
        await db.DeliveryZones.Where(x => storeIds.Contains(x.StoreId)).ExecuteDeleteAsync();
        await db.StoreSettings.Where(x => storeIds.Contains(x.StoreId)).ExecuteDeleteAsync();
        await db.Stores.Where(x => storeIds.Contains(x.Id)).ExecuteDeleteAsync();
    }
}
