using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using RetailFlow.Application.Catalog;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Orders;
using RetailFlow.Domain.Stores;

namespace RetailFlow.Api.IntegrationTests;

public sealed class WP04CartProductIntegrityTests : IClassFixture<CatalogSqlTestFixture>
{
    private readonly CatalogSqlTestFixture _fixture;

    public WP04CartProductIntegrityTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CartItem_CrossStoreOrMissingProduct_IsRejectedByCompositeForeignKey(bool missingProduct)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        Guid storeAId = Guid.Empty;
        Guid storeBId = Guid.Empty;

        try
        {
            await using (var scope = _fixture.CreateAsyncScope())
            {
                var platform = await F01bTestActorHelper.CreateAuthenticatedPlatformStoreServiceAsync(scope.ServiceProvider);
                var catalog = scope.ServiceProvider.GetRequiredService<IMerchantCatalogService>();

                var storeA = await platform.CreateStoreAsync(
                    new CreateStoreCommand("WP04 Store A", $"wp04-a-{suffix}", StoreType.OnlineOnly, "JOD", "Asia/Amman", true, false),
                    CancellationToken.None);
                storeAId = storeA.Id;

                var storeB = await platform.CreateStoreAsync(
                    new CreateStoreCommand("WP04 Store B", $"wp04-b-{suffix}", StoreType.OnlineOnly, "JOD", "Asia/Amman", true, false),
                    CancellationToken.None);
                storeBId = storeB.Id;

                var categoryB = await catalog.CreateCategoryAsync(
                    storeB.Id,
                    new CreateCategoryCommand("General B", $"wp04-cb-{suffix}", 1, true),
                    CancellationToken.None);
                var productB = await catalog.CreateProductAsync(
                    storeB.Id,
                    new CreateProductCommand(categoryB.Id, "Store B Product", null, $"WP04-B-{suffix}", 10m, ProductStatus.Published, 10),
                    CancellationToken.None);

                await using var db = _fixture.CreateDbContext();
                var cart = Cart.Create(Guid.NewGuid(), storeA.Id, Guid.NewGuid(), DateTimeOffset.UtcNow);
                db.Carts.Add(cart);
                await db.SaveChangesAsync();

                var productId = missingProduct ? Guid.NewGuid() : productB.Id;
                db.CartItems.Add(CartItem.Create(Guid.NewGuid(), storeA.Id, cart.Id, productId, 1));

                var exception = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
                var sqlException = Assert.IsType<SqlException>(exception.InnerException);
                Assert.Equal(547, sqlException.Number);
                Assert.Contains("FK_CartItems_Products_StoreId_ProductId", sqlException.Message, StringComparison.Ordinal);
            }
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeAId, storeBId);
        }
    }
}
