using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Persistence;
using Xunit;
using Xunit.Abstractions;

namespace RetailFlow.Api.IntegrationTests;

public sealed class ProductVariantsMigrationSafetyTests
{
    private const string MigrationBeforeVariants = "20261214224634_AddInventoryLedgerAndLowStockThreshold";
    private const string MigrationBeforeForwardOnlyOwnerIndex = "20261230234943_BackfillUserIdentityCategories";
    private readonly ITestOutputHelper _output;

    public ProductVariantsMigrationSafetyTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public async Task Down_RefusesOrphanedVariantOptionsBeforeDdl_AndAllowsRollbackAfterCleanup()
    {
        await using var database = await DisposableSqlTestDatabase.CreateAsync();
        await using var db = new RetailFlowDbContext(
            new DbContextOptionsBuilder<RetailFlowDbContext>()
                .UseSqlServer(database.TargetConnectionString)
                .Options);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(MigrationBeforeForwardOnlyOwnerIndex);

        await using (var connection = new SqlConnection(database.TargetConnectionString))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT CONVERT(nvarchar(128), SERVERPROPERTY('ProductVersion')), DB_NAME();";
            await using var reader = await command.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            _output.WriteLine($"SQL Server {reader.GetString(0)}; database {reader.GetString(1)}");
        }

        var store = Store.Create(Guid.NewGuid(), "Variant Migration", $"variant-migration-{Guid.NewGuid():N}"[..24], StoreType.Physical, StoreStatus.Active, DateTimeOffset.UtcNow);
        var currency = await db.Currencies.SingleAsync(x => x.Code == "JOD");
        var settings = StoreSettings.Create(Guid.NewGuid(), store, currency, "UTC", true, true);
        var category = Category.Create(Guid.NewGuid(), store.Id, "Migration", "migration", true);
        var product = Product.Create(
            Guid.NewGuid(), store.Id, category.Id, "Option-only product", 1m,
            settings, currency, ProductStatus.Draft, DateTimeOffset.UtcNow);
        product.SetHasVariants(true);
        db.AddRange(store, settings, category, product);
        await db.SaveChangesAsync();
        db.ProductOptions.Add(ProductOption.Create(Guid.NewGuid(), store.Id, product.Id, "Color"));
        await db.SaveChangesAsync();

        var downFailure = await Record.ExceptionAsync(() => migrator.MigrateAsync(MigrationBeforeVariants));
        Assert.IsType<SqlException>(downFailure);

        db.ChangeTracker.Clear();
        Assert.True(await db.ProductOptions.AnyAsync(x => x.StoreId == store.Id && x.ProductId == product.Id));
        Assert.Contains("20261215104330_AddProductVariants", await db.Database.GetAppliedMigrationsAsync());

        await db.ProductOptions.Where(x => x.StoreId == store.Id).ExecuteDeleteAsync();
        await db.Products.Where(x => x.StoreId == store.Id).ExecuteUpdateAsync(x => x.SetProperty(p => p.HasVariants, false));
        await migrator.MigrateAsync(MigrationBeforeVariants);

        Assert.DoesNotContain("20261215104330_AddProductVariants", await db.Database.GetAppliedMigrationsAsync());
        Assert.True(await db.Products.AnyAsync(x => x.StoreId == store.Id && x.Sku == null));
    }
}
