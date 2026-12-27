using System.Data.SqlTypes;
using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Finance;
using RetailFlow.Domain.Inventory;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Finance;
using RetailFlow.Infrastructure.Inventory;
using Xunit;

namespace RetailFlow.Api.IntegrationTests;

public sealed class AuditRemediationRegressionTests : IClassFixture<CatalogSqlTestFixture>
{
    private static readonly Currency Jod = Currency.Create("JOD", "400", 3);
    private readonly CatalogSqlTestFixture _fixture;

    public AuditRemediationRegressionTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task StockCountService_GetSessionsAsync_OrdersDeterministicallyOnTiedCreatedAtUtc()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var tiedTimestamp = new DateTimeOffset(2026, 12, 27, 10, 0, 0, TimeSpan.Zero);
        var store = Store.Create(Guid.NewGuid(), "Tie Stock", $"tie-sc-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, tiedTimestamp);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false);
        var category = Category.Create(Guid.NewGuid(), store.Id, "Cat", $"cat-{suffix}", true, 1);
        var product = Product.Create(Guid.NewGuid(), store.Id, category.Id, "Item", 10m, settings, Jod, ProductStatus.Published, tiedTimestamp, sku: $"SKU-{suffix}");
        var actorId = Guid.NewGuid();
        var ids = Enumerable.Range(0, 4).Select(_ => Guid.NewGuid()).ToArray();

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            db.Categories.Add(category);
            db.Products.Add(product);
            foreach (var id in ids)
            {
                var line = StockCountLine.Create(Guid.NewGuid(), store.Id, id, product.Id, null, product.Name, product.Sku, 5, 0);
                db.StockCountSessions.Add(StockCountSession.Create(id, store.Id, $"tied-{id:N}"[..16], null, actorId, [line], tiedTimestamp));
            }
            await db.SaveChangesAsync();
        }

        try
        {
            await using var db = _fixture.CreateDbContext();
            var svc = new StockCountService(db, new ConstantTimeProvider(tiedTimestamp));
            var seen = new List<Guid>();
            for (var page = 1; page <= 4; page++)
            {
                var result = await svc.GetSessionsAsync(store.Id, page, 1);
                Assert.Single(result.Items);
                seen.Add(result.Items[0].Id);
            }

            Assert.Equal(ids.Length, seen.Distinct().Count());
            Assert.Equal(ids.OrderByDescending(x => new SqlGuid(x)), seen);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task FinancialOperationsService_GetSessionsAsync_OrdersDeterministicallyOnTiedOpenedAtUtc()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var tiedTimestamp = new DateTimeOffset(2026, 12, 27, 10, 0, 0, TimeSpan.Zero);
        var store = Store.Create(Guid.NewGuid(), "Tie Fin", $"tie-fin-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, tiedTimestamp);
        var actorId = Guid.NewGuid();
        var ids = Enumerable.Range(0, 4).Select(_ => Guid.NewGuid()).ToArray();

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.Add(store);
            db.StoreSettings.Add(StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false));
            foreach (var id in ids)
            {
                var session = CashReconciliationSession.Open(id, store.Id, $"tied-{id:N}"[..16], "JOD", 0m, actorId, tiedTimestamp);
                session.Close(0m, "closed", actorId, tiedTimestamp);
                db.CashReconciliationSessions.Add(session);
            }
            await db.SaveChangesAsync();
        }

        try
        {
            await using var db = _fixture.CreateDbContext();
            var svc = new FinancialOperationsService(db, new ConstantTimeProvider(tiedTimestamp));
            var seen = new List<Guid>();
            for (var page = 1; page <= 4; page++)
            {
                var result = await svc.GetSessionsAsync(store.Id, page, 1);
                Assert.Single(result.Items);
                seen.Add(result.Items[0].Id);
            }

            Assert.Equal(ids.Length, seen.Distinct().Count());
            Assert.Equal(ids.OrderByDescending(x => new SqlGuid(x)), seen);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    private sealed class ConstantTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
