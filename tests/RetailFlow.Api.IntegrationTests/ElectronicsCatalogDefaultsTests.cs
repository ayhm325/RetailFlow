using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

using RetailFlow.Application.Stores;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Catalog;
using RetailFlow.Infrastructure.Stores;

using Xunit;

namespace RetailFlow.Api.IntegrationTests;

public sealed class ElectronicsCatalogDefaultsTests : IClassFixture<CatalogSqlTestFixture>
{
    private readonly CatalogSqlTestFixture _fixture;

    public ElectronicsCatalogDefaultsTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task CreateStoreAsync_CreatesBlankStore_And_AddMissing_DoesNotOverwriteMerchantCustomizations()
    {
        await using var db = _fixture.CreateDbContext();
        var dataProtection = DataProtectionProvider.Create("RetailFlow.Tests");
        var platformService = new PlatformStoreService(db, dataProtection);

        var slug = $"blank-{Guid.NewGuid():N}"[..20];
        var created = await platformService.CreateStoreAsync(
            new CreateStoreCommand(
                Name: "General Retail Store",
                Slug: slug,
                StoreType: StoreType.OnlineOnly,
                CurrencyCode: "JOD",
                TimeZoneId: "Asia/Amman",
                DeliveryEnabled: true,
                PickupEnabled: false),
            CancellationToken.None);

        try
        {
            Assert.Equal(0, await db.Categories.CountAsync(c => c.StoreId == created.Id));
            Assert.Equal(0, await db.Brands.CountAsync(b => b.StoreId == created.Id));
            Assert.Equal(0, await db.Products.CountAsync(p => p.StoreId == created.Id));

            var (cats1, brands1) = ElectronicsCatalogDefaults.AddMissing(db, created.Id);
            await db.SaveChangesAsync();
            Assert.True(cats1 > 0);
            Assert.True(brands1 > 0);

            var monitors = await db.Categories.SingleAsync(c => c.StoreId == created.Id && c.Slug == "monitors");
            monitors.Update(
                name: "Merchant Custom Displays",
                slug: "monitors",
                isActive: true,
                sortOrder: 999,
                parentCategoryId: null,
                description: "Custom description",
                imageUrl: null,
                nameAr: "شاشات مخصصة",
                iconKey: "tv");
            await db.SaveChangesAsync();

            var (cats2, brands2) = ElectronicsCatalogDefaults.AddMissing(db, created.Id);
            await db.SaveChangesAsync();
            Assert.Equal(0, cats2);
            Assert.Equal(0, brands2);

            await db.Entry(monitors).ReloadAsync();
            Assert.Equal("Merchant Custom Displays", monitors.Name);
            Assert.Equal("شاشات مخصصة", monitors.NameAr);
            Assert.Equal(999, monitors.SortOrder);
            Assert.Equal("tv", monitors.IconKey);
            Assert.Equal("Custom description", monitors.Description);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(created.Id);
        }
    }

    [Fact]
    public async Task AddMissing_FirstRunOnPartiallyPopulatedStore_PreservesPreExistingMerchantCustomizations()
    {
        await using var db = _fixture.CreateDbContext();
        var dataProtection = DataProtectionProvider.Create("RetailFlow.Tests");
        var platformService = new PlatformStoreService(db, dataProtection);

        var slug = $"partial-{Guid.NewGuid():N}"[..20];
        var created = await platformService.CreateStoreAsync(
            new CreateStoreCommand(
                Name: "Partial Retail Store",
                Slug: slug,
                StoreType: StoreType.OnlineOnly,
                CurrencyCode: "JOD",
                TimeZoneId: "Asia/Amman",
                DeliveryEnabled: true,
                PickupEnabled: false),
            CancellationToken.None);

        try
        {
            var customMonitors = RetailFlow.Domain.Catalog.Category.Create(
                Guid.NewGuid(),
                created.Id,
                name: "Merchant Displays Before Seed",
                slug: "monitors",
                isActive: true,
                sortOrder: 555,
                parentCategoryId: null,
                description: "Pre-existing description",
                imageUrl: null,
                nameAr: "شاشات التاجر",
                iconKey: "monitor-custom");
            var customAsus = RetailFlow.Domain.Catalog.Brand.Create(
                Guid.NewGuid(),
                created.Id,
                name: "ASUS Merchant Custom",
                slug: "asus",
                sortOrder: 777);

            db.Categories.Add(customMonitors);
            db.Brands.Add(customAsus);
            await db.SaveChangesAsync();

            var (cats1, brands1) = ElectronicsCatalogDefaults.AddMissing(db, created.Id);
            await db.SaveChangesAsync();
            Assert.Equal(19, cats1);
            Assert.Equal(59, brands1);

            await db.Entry(customMonitors).ReloadAsync();
            Assert.Equal("Merchant Displays Before Seed", customMonitors.Name);
            Assert.Equal("شاشات التاجر", customMonitors.NameAr);
            Assert.Equal(555, customMonitors.SortOrder);
            Assert.Equal("monitor-custom", customMonitors.IconKey);
            Assert.Equal("Pre-existing description", customMonitors.Description);

            await db.Entry(customAsus).ReloadAsync();
            Assert.Equal("ASUS Merchant Custom", customAsus.Name);
            Assert.Equal(777, customAsus.SortOrder);

            var (cats2, brands2) = ElectronicsCatalogDefaults.AddMissing(db, created.Id);
            await db.SaveChangesAsync();
            Assert.Equal(0, cats2);
            Assert.Equal(0, brands2);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(created.Id);
        }
    }
}
