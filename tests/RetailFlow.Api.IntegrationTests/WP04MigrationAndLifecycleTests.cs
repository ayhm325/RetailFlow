using RetailFlow.Api.IntegrationTests.Helpers;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

using RetailFlow.Application.Catalog;
using RetailFlow.Application.Identity;
using RetailFlow.Application.Orders;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Orders;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests;

public sealed class WP04MigrationAndLifecycleTests : IClassFixture<CatalogSqlTestFixture>
{
    private const string PreviousMigration = "20261129113438_F06_AddEmailOutboxRetention";
    private const string TargetMigration = "20261201092545_WP04_AddCartItemProductForeignKey";
    private const string ExpectedFkName = "FK_CartItems_Products_StoreId_ProductId";
    private const string ExpectedIndexName = "IX_CartItems_StoreId_ProductId";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly CatalogSqlTestFixture _fixture;

    public WP04MigrationAndLifecycleTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    private static RetailFlowDbContext CreateDbContext(string connectionString)
    {
        var options = new DbContextOptionsBuilder<RetailFlowDbContext>()
            .UseSqlServer(connectionString)
            .Options;
        return new RetailFlowDbContext(options);
    }

    private static async Task<(Guid StoreAId, Guid StoreBId, Guid CatAId, Guid ProdAId, Guid ProdBId, Guid CartAId)>
        SeedLegacyStoresProductsAndCartAsync(SqlConnection conn)
    {
        var storeAId = Guid.NewGuid();
        var storeBId = Guid.NewGuid();
        var catAId = Guid.NewGuid();
        var catBId = Guid.NewGuid();
        var prodAId = Guid.NewGuid();
        var prodBId = Guid.NewGuid();
        var cartAId = Guid.NewGuid();
        var customerId = Guid.NewGuid();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var t0 = new DateTimeOffset(2026, 11, 20, 10, 0, 0, TimeSpan.Zero);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO dbo.Stores (Id, Name, Slug, StoreType, Status, CreatedAtUtc)
            VALUES
                (@StoreAId, N'Legacy A', @SlugA, 1, 2, @T0),
                (@StoreBId, N'Legacy B', @SlugB, 1, 2, @T0);

            INSERT INTO dbo.Categories (Id, StoreId, Name, Slug, IsActive, SortOrder)
            VALUES
                (@CatAId, @StoreAId, N'Cat A', @CatSlugA, 1, 1),
                (@CatBId, @StoreBId, N'Cat B', @CatSlugB, 1, 1);

            INSERT INTO dbo.Products (Id, StoreId, CategoryId, Name, Price, Status, CreatedAtUtc)
            VALUES
                (@ProdAId, @StoreAId, @CatAId, N'Prod A', 10.0000, 2, @T0),
                (@ProdBId, @StoreBId, @CatBId, N'Prod B', 15.0000, 2, @T0);

            INSERT INTO dbo.Carts (Id, StoreId, CustomerId, UpdatedAtUtc)
            VALUES (@CartAId, @StoreAId, @CustomerId, @T0);
            """;
        cmd.Parameters.AddWithValue("@StoreAId", storeAId);
        cmd.Parameters.AddWithValue("@StoreBId", storeBId);
        cmd.Parameters.AddWithValue("@SlugA", $"leg-a-{suffix}");
        cmd.Parameters.AddWithValue("@SlugB", $"leg-b-{suffix}");
        cmd.Parameters.AddWithValue("@CatAId", catAId);
        cmd.Parameters.AddWithValue("@CatBId", catBId);
        cmd.Parameters.AddWithValue("@CatSlugA", $"cat-a-{suffix}");
        cmd.Parameters.AddWithValue("@CatSlugB", $"cat-b-{suffix}");
        cmd.Parameters.AddWithValue("@ProdAId", prodAId);
        cmd.Parameters.AddWithValue("@ProdBId", prodBId);
        cmd.Parameters.AddWithValue("@CartAId", cartAId);
        cmd.Parameters.AddWithValue("@CustomerId", customerId);
        cmd.Parameters.AddWithValue("@T0", t0);
        await cmd.ExecuteNonQueryAsync();

        return (storeAId, storeBId, catAId, prodAId, prodBId, cartAId);
    }

    private static async Task<int> CountNonCompliantCartItemsViaPreflightAsync(SqlConnection conn)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT COUNT(*)
            FROM dbo.CartItems AS ci
            LEFT JOIN dbo.Products AS p
                ON p.StoreId = ci.StoreId
               AND p.Id = ci.ProductId
            WHERE p.Id IS NULL;
            """;
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }

