using Microsoft.EntityFrameworkCore;
using RetailFlow.Application.Catalog;
using RetailFlow.Application.Orders;
using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Fulfillment;
using RetailFlow.Domain.Inventory;
using RetailFlow.Domain.Orders;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Catalog;
using RetailFlow.Infrastructure.Orders;
using RetailFlow.Infrastructure.Persistence;
using Xunit;

namespace RetailFlow.Api.IntegrationTests;

public sealed class MerchantFiltersSqlIntegrationTests : IClassFixture<CatalogSqlTestFixture>
{
    private readonly CatalogSqlTestFixture _fixture;

    public MerchantFiltersSqlIntegrationTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Orders_And_Products_Filters_Pagination_And_TenantIsolation_On_SqlServer()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var baseUtc = new DateTimeOffset(2026, 12, 10, 0, 0, 0, TimeSpan.Zero);
        var storeA = Store.Create(Guid.NewGuid(), "Filter Alpha", $"filter-alpha-{suffix}", StoreType.Physical, StoreStatus.Active, baseUtc);
        var storeB = Store.Create(Guid.NewGuid(), "Filter Beta", $"filter-beta-{suffix}", StoreType.Physical, StoreStatus.Active, baseUtc);

        var catA = Category.Create(Guid.NewGuid(), storeA.Id, "Cat A", $"cat-a-{suffix}", true, 1);
        var catB = Category.Create(Guid.NewGuid(), storeB.Id, "Cat B", $"cat-b-{suffix}", true, 1);
        var brandA1 = Brand.Create(Guid.NewGuid(), storeA.Id, "Brand A1", $"brand-a1-{suffix}", null, null, true, 1);
        var brandA2 = Brand.Create(Guid.NewGuid(), storeA.Id, "Brand A2", $"brand-a2-{suffix}", null, null, true, 2);
        var brandB1 = Brand.Create(Guid.NewGuid(), storeB.Id, "Brand B1", $"brand-b1-{suffix}", null, null, true, 1);

