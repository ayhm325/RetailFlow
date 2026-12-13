using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Orders;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests;

public sealed class PublicOrderTrackingIntegrationTests : IClassFixture<CatalogSqlTestFixture>
{
    private static readonly Currency Jod = Currency.Create("JOD", "400", 3);
    private readonly CatalogSqlTestFixture _fixture;

    public PublicOrderTrackingIntegrationTests(CatalogSqlTestFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task PublicTracking_RequiresOrderNumberAndPhone_AndDoesNotExposePrivateDeliveryDetails()
    {
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var store = Store.Create(Guid.NewGuid(), $"Tracking Store {suffix}", $"tracking-{suffix}",
            StoreType.Physical, StoreStatus.Active, DateTimeOffset.UtcNow);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "UTC", deliveryEnabled: true, pickupEnabled: true);
        var category = Category.Create(Guid.NewGuid(), store.Id, "Gaming PCs", $"gaming-pcs-{suffix}", isActive: true, sortOrder: 1);
        var product = Product.Create(Guid.NewGuid(), store.Id, category.Id, "Gaming PC", 499m, settings, Jod,
            ProductStatus.Published, DateTimeOffset.UtcNow, sku: $"TRACK-{suffix}");
        var customerId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        var item = OrderItem.Create(Guid.NewGuid(), store.Id, orderId, product.Id, product.Name, product.Sku, product.Price, 1, Jod);
        var order = Order.Create(orderId, store, settings, Jod, customerId, $"RF-{suffix.ToUpperInvariant()}",
            FulfillmentMode.Pickup, [item], 0m, null, null, null, DateTimeOffset.UtcNow, "+962 79 123 4567");

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            db.Categories.Add(category);
            db.Products.Add(product);
            db.Orders.Add(order);
            await db.SaveChangesAsync();
        }

        try
        {
            using var client = _fixture.CreateHttpsClient();
            using var validResponse = await client.PostAsJsonAsync($"/api/stores/{store.Slug}/orders/track", new
            {
                orderNumber = order.OrderNumber,
                phoneNumber = "0791234567"
            });

            Assert.Equal(HttpStatusCode.OK, validResponse.StatusCode);
            Assert.True(validResponse.Headers.CacheControl?.NoStore == true);
            using var document = JsonDocument.Parse(await validResponse.Content.ReadAsStringAsync());
            var root = document.RootElement;
            Assert.Equal(order.OrderNumber, root.GetProperty("orderNumber").GetString());
            Assert.True(root.GetProperty("statusHistory").GetArrayLength() >= 1);
            Assert.False(root.TryGetProperty("deliveryAddress", out _));
            Assert.False(root.TryGetProperty("customerPhone", out _));

            using var arabicDigitsResponse = await client.PostAsJsonAsync($"/api/stores/{store.Slug}/orders/track", new
            {
                orderNumber = order.OrderNumber,
                phoneNumber = "٠٧٩١٢٣٤٥٦٧"
            });
            Assert.Equal(HttpStatusCode.OK, arabicDigitsResponse.StatusCode);

            using var invalidResponse = await client.PostAsJsonAsync($"/api/stores/{store.Slug}/orders/track", new
            {
                orderNumber = order.OrderNumber,
                phoneNumber = "0780000000"
            });
            Assert.Equal(HttpStatusCode.NotFound, invalidResponse.StatusCode);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }
}
