using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using RetailFlow.Application.Common;
using RetailFlow.Application.Returns;
using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Fulfillment;
using RetailFlow.Domain.Inventory;
using RetailFlow.Domain.Orders;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Returns;
using Xunit;

namespace RetailFlow.Api.IntegrationTests;

public sealed class CustomerReturnIntegrityAndIdempotencyTests : IClassFixture<CatalogSqlTestFixture>
{
    private static readonly Currency Jod = Currency.Create("JOD", "400", 3);
    private readonly CatalogSqlTestFixture _fixture;

    public CustomerReturnIntegrityAndIdempotencyTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task WP04_CheckConstraints_RejectInvalidStatusRefundStatusAmountsAndDisposition_WithError547()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);
        var store = Store.Create(Guid.NewGuid(), "WP04 Store", $"wp04-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, now);
        var cat = Category.Create(Guid.NewGuid(), store.Id, "Cat", $"wp04-cat-{suffix}", true, 1);
        var orderId = Guid.NewGuid();
        var orderItemId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var validReturnId = Guid.NewGuid();
        var customerId = Guid.NewGuid();

        await using (var db = _fixture.CreateDbContext())
        {
            var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false);
            var product = Product.Create(productId, store.Id, cat.Id, "Mug", 10m, settings, Jod, ProductStatus.Published, now, sku: $"WP04-{suffix}");
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            db.Categories.Add(cat);
            db.Products.Add(product);
            db.InventoryItems.Add(InventoryItem.Create(Guid.NewGuid(), store.Id, product.Id, 10, 0));
            await db.SaveChangesAsync();

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO dbo.Orders (Id, StoreId, CustomerId, OrderNumber, FulfillmentMode, OrderStatus, FulfillmentStatus, PaymentStatus, CurrencyCode, Subtotal, DeliveryFee, Total, CreatedAtUtc, ReservationExpiresAtUtc, CustomerPhone)
                VALUES ({orderId}, {store.Id}, {customerId}, {$"RF-WP04-{suffix}"}, {1}, {(int)OrderStatus.Confirmed}, {(int)FulfillmentStatus.Delivered}, {(int)PaymentStatus.Collected}, {"JOD"}, {10m}, {0m}, {10m}, {now}, {now.AddHours(1)}, {"+962790000300"});

                INSERT INTO dbo.OrderItems (Id, StoreId, OrderId, ProductId, ProductName, UnitPrice, Quantity, LineTotal, InventoryReservationStatus)
                VALUES ({orderItemId}, {store.Id}, {orderId}, {productId}, {"Mug"}, {10m}, {1}, {10m}, {(int)InventoryReservationStatus.Committed});
                """);
        }

        try
        {
            await using var db = _fixture.CreateDbContext();

            // 1. Invalid CustomerReturns.Status (99)
            var statusEx = await Assert.ThrowsAsync<SqlException>(() =>
                db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO dbo.CustomerReturns (Id, StoreId, OrderId, CustomerId, ReturnNumber, Status, Reason, CurrencyCode, EligibleRefundAmount, RefundStatus, CreatedAtUtc, UpdatedAtUtc)
                    VALUES ({Guid.NewGuid()}, {store.Id}, {orderId}, {customerId}, {$"RET-S-{suffix}"}, {(byte)99}, {"Invalid status"}, {"JOD"}, {5m}, {(byte)1}, {now}, {now});
                    """));
            Assert.Equal(547, statusEx.Number);

            // 2. Invalid CustomerReturns.RefundStatus (99)
            var refundStatusEx = await Assert.ThrowsAsync<SqlException>(() =>
                db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO dbo.CustomerReturns (Id, StoreId, OrderId, CustomerId, ReturnNumber, Status, Reason, CurrencyCode, EligibleRefundAmount, RefundStatus, CreatedAtUtc, UpdatedAtUtc)
                    VALUES ({Guid.NewGuid()}, {store.Id}, {orderId}, {customerId}, {$"RET-R-{suffix}"}, {(byte)1}, {"Invalid refund status"}, {"JOD"}, {5m}, {(byte)99}, {now}, {now});
                    """));
            Assert.Equal(547, refundStatusEx.Number);

            // 3. Negative EligibleRefundAmount (-1)
            var negRefundEx = await Assert.ThrowsAsync<SqlException>(() =>
                db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO dbo.CustomerReturns (Id, StoreId, OrderId, CustomerId, ReturnNumber, Status, Reason, CurrencyCode, EligibleRefundAmount, RefundStatus, CreatedAtUtc, UpdatedAtUtc)
                    VALUES ({Guid.NewGuid()}, {store.Id}, {orderId}, {customerId}, {$"RET-N-{suffix}"}, {(byte)1}, {"Negative refund"}, {"JOD"}, {-1m}, {(byte)1}, {now}, {now});
                    """));
            Assert.Equal(547, negRefundEx.Number);

            // Valid zero-amount return succeeds
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO dbo.CustomerReturns (Id, StoreId, OrderId, CustomerId, ReturnNumber, Status, Reason, CurrencyCode, EligibleRefundAmount, RefundStatus, CreatedAtUtc, UpdatedAtUtc)
                VALUES ({validReturnId}, {store.Id}, {orderId}, {customerId}, {$"RET-OK-{suffix}"}, {(byte)1}, {"Valid zero"}, {"JOD"}, {0m}, {(byte)1}, {now}, {now});
                """);

            // 4. Negative CustomerReturnItems.UnitPrice (-1)
            var negPriceEx = await Assert.ThrowsAsync<SqlException>(() =>
                db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO dbo.CustomerReturnItems (Id, StoreId, CustomerReturnId, OrderItemId, ProductId, ProductName, UnitPrice, Quantity, Disposition)
                    VALUES ({Guid.NewGuid()}, {store.Id}, {validReturnId}, {orderItemId}, {productId}, {"Mug"}, {-1m}, {1}, {(byte)0});
                    """));
            Assert.Equal(547, negPriceEx.Number);

            // 5. Invalid CustomerReturnItems.Disposition (99)
            var dispEx = await Assert.ThrowsAsync<SqlException>(() =>
                db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO dbo.CustomerReturnItems (Id, StoreId, CustomerReturnId, OrderItemId, ProductId, ProductName, UnitPrice, Quantity, Disposition)
                    VALUES ({Guid.NewGuid()}, {store.Id}, {validReturnId}, {orderItemId}, {productId}, {"Mug"}, {10m}, {1}, {(byte)99});
                    """));
            Assert.Equal(547, dispEx.Number);

            // 6. Existing Quantity >= 1 constraint still enforced
            var qtyEx = await Assert.ThrowsAsync<SqlException>(() =>
                db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO dbo.CustomerReturnItems (Id, StoreId, CustomerReturnId, OrderItemId, ProductId, ProductName, UnitPrice, Quantity, Disposition)
                    VALUES ({Guid.NewGuid()}, {store.Id}, {validReturnId}, {orderItemId}, {productId}, {"Mug"}, {10m}, {0}, {(byte)0});
                    """));
            Assert.Equal(547, qtyEx.Number);

            // Valid zero UnitPrice + valid Disposition succeeds
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO dbo.CustomerReturnItems (Id, StoreId, CustomerReturnId, OrderItemId, ProductId, ProductName, UnitPrice, Quantity, Disposition)
                VALUES ({Guid.NewGuid()}, {store.Id}, {validReturnId}, {orderItemId}, {productId}, {"Mug"}, {0m}, {1}, {(byte)4});
                """);
        }
        finally
        {
            await _fixture.DeleteStoresAsync([store.Id]);
        }
    }

    [Fact]
    public async Task WP03_CreateReturnIdempotency_EnforcesKeyValidationReplayMismatchCanonicalHashAndConcurrency()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = new DateTimeOffset(2026, 12, 20, 12, 30, 0, TimeSpan.Zero);
        var store = Store.Create(Guid.NewGuid(), "WP03 Store", $"wp03-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, now);
        var cat = Category.Create(Guid.NewGuid(), store.Id, "Cat", $"wp03-cat-{suffix}", true, 1);
        var orderId = Guid.NewGuid();
        var oi1Id = Guid.NewGuid();
        var oi2Id = Guid.NewGuid();
        var p1Id = Guid.NewGuid();
        var p2Id = Guid.NewGuid();
        var customerId = Guid.NewGuid();

        await using (var db = _fixture.CreateDbContext())
        {
            var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false);
            var p1 = Product.Create(p1Id, store.Id, cat.Id, "Item One", 10m, settings, Jod, ProductStatus.Published, now, sku: $"WP03-1-{suffix}");
            var p2 = Product.Create(p2Id, store.Id, cat.Id, "Item Two", 15m, settings, Jod, ProductStatus.Published, now, sku: $"WP03-2-{suffix}");
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            db.Categories.Add(cat);
            db.Products.AddRange(p1, p2);
            db.InventoryItems.AddRange(
                InventoryItem.Create(Guid.NewGuid(), store.Id, p1.Id, 10, 0),
                InventoryItem.Create(Guid.NewGuid(), store.Id, p2.Id, 10, 0));
            await db.SaveChangesAsync();

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO dbo.Orders (Id, StoreId, CustomerId, OrderNumber, FulfillmentMode, OrderStatus, FulfillmentStatus, PaymentStatus, CurrencyCode, Subtotal, DeliveryFee, Total, CreatedAtUtc, ReservationExpiresAtUtc, CustomerPhone)
                VALUES ({orderId}, {store.Id}, {customerId}, {$"RF-WP03-{suffix}"}, {1}, {(int)OrderStatus.Confirmed}, {(int)FulfillmentStatus.Delivered}, {(int)PaymentStatus.Collected}, {"JOD"}, {100m}, {0m}, {100m}, {now}, {now.AddHours(1)}, {"+962790000301"});

                INSERT INTO dbo.OrderItems (Id, StoreId, OrderId, ProductId, ProductName, UnitPrice, Quantity, LineTotal, InventoryReservationStatus)
                VALUES
                  ({oi1Id}, {store.Id}, {orderId}, {p1Id}, {"Item One"}, {10m}, {4}, {40m}, {(int)InventoryReservationStatus.Committed}),
                  ({oi2Id}, {store.Id}, {orderId}, {p2Id}, {"Item Two"}, {15m}, {4}, {60m}, {(int)InventoryReservationStatus.Committed});
                """);
        }

        try
        {
            await using (var db = _fixture.CreateDbContext())
            {
                var svc = new CustomerReturnService(db, new FixedTimeProvider(now));
                var validCmd = new CreateCustomerReturnCommand(
                    orderId,
                    "Partial return",
                    [new CreateReturnItemInput(oi1Id, 1), new CreateReturnItemInput(oi2Id, 1)]);

                // 1. Missing, whitespace, and >128 char keys rejected
                await Assert.ThrowsAsync<ArgumentException>(() => svc.CreateReturnAsync(store.Id, validCmd, ""));
                await Assert.ThrowsAsync<ArgumentException>(() => svc.CreateReturnAsync(store.Id, validCmd, "   "));
                await Assert.ThrowsAsync<ArgumentException>(() => svc.CreateReturnAsync(store.Id, validCmd, new string('k', 129)));
            }

            // 2. Concurrent identical key + payload across 2 independent DbContexts -> 1 persisted return, same ID
            var concurrentKey = $"wp03-conc-{suffix}";
            async Task<CustomerReturnDto> CallConcurrentAsync(bool reversedOrder)
            {
                await using var db = _fixture.CreateDbContext();
                var svc = new CustomerReturnService(db, new FixedTimeProvider(now));
                var items = reversedOrder
                    ? new[] { new CreateReturnItemInput(oi2Id, 1), new CreateReturnItemInput(oi1Id, 1) }
                    : new[] { new CreateReturnItemInput(oi1Id, 1), new CreateReturnItemInput(oi2Id, 1) };
                return await svc.CreateReturnAsync(
                    store.Id,
                    new CreateCustomerReturnCommand(orderId, "  Partial return  ", items),
                    $"  {concurrentKey}  ");
            }

            var results = await Task.WhenAll(CallConcurrentAsync(false), CallConcurrentAsync(true));
            Assert.Equal(results[0].Id, results[1].Id);

            // 3. Same key with aggregated duplicate OrderItemId replays canonically
            await using (var db = _fixture.CreateDbContext())
            {
                var svc = new CustomerReturnService(db, new FixedTimeProvider(now));
                var aggregatedKey = $"wp03-agg-{suffix}";
                var aggregatedCreated = await svc.CreateReturnAsync(
                    store.Id,
                    new CreateCustomerReturnCommand(
                        orderId,
                        "Partial return",
                        [new CreateReturnItemInput(oi1Id, 1), new CreateReturnItemInput(oi1Id, 1)]),
                    aggregatedKey);
                var aggregatedReplay = await svc.CreateReturnAsync(
                    store.Id,
                    new CreateCustomerReturnCommand(
                        orderId,
                        "Partial return",
                        [new CreateReturnItemInput(oi1Id, 2)]),
                    aggregatedKey);
                Assert.Equal(aggregatedCreated.Id, aggregatedReplay.Id);

                // 4. Same key with different payload -> IdempotencyPayloadMismatchException
                await Assert.ThrowsAsync<IdempotencyPayloadMismatchException>(() =>
                    svc.CreateReturnAsync(
                        store.Id,
                        new CreateCustomerReturnCommand(orderId, "Different reason", [new CreateReturnItemInput(oi1Id, 1)]),
                        concurrentKey));

                // 5. Different key creates a distinct return when remaining qty permits
                var second = await svc.CreateReturnAsync(
                    store.Id,
                    new CreateCustomerReturnCommand(orderId, "Partial return", [new CreateReturnItemInput(oi1Id, 1)]),
                    $"wp03-distinct-{suffix}");
                Assert.NotEqual(results[0].Id, second.Id);

                // 6. Verify exact DB count = 3 (concurrent + aggregated + distinct)
                var persistedCount = await db.CustomerReturns.CountAsync(r => r.StoreId == store.Id && r.OrderId == orderId);
                Assert.Equal(3, persistedCount);
            }

            // 7. Replay lookup happens BEFORE order eligibility checks (simulate Cancelled order)
            await using (var db = _fixture.CreateDbContext())
            {
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE dbo.Orders SET OrderStatus = {(int)OrderStatus.Cancelled}
                    WHERE StoreId = {store.Id} AND Id = {orderId};
                    """);

                var svc = new CustomerReturnService(db, new FixedTimeProvider(now));
                var replayAfterCancel = await svc.CreateReturnAsync(
                    store.Id,
                    new CreateCustomerReturnCommand(
                        orderId,
                        "Partial return",
                        [new CreateReturnItemInput(oi1Id, 1), new CreateReturnItemInput(oi2Id, 1)]),
                    concurrentKey);
                Assert.Equal(results[0].Id, replayAfterCancel.Id);
            }

            // 8. Filtered unique index rejects duplicate (StoreId, OrderId, CreateIdempotencyKey) at SQL level
            await using (var db = _fixture.CreateDbContext())
            {
                var dupEx = await Assert.ThrowsAsync<SqlException>(() =>
                    db.Database.ExecuteSqlInterpolatedAsync($"""
                        INSERT INTO dbo.CustomerReturns (Id, StoreId, OrderId, CustomerId, ReturnNumber, Status, Reason, CurrencyCode, EligibleRefundAmount, RefundStatus, CreateIdempotencyKey, CreateRequestHash, CreatedAtUtc, UpdatedAtUtc)
                        VALUES ({Guid.NewGuid()}, {store.Id}, {orderId}, {customerId}, {$"RET-DUP-{suffix}"}, {(byte)1}, {"Dup"}, {"JOD"}, {5m}, {(byte)1}, {concurrentKey}, {new string('a', 64)}, {now}, {now});
                        """));
                Assert.True(dupEx.Number is 2601 or 2627, $"Expected unique index error 2601/2627, got {dupEx.Number}");
            }
        }
        finally
        {
            await _fixture.DeleteStoresAsync([store.Id]);
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset fixedUtc) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => fixedUtc;
    }
}