        await using (var db = _fixture.CreateDbContext())
        {
            var currency = await db.Currencies.SingleAsync(c => c.Code == "JOD");
            var settingsA = StoreSettings.Create(Guid.NewGuid(), storeA, currency, "Asia/Amman", true, true);
            var settingsB = StoreSettings.Create(Guid.NewGuid(), storeB, currency, "UTC", true, true);

            var pA1 = Product.Create(Guid.NewGuid(), storeA.Id, catA.Id, "Espresso Beans", 12m, settingsA, currency, ProductStatus.Published, baseUtc, sku: "ESP-1", brandId: brandA1.Id);
            var pA2 = Product.Create(Guid.NewGuid(), storeA.Id, catA.Id, "Filter Dripper", 20m, settingsA, currency, ProductStatus.Published, baseUtc.AddMinutes(1), sku: "DRP-1", brandId: brandA2.Id);
            var pA3 = Product.Create(Guid.NewGuid(), storeA.Id, catA.Id, "Grinder Pro", 50m, settingsA, currency, ProductStatus.Draft, baseUtc.AddMinutes(2), sku: "GRD-1", brandId: brandA1.Id);
            var pB1 = Product.Create(Guid.NewGuid(), storeB.Id, catB.Id, "Secret Beta", 99m, settingsB, currency, ProductStatus.Published, baseUtc, sku: "SEC-1", brandId: brandB1.Id);

            var invA1 = InventoryItem.Create(Guid.NewGuid(), storeA.Id, pA1.Id, 10, 2); // Reserved > 0
            var invA2 = InventoryItem.Create(Guid.NewGuid(), storeA.Id, pA2.Id, 8, 0);  // Reserved == 0
            var invA3 = InventoryItem.Create(Guid.NewGuid(), storeA.Id, pA3.Id, 5, 1);  // Reserved > 0
            var invB1 = InventoryItem.Create(Guid.NewGuid(), storeB.Id, pB1.Id, 10, 3);

            db.Stores.AddRange(storeA, storeB);
            db.StoreSettings.AddRange(settingsA, settingsB);
            db.Categories.AddRange(catA, catB);
            db.Brands.AddRange(brandA1, brandA2, brandB1);
            db.Products.AddRange(pA1, pA2, pA3, pB1);
            db.InventoryItems.AddRange(invA1, invA2, invA3, invB1);
            await db.SaveChangesAsync();

            var order1Id = Guid.NewGuid();
            var order2Id = Guid.NewGuid();
            var order3Id = Guid.NewGuid();
            var orderBId = Guid.NewGuid();
            var item1Id = Guid.NewGuid();
            var item2Id = Guid.NewGuid();
            var item3Id = Guid.NewGuid();
            var itemBId = Guid.NewGuid();
            var attFailedPendingId = Guid.NewGuid();
            var attCancelledPendingId = Guid.NewGuid();

            // Order 1: 2026-12-10 00:00Z, Failed with Pending disposition
            // Order 2: 2026-12-12 12:00Z, Cancelled with Pending disposition
            // Order 3: 2026-12-15 00:00Z (exclusive upper boundary for [Dec 10, Dec 15)), Completed + Collected
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO dbo.Orders (Id, StoreId, CustomerId, OrderNumber, FulfillmentMode, OrderStatus, FulfillmentStatus, PaymentStatus, CurrencyCode, Subtotal, DeliveryFee, Total, CreatedAtUtc, ReservationExpiresAtUtc, CustomerPhone)
                VALUES
                  ({order1Id}, {storeA.Id}, {Guid.NewGuid()}, {"ORD-F-01"}, {1}, {(int)OrderStatus.Confirmed}, {(int)FulfillmentStatus.Failed}, {(int)PaymentStatus.Pending}, {"JOD"}, {12m}, {2m}, {14m}, {baseUtc}, {baseUtc.AddHours(1)}, {"+962790000001"}),
                  ({order2Id}, {storeA.Id}, {Guid.NewGuid()}, {"ORD-F-02"}, {1}, {(int)OrderStatus.Cancelled}, {(int)FulfillmentStatus.Cancelled}, {(int)PaymentStatus.Voided}, {"JOD"}, {20m}, {2m}, {22m}, {baseUtc.AddDays(2).AddHours(12)}, {baseUtc.AddDays(2).AddHours(13)}, {"+962790000002"}),
                  ({order3Id}, {storeA.Id}, {Guid.NewGuid()}, {"ORD-F-03"}, {2}, {(int)OrderStatus.Completed}, {(int)FulfillmentStatus.PickedUp}, {(int)PaymentStatus.Collected}, {"JOD"}, {50m}, {0m}, {50m}, {baseUtc.AddDays(5)}, {baseUtc.AddDays(5).AddHours(1)}, {"+962790000003"}),
                  ({orderBId}, {storeB.Id}, {Guid.NewGuid()}, {"ORD-B-01"}, {1}, {(int)OrderStatus.Confirmed}, {(int)FulfillmentStatus.Failed}, {(int)PaymentStatus.Pending}, {"JOD"}, {99m}, {5m}, {104m}, {baseUtc.AddDays(1)}, {baseUtc.AddDays(1).AddHours(1)}, {"+962799999999"});

                INSERT INTO dbo.OrderItems (Id, StoreId, OrderId, ProductId, ProductName, UnitPrice, Quantity, LineTotal, InventoryReservationStatus)
                VALUES
                  ({item1Id}, {storeA.Id}, {order1Id}, {pA1.Id}, {"Espresso Beans"}, {12m}, {1}, {12m}, {(int)InventoryReservationStatus.ReturnPending}),
                  ({item2Id}, {storeA.Id}, {order2Id}, {pA2.Id}, {"Filter Dripper"}, {20m}, {1}, {20m}, {(int)InventoryReservationStatus.ReturnPending}),
                  ({item3Id}, {storeA.Id}, {order3Id}, {pA3.Id}, {"Grinder Pro"}, {50m}, {1}, {50m}, {(int)InventoryReservationStatus.Committed}),
                  ({itemBId}, {storeB.Id}, {orderBId}, {pB1.Id}, {"Secret Beta"}, {99m}, {1}, {99m}, {(int)InventoryReservationStatus.ReturnPending});

                INSERT INTO dbo.FulfillmentAttempts (Id, StoreId, OrderId, AttemptNumber, Status, IsActive, PreparedAtUtc, DispatchedAtUtc, FailedAtUtc, FailureReasonCode, FailureCategory)
                VALUES
                  ({attFailedPendingId}, {storeA.Id}, {order1Id}, {1}, {(int)FulfillmentAttemptStatus.Failed}, {0}, {baseUtc}, {baseUtc.AddMinutes(10)}, {baseUtc.AddMinutes(20)}, {(int)DeliveryFailureReasonCode.CustomerUnavailable}, {(int)DeliveryFailureCategory.Temporary}),
                  ({attCancelledPendingId}, {storeA.Id}, {order2Id}, {1}, {(int)FulfillmentAttemptStatus.Cancelled}, {0}, {baseUtc.AddDays(2)}, {baseUtc.AddDays(2).AddMinutes(10)}, {baseUtc.AddDays(2).AddMinutes(20)}, {(int)DeliveryFailureReasonCode.CustomerRefused}, {(int)DeliveryFailureCategory.NonRecoverable});

                INSERT INTO dbo.FulfillmentAttemptItems (Id, StoreId, OrderId, FulfillmentAttemptId, OrderItemId, ProductId, Quantity, ReturnDisposition)
                VALUES
                  ({Guid.NewGuid()}, {storeA.Id}, {order1Id}, {attFailedPendingId}, {item1Id}, {pA1.Id}, {1}, {(int)ReturnDisposition.Pending}),
                  ({Guid.NewGuid()}, {storeA.Id}, {order2Id}, {attCancelledPendingId}, {item2Id}, {pA2.Id}, {1}, {(int)ReturnDisposition.Pending});
                """);
        }

        try
        {
            await using var queryDb = _fixture.CreateDbContext();
            var orderService = new OrderService(queryDb, new NoopScopeFactory(), null, TimeProvider.System);
            var catalogService = new MerchantCatalogService(queryDb);

            // 1. Orders date boundaries: [baseUtc, baseUtc + 5 days) -> includes Order1 & Order2, excludes Order3 (at exclusive ToUtc)
            var rangeRes = await orderService.GetMerchantOrdersAsync(
                storeA.Id,
                new MerchantOrderFilter(FromUtc: baseUtc, ToUtc: baseUtc.AddDays(5)),
                page: 1,
                pageSize: 20);
            Assert.Equal(2, rangeRes.TotalCount);
            Assert.DoesNotContain(rangeRes.Items, o => o.OrderNumber == "ORD-F-03");
            Assert.DoesNotContain(rangeRes.Items, o => o.StoreId == storeB.Id);

            // 2. HasPendingDisposition = true -> returns both Failed (ORD-F-01) and Cancelled (ORD-F-02) for Store A only
            var pendingDispTrue = await orderService.GetMerchantOrdersAsync(
                storeA.Id,
                new MerchantOrderFilter(HasPendingDisposition: true),
                page: 1,
                pageSize: 20);
            Assert.Equal(2, pendingDispTrue.TotalCount);
            Assert.All(pendingDispTrue.Items, o => Assert.Equal(storeA.Id, o.StoreId));

            // 3. HasPendingDisposition = false -> returns only ORD-F-03
            var pendingDispFalse = await orderService.GetMerchantOrdersAsync(
                storeA.Id,
                new MerchantOrderFilter(HasPendingDisposition: false),
                page: 1,
                pageSize: 20);
            Assert.Single(pendingDispFalse.Items);
            Assert.Equal("ORD-F-03", pendingDispFalse.Items[0].OrderNumber);

            // 4. Products BrandId + HasReservations + Status + Pagination
            var brandFiltered = await catalogService.GetProductsAsync(
                storeA.Id,
                new MerchantProductFilter(BrandId: brandA1.Id),
                page: 1,
                pageSize: 1,
                CancellationToken.None);
            Assert.Equal(2, brandFiltered.TotalCount);
            Assert.Single(brandFiltered.Items);

            var reservedTrue = await catalogService.GetProductsAsync(
                storeA.Id,
                new MerchantProductFilter(HasReservations: true, Status: ProductStatus.Published),
                page: 1,
                pageSize: 20,
                CancellationToken.None);
            Assert.Equal(1, reservedTrue.TotalCount);
            Assert.Equal("Espresso Beans", reservedTrue.Items[0].Name);

            var reservedFalse = await catalogService.GetProductsAsync(
                storeA.Id,
                new MerchantProductFilter(HasReservations: false),
                page: 1,
                pageSize: 20,
                CancellationToken.None);
            Assert.Equal(1, reservedFalse.TotalCount);
            Assert.Equal("Filter Dripper", reservedFalse.Items[0].Name);

            // 5. Guessing Store B's BrandId from Store A returns 0 products
            var crossBrand = await catalogService.GetProductsAsync(
                storeA.Id,
                new MerchantProductFilter(BrandId: brandB1.Id),
                page: 1,
                pageSize: 20,
                CancellationToken.None);
            Assert.Equal(0, crossBrand.TotalCount);
            Assert.Empty(crossBrand.Items);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeA.Id, storeB.Id);
        }
    }

    [Fact]
    public async Task Orders_Deterministic_Sorting_TieBreaking_Pagination_And_Validation_On_SqlServer()
    {
        Assert.True(MerchantOrderSortParser.TryParse(null, null, out var defField, out var defDir, out _, out _));
        Assert.Equal(MerchantOrderSortField.CreatedAt, defField);
        Assert.Equal(MerchantOrderSortDirection.Desc, defDir);

        Assert.False(MerchantOrderSortParser.TryParse("customerEmail", "asc", out _, out _, out var errField1, out _));
        Assert.Equal("sortBy", errField1);

        Assert.False(MerchantOrderSortParser.TryParse("total", "sideways", out _, out _, out var errField2, out _));
        Assert.Equal("sortDir", errField2);

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var baseUtc = new DateTimeOffset(2026, 12, 10, 0, 0, 0, TimeSpan.Zero);
        var storeA = Store.Create(Guid.NewGuid(), "Sort Alpha", $"sort-alpha-{suffix}", StoreType.Physical, StoreStatus.Active, baseUtc);
        var storeB = Store.Create(Guid.NewGuid(), "Sort Beta", $"sort-beta-{suffix}", StoreType.Physical, StoreStatus.Active, baseUtc);

        var lowId = Guid.Parse("00000000-0000-0000-0000-000000000010");
        var highId = Guid.Parse("00000000-0000-0000-0000-000000000020");
        var thirdId = Guid.NewGuid();
        var storeBOrderId = Guid.NewGuid();

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.AddRange(storeA, storeB);
            await db.SaveChangesAsync();

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO dbo.Orders (Id, StoreId, CustomerId, OrderNumber, FulfillmentMode, OrderStatus, FulfillmentStatus, PaymentStatus, CurrencyCode, Subtotal, DeliveryFee, Total, CreatedAtUtc, ReservationExpiresAtUtc)
                VALUES
                  ({lowId}, {storeA.Id}, {Guid.NewGuid()}, {"ORD-S-02"}, {1}, {(int)OrderStatus.Confirmed}, {(int)FulfillmentStatus.Preparing}, {(int)PaymentStatus.Pending}, {"JOD"}, {20m}, {2m}, {22m}, {baseUtc.AddHours(1)}, {baseUtc.AddHours(2)}),
                  ({highId}, {storeA.Id}, {Guid.NewGuid()}, {"ORD-S-01"}, {1}, {(int)OrderStatus.Pending}, {(int)FulfillmentStatus.Unfulfilled}, {(int)PaymentStatus.Pending}, {"JOD"}, {20m}, {2m}, {22m}, {baseUtc.AddHours(2)}, {baseUtc.AddHours(3)}),
                  ({thirdId}, {storeA.Id}, {Guid.NewGuid()}, {"ORD-S-03"}, {1}, {(int)OrderStatus.Completed}, {(int)FulfillmentStatus.Delivered}, {(int)PaymentStatus.Collected}, {"JOD"}, {45m}, {5m}, {50m}, {baseUtc}, {baseUtc.AddHours(1)}),
                  ({storeBOrderId}, {storeB.Id}, {Guid.NewGuid()}, {"ORD-B-99"}, {1}, {(int)OrderStatus.Confirmed}, {(int)FulfillmentStatus.Delivered}, {(int)PaymentStatus.Collected}, {"JOD"}, {900m}, {0m}, {900m}, {baseUtc.AddDays(1)}, {baseUtc.AddDays(2)});
                """);
        }

        await using var readDb = _fixture.CreateDbContext();
        var orderService = new OrderService(readDb, new NoopScopeFactory());

        // 1. Total ASC -> deterministic tie-breaker on Id ASC (22m lowId, 22m highId, 50m thirdId)
        var byTotalAsc = await orderService.GetMerchantOrdersAsync(
            storeA.Id,
            new MerchantOrderFilter(SortBy: MerchantOrderSortField.Total, SortDirection: MerchantOrderSortDirection.Asc),
            1,
            20);
        Assert.Equal([lowId, highId, thirdId], byTotalAsc.Items.Select(i => i.Id).ToArray());

        // Pagination consistency with tie-breaker across pages
        var p1 = await orderService.GetMerchantOrdersAsync(
            storeA.Id,
            new MerchantOrderFilter(SortBy: MerchantOrderSortField.Total, SortDirection: MerchantOrderSortDirection.Asc),
            1,
            1);
        var p2 = await orderService.GetMerchantOrdersAsync(
            storeA.Id,
            new MerchantOrderFilter(SortBy: MerchantOrderSortField.Total, SortDirection: MerchantOrderSortDirection.Asc),
            2,
            1);
        Assert.Single(p1.Items);
        Assert.Single(p2.Items);
        Assert.Equal(lowId, p1.Items[0].Id);
        Assert.Equal(highId, p2.Items[0].Id);

        // 2. OrderNumber ASC -> ORD-S-01, ORD-S-02, ORD-S-03
        var byNumAsc = await orderService.GetMerchantOrdersAsync(
            storeA.Id,
            new MerchantOrderFilter(SortBy: MerchantOrderSortField.OrderNumber, SortDirection: MerchantOrderSortDirection.Asc));
        Assert.Equal(["ORD-S-01", "ORD-S-02", "ORD-S-03"], byNumAsc.Items.Select(i => i.OrderNumber).ToArray());

        // 3. PaymentStatus DESC -> Collected (thirdId) first
        var byPayDesc = await orderService.GetMerchantOrdersAsync(
            storeA.Id,
            new MerchantOrderFilter(SortBy: MerchantOrderSortField.PaymentStatus, SortDirection: MerchantOrderSortDirection.Desc));
        Assert.Equal(thirdId, byPayDesc.Items[0].Id);

        // 4. OrderStatus & FulfillmentStatus ASC
        var byStatusAsc = await orderService.GetMerchantOrdersAsync(
            storeA.Id,
            new MerchantOrderFilter(SortBy: MerchantOrderSortField.OrderStatus, SortDirection: MerchantOrderSortDirection.Asc));
        Assert.Equal(highId, byStatusAsc.Items[0].Id); // Pending = 1

        var byFulfillmentDesc = await orderService.GetMerchantOrdersAsync(
            storeA.Id,
            new MerchantOrderFilter(SortBy: MerchantOrderSortField.FulfillmentStatus, SortDirection: MerchantOrderSortDirection.Desc));
        Assert.Equal(thirdId, byFulfillmentDesc.Items[0].Id); // Delivered

        // 5. Combined with active filter + tenant isolation
        var filteredSorted = await orderService.GetMerchantOrdersAsync(
            storeA.Id,
            new MerchantOrderFilter(
                OrderStatus: OrderStatus.Confirmed,
                SortBy: MerchantOrderSortField.Total,
                SortDirection: MerchantOrderSortDirection.Desc));
        Assert.Single(filteredSorted.Items);
        Assert.Equal(lowId, filteredSorted.Items[0].Id);
    }

    private sealed class NoopScopeFactory : Microsoft.Extensions.DependencyInjection.IServiceScopeFactory
    {
        public Microsoft.Extensions.DependencyInjection.IServiceScope CreateScope() =>
            throw new NotSupportedException();
    }
}