    private static async Task InsertCartItemRawAsync(
        SqlConnection conn,
        Guid id,
        Guid storeId,
        Guid cartId,
        Guid productId,
        int quantity = 1)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO dbo.CartItems (Id, StoreId, CartId, ProductId, Quantity)
            VALUES (@Id, @StoreId, @CartId, @ProductId, @Quantity);
            """;
        cmd.Parameters.AddWithValue("@Id", id);
        cmd.Parameters.AddWithValue("@StoreId", storeId);
        cmd.Parameters.AddWithValue("@CartId", cartId);
        cmd.Parameters.AddWithValue("@ProductId", productId);
        cmd.Parameters.AddWithValue("@Quantity", quantity);
        await cmd.ExecuteNonQueryAsync();
    }

    [Fact]
    public void RuntimeModel_CartItem_HasCompositeForeignKeyAndConventionIndex()
    {
        using var db = CreateDbContext("Server=localhost;Database=RetailFlowModelCheck;Integrated Security=True;TrustServerCertificate=True");
        var cartItem = db.Model.FindEntityType(typeof(CartItem));
        Assert.NotNull(cartItem);

        var fk = cartItem.GetForeignKeys().SingleOrDefault(x => x.GetConstraintName() == ExpectedFkName);
        Assert.NotNull(fk);
        Assert.Equal(typeof(Product), fk.PrincipalEntityType.ClrType);
        Assert.Equal(["StoreId", "ProductId"], fk.Properties.Select(p => p.Name).ToArray());
        Assert.Equal(["StoreId", "Id"], fk.PrincipalKey.Properties.Select(p => p.Name).ToArray());
        Assert.Equal("AK_Products_StoreId_Id", fk.PrincipalKey.GetName());
        Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior);

        var indexes = cartItem.GetIndexes().ToList();
        var fkIndex = indexes.SingleOrDefault(i => i.GetDatabaseName() == "IX_CartItems_StoreId_ProductId_VariantId");
        Assert.NotNull(fkIndex);
        Assert.False(fkIndex.IsUnique);
        Assert.Equal(["StoreId", "ProductId", "VariantId"], fkIndex.Properties.Select(p => p.Name).ToArray());

        var simpleUniqueIndex = indexes.SingleOrDefault(i => i.GetDatabaseName() == "UX_CartItems_StoreId_CartId_ProductId_Simple");
        Assert.NotNull(simpleUniqueIndex);
        Assert.True(simpleUniqueIndex.IsUnique);
        Assert.Equal(["StoreId", "CartId", "ProductId"], simpleUniqueIndex.Properties.Select(p => p.Name).ToArray());

        var variantUniqueIndex = indexes.SingleOrDefault(i => i.GetDatabaseName() == "UX_CartItems_StoreId_CartId_VariantId");
        Assert.NotNull(variantUniqueIndex);
        Assert.True(variantUniqueIndex.IsUnique);
        Assert.Equal(["StoreId", "CartId", "VariantId"], variantUniqueIndex.Properties.Select(p => p.Name).ToArray());
        Assert.Equal(3, indexes.Count);
    }

    [Fact]
    public async Task Migration_M1_ValidLegacyDataset_Upgrades_VerifiesMetadata_RejectsInvalid_And_DownReUpgradesCleanly()
    {
        await using var tempDb = await DisposableSqlTestDatabase.CreateAsync();
        var connStr = tempDb.TargetConnectionString;

        await using (var db = CreateDbContext(connStr))
        {
            await db.GetService<IMigrator>().MigrateAsync(PreviousMigration);
        }

        Guid storeAId, storeBId, prodAId, prodBId, cartAId;
        var validCartItemId = Guid.NewGuid();
        await using (var conn = new SqlConnection(connStr))
        {
            await conn.OpenAsync();
            (storeAId, storeBId, _, prodAId, prodBId, cartAId) = await SeedLegacyStoresProductsAndCartAsync(conn);
            await InsertCartItemRawAsync(conn, validCartItemId, storeAId, cartAId, prodAId, 3);
            Assert.Equal(0, await CountNonCompliantCartItemsViaPreflightAsync(conn));
        }

        // 1. Upgrade PreviousMigration -> M1
        await using (var db = CreateDbContext(connStr))
        {
            await db.GetService<IMigrator>().MigrateAsync(TargetMigration);
            var applied = (await db.Database.GetAppliedMigrationsAsync()).ToList();
            Assert.Contains(TargetMigration, applied);
        }

        await using (var conn = new SqlConnection(connStr))
        {
            await conn.OpenAsync();

            // 2. Valid data preserved
            await using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT StoreId, CartId, ProductId, Quantity FROM dbo.CartItems WHERE Id = @Id";
                cmd.Parameters.AddWithValue("@Id", validCartItemId);
                await using var r = await cmd.ExecuteReaderAsync();
                Assert.True(await r.ReadAsync());
                Assert.Equal(storeAId, r.GetGuid(0));
                Assert.Equal(cartAId, r.GetGuid(1));
                Assert.Equal(prodAId, r.GetGuid(2));
                Assert.Equal(3, r.GetInt32(3));
            }

            // 3. FK metadata: enabled, trusted, NO_ACTION, exact column order
            await using (var fkCmd = conn.CreateCommand())
            {
                fkCmd.CommandText = """
                    SELECT fk.is_disabled, fk.is_not_trusted, fk.delete_referential_action_desc,
                           OBJECT_NAME(fk.referenced_object_id) AS ref_table
                    FROM sys.foreign_keys fk
                    WHERE fk.parent_object_id = OBJECT_ID(N'dbo.CartItems')
                      AND fk.name = @FkName;
                    """;
                fkCmd.Parameters.AddWithValue("@FkName", ExpectedFkName);
                await using var r = await fkCmd.ExecuteReaderAsync();
                Assert.True(await r.ReadAsync());
                Assert.False(r.GetBoolean(0));
                Assert.False(r.GetBoolean(1));
                Assert.Equal("NO_ACTION", r.GetString(2));
                Assert.Equal("Products", r.GetString(3));
            }

            var fkPairs = new List<(string ChildCol, string ParentCol)>();
            await using (var colCmd = conn.CreateCommand())
            {
                colCmd.CommandText = """
                    SELECT pc.name, rc.name
                    FROM sys.foreign_key_columns fkc
                    JOIN sys.foreign_keys fk ON fk.object_id = fkc.constraint_object_id
                    JOIN sys.columns pc ON pc.object_id = fkc.parent_object_id AND pc.column_id = fkc.parent_column_id
                    JOIN sys.columns rc ON rc.object_id = fkc.referenced_object_id AND rc.column_id = fkc.referenced_column_id
                    WHERE fk.name = @FkName
                    ORDER BY fkc.constraint_column_id;
                    """;
                colCmd.Parameters.AddWithValue("@FkName", ExpectedFkName);
                await using var r = await colCmd.ExecuteReaderAsync();
                while (await r.ReadAsync())
                {
                    fkPairs.Add((r.GetString(0), r.GetString(1)));
                }
            }
            Assert.Equal([("StoreId", "StoreId"), ("ProductId", "Id")], fkPairs);

            // 4. Index metadata
            var idxCols = new List<string>();
            await using (var idxCmd = conn.CreateCommand())
            {
                idxCmd.CommandText = """
                    SELECT c.name
                    FROM sys.indexes i
                    JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
                    JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                    WHERE i.object_id = OBJECT_ID(N'dbo.CartItems')
                      AND i.name = @IdxName
                      AND i.is_unique = 0
                    ORDER BY ic.key_ordinal;
                    """;
                idxCmd.Parameters.AddWithValue("@IdxName", ExpectedIndexName);
                await using var r = await idxCmd.ExecuteReaderAsync();
                while (await r.ReadAsync())
                {
                    idxCols.Add(r.GetString(0));
                }
            }
            Assert.Equal(["StoreId", "ProductId"], idxCols);

            // 5. Rejects cross-store and missing product after M1
            var crossEx = await Assert.ThrowsAsync<SqlException>(() =>
                InsertCartItemRawAsync(conn, Guid.NewGuid(), storeAId, cartAId, prodBId));
            Assert.Equal(547, crossEx.Number);
            Assert.Contains(ExpectedFkName, crossEx.Message, StringComparison.Ordinal);

            var missingEx = await Assert.ThrowsAsync<SqlException>(() =>
                InsertCartItemRawAsync(conn, Guid.NewGuid(), storeAId, cartAId, Guid.NewGuid()));
            Assert.Equal(547, missingEx.Number);
            Assert.Contains(ExpectedFkName, missingEx.Message, StringComparison.Ordinal);
        }

        // 6. Down to PreviousMigration removes FK + Index, preserves valid data
        await using (var db = CreateDbContext(connStr))
        {
            await db.GetService<IMigrator>().MigrateAsync(PreviousMigration);
        }

        await using (var conn = new SqlConnection(connStr))
        {
            await conn.OpenAsync();
            await using var checkCmd = conn.CreateCommand();
            checkCmd.CommandText = """
                SELECT
                    (SELECT COUNT(*) FROM sys.foreign_keys WHERE parent_object_id = OBJECT_ID(N'dbo.CartItems') AND name = @FkName),
                    (SELECT COUNT(*) FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.CartItems') AND name = @IdxName),
                    (SELECT COUNT(*) FROM dbo.CartItems WHERE Id = @ItemId);
                """;
            checkCmd.Parameters.AddWithValue("@FkName", ExpectedFkName);
            checkCmd.Parameters.AddWithValue("@IdxName", ExpectedIndexName);
            checkCmd.Parameters.AddWithValue("@ItemId", validCartItemId);
            await using var r = await checkCmd.ExecuteReaderAsync();
            Assert.True(await r.ReadAsync());
            Assert.Equal(0, r.GetInt32(0));
            Assert.Equal(0, r.GetInt32(1));
            Assert.Equal(1, r.GetInt32(2));
        }

        // 7. Re-upgrade to M1 preserves valid data
        await using (var db = CreateDbContext(connStr))
        {
            await db.GetService<IMigrator>().MigrateAsync(TargetMigration);
        }

        await using (var verifyConn = new SqlConnection(connStr))
        {
            await verifyConn.OpenAsync();
            await using var cmd = verifyConn.CreateCommand();
            cmd.CommandText = "SELECT StoreId, ProductId, Quantity FROM dbo.CartItems WHERE Id = @Id";
            cmd.Parameters.AddWithValue("@Id", validCartItemId);
            await using var r = await cmd.ExecuteReaderAsync();
            Assert.True(await r.ReadAsync());
            Assert.Equal(storeAId, r.GetGuid(0));
            Assert.Equal(prodAId, r.GetGuid(1));
            Assert.Equal(3, r.GetInt32(2));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Migration_M1_WithLegacyInvalidCartItems_FailsWithSql547_AndDoesNotRecordHistory(bool missingProduct)
    {
        await using var tempDb = await DisposableSqlTestDatabase.CreateAsync();
        var connStr = tempDb.TargetConnectionString;

        await using (var db = CreateDbContext(connStr))
        {
            await db.GetService<IMigrator>().MigrateAsync(PreviousMigration);
        }

        await using (var conn = new SqlConnection(connStr))
        {
            await conn.OpenAsync();
            var (storeAId, _, _, _, prodBId, cartAId) = await SeedLegacyStoresProductsAndCartAsync(conn);
            var badProductId = missingProduct ? Guid.NewGuid() : prodBId;
            await InsertCartItemRawAsync(conn, Guid.NewGuid(), storeAId, cartAId, badProductId);
            Assert.Equal(1, await CountNonCompliantCartItemsViaPreflightAsync(conn));
        }

        await using (var db = CreateDbContext(connStr))
        {
            var ex = await Assert.ThrowsAsync<SqlException>(() =>
                db.GetService<IMigrator>().MigrateAsync(TargetMigration));
            Assert.Equal(547, ex.Number);
            Assert.Contains(ExpectedFkName, ex.Message, StringComparison.Ordinal);

            var applied = (await db.Database.GetAppliedMigrationsAsync()).ToList();
            Assert.DoesNotContain(TargetMigration, applied);
            Assert.Contains(PreviousMigration, applied);
        }
    }

    [Fact]
    public async Task ProductLifecycle_ArchivePreservesCartItemAndMarksUnavailableAtCartAndCheckout_HardDeleteRejectedByFk()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var adminId = Guid.NewGuid();
        var adminEmail = $"admin-wp04-{suffix}@retailflow.test";
        Guid storeId = Guid.Empty;

        await using (var scope = _fixture.CreateAsyncScope())
        {
            var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
            scopeAccessor.SetCurrent(IdentityLookupScope.ForSystemProvisioning());
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<RetailFlowIdentityRole>>();
            if (!await roleManager.RoleExistsAsync(IdentityRoleNames.PlatformAdmin))
            {
                await roleManager.CreateAsync(new RetailFlowIdentityRole
                {
                    Id = RetailFlowIdentityRole.PlatformAdminRoleId,
                    Name = IdentityRoleNames.PlatformAdmin,
                    NormalizedName = IdentityRoleNames.PlatformAdmin.ToUpperInvariant()
                });
            }

            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
            var admin = new RetailFlowIdentityUser
            {
                Id = adminId,
                UserName = adminId.ToString("N"),
                Email = adminEmail,
                DisplayName = "Platform Admin",
                StoreId = null,
                IdentityCategory = IdentityCategory.PlatformAdmin,
                IsActive = true,
                CreatedAtUtc = DateTimeOffset.UtcNow
            };
            Assert.True((await userManager.CreateAsync(admin, "Adm1nPassphrase!99")).Succeeded);
            Assert.True((await userManager.AddToRoleAsync(admin, IdentityRoleNames.PlatformAdmin)).Succeeded);
        }

        using var adminClient = _fixture.CreateHttpsClient();
        adminClient.DefaultRequestHeaders.Add("X-CSRF", "1");
        using var merchantClient = _fixture.CreateHttpsClient();
        merchantClient.DefaultRequestHeaders.Add("X-CSRF", "1");
        using var customerClient = _fixture.CreateHttpsClient();
        customerClient.DefaultRequestHeaders.Add("X-CSRF", "1");

        try
        {
            using (var confirmAdminScope = _fixture.CreateAsyncScope())
            {
                await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(confirmAdminScope.ServiceProvider, null, adminEmail);
            }
            using (var adminLogin = await adminClient.PostAsJsonAsync("/api/platform/auth/login", new LoginCommand(adminEmail, "Adm1nPassphrase!99")))
                Assert.Equal(HttpStatusCode.OK, adminLogin.StatusCode);

            using var createStoreResp = await adminClient.PostAsJsonAsync(
                "/api/platform/stores",
                new CreateStoreCommand("WP04 Lifecycle Store", $"wp04-life-{suffix}", StoreType.OnlineOnly, "JOD", "Asia/Amman", true, false, null, "Dock"));
            Assert.Equal(HttpStatusCode.Created, createStoreResp.StatusCode);
            var store = (await createStoreResp.Content.ReadFromJsonAsync<PlatformStoreDto>(JsonOptions))!;
            storeId = store.Id;

            using (var approveResp = await adminClient.PostAsync($"/api/platform/stores/{store.Id}/approve", null))
                Assert.Equal(HttpStatusCode.NoContent, approveResp.StatusCode);

            var merchantEmail = $"merch-wp04-{suffix}@example.com";
            await using (var provisionScope = _fixture.CreateAsyncScope())
            {
                var auth = provisionScope.ServiceProvider.GetRequiredService<IAuthService>();
                await TestIdentityProvisioner.CreateMerchantOwnerAsync(provisionScope.ServiceProvider,
                    store.Id,
                    new CreateMerchantUserCommand(merchantEmail, "Merchant", "MerchPassphrase!1"),
                    CancellationToken.None);
                await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(provisionScope.ServiceProvider, store.Id, merchantEmail);
            }

            using (var merchLogin = await merchantClient.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/merchant/auth/login",
                new LoginCommand(merchantEmail, "MerchPassphrase!1")))
                Assert.Equal(HttpStatusCode.OK, merchLogin.StatusCode);

            using var zoneResp = await merchantClient.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/merchant/delivery-zones",
                new CreateDeliveryZoneCommand("Zone 1", 2.000m, true));
            Assert.Equal(HttpStatusCode.Created, zoneResp.StatusCode);
            var zone = (await zoneResp.Content.ReadFromJsonAsync<MerchantDeliveryZoneDto>(JsonOptions))!;

            using var catResp = await merchantClient.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/merchant/categories",
                new CreateCategoryCommand("Coffee", "coffee", 1, true));
            Assert.Equal(HttpStatusCode.Created, catResp.StatusCode);
            var category = (await catResp.Content.ReadFromJsonAsync<MerchantCategoryDto>(JsonOptions))!;

            using var prodResp = await merchantClient.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/merchant/products",
                new CreateProductCommand(category.Id, "Beans", "Single origin", $"WP04-LIFE-{suffix}", 10.000m, ProductStatus.Published, 10));
            Assert.Equal(HttpStatusCode.Created, prodResp.StatusCode);
            var product = (await prodResp.Content.ReadFromJsonAsync<MerchantProductDto>(JsonOptions))!;

            await TestAuthRegistrationHelper.RegisterConfirmAndLoginCustomerAsync(
                _fixture,
                customerClient,
                store.Slug,
                store.Id,
                $"cust-wp04-{suffix}@example.com",
                "Customer",
                "CustPassphrase!1");

            using (var addCartResp = await customerClient.PutAsJsonAsync(
                $"/api/stores/{store.Slug}/cart/items",
                new UpsertCartItemCommand(product.Id, 2)))
                Assert.Equal(HttpStatusCode.OK, addCartResp.StatusCode);

            // Archive product
            using var archiveReq = new HttpRequestMessage(
                HttpMethod.Post,
                $"/api/stores/{store.Slug}/merchant/products/{product.Id}/archive");
            archiveReq.Headers.TryAddWithoutValidation("If-Match", $"\"{product.ProductVersion}\"");
            using (var archiveResp = await merchantClient.SendAsync(archiveReq))
                Assert.Equal(HttpStatusCode.NoContent, archiveResp.StatusCode);

            // 1. CartItem preserved in DB; Cart API returns IsAvailable = false
            await using (var db = _fixture.CreateDbContext())
            {
                var item = await db.CartItems.AsNoTracking().SingleOrDefaultAsync(x => x.StoreId == store.Id && x.ProductId == product.Id);
                Assert.NotNull(item);
                Assert.Equal(2, item.Quantity);
            }

            using (var getCartResp = await customerClient.GetAsync($"/api/stores/{store.Slug}/cart"))
            {
                Assert.Equal(HttpStatusCode.OK, getCartResp.StatusCode);
                var cart = (await getCartResp.Content.ReadFromJsonAsync<CartDto>(JsonOptions))!;
                var cartItem = Assert.Single(cart.Items);
                Assert.Equal(product.Id, cartItem.ProductId);
                Assert.False(cartItem.IsAvailable);
            }

            // 2. Checkout rejects unavailable item
            var checkoutReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{store.Slug}/checkout");
            checkoutReq.Headers.Add("Idempotency-Key", $"idem-wp04-{Guid.NewGuid():N}");
            checkoutReq.Content = JsonContent.Create(new CheckoutCommand(FulfillmentMode.Delivery, zone.Id, "Test St 1"));
            using (var checkoutResp = await customerClient.SendAsync(checkoutReq))
            {
                Assert.Equal(HttpStatusCode.UnprocessableEntity, checkoutResp.StatusCode);
                using var doc = JsonDocument.Parse(await checkoutResp.Content.ReadAsStringAsync());
                Assert.Equal("checkout_business_rule_failed", doc.RootElement.GetProperty("code").GetString());
            }

            // 3. Hard-deleting Product while CartItem exists is rejected by FK_CartItems_Products_StoreId_ProductId
            await using (var db = _fixture.CreateDbContext())
            {
                await db.InventoryAdjustments.Where(x => x.StoreId == store.Id && x.ProductId == product.Id).ExecuteDeleteAsync();
                await db.InventoryItems.Where(x => x.StoreId == store.Id && x.ProductId == product.Id).ExecuteDeleteAsync();
                var deleteEx = await Assert.ThrowsAsync<SqlException>(() =>
                    db.Products.Where(x => x.StoreId == store.Id && x.Id == product.Id).ExecuteDeleteAsync());
                Assert.Equal(547, deleteEx.Number);
                Assert.Contains(ExpectedFkName, deleteEx.Message, StringComparison.Ordinal);
            }
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeId);
            await using var db = _fixture.CreateDbContext();
            await db.SessionTickets.Where(t => t.UserId == adminId).ExecuteDeleteAsync();
            await db.Users.Where(u => u.Id == adminId).ExecuteDeleteAsync();
        }
    }
}
