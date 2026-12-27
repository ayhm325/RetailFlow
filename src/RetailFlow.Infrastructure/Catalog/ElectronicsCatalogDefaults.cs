using System.Data;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

using RetailFlow.Domain.Catalog;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Catalog;

/// <summary>
/// Optional, additive-only electronics starter taxonomy for electronics storefronts.
/// Not auto-invoked by <c>PlatformStoreService.CreateStoreAsync</c> so newly created stores
/// remain blank and vertical-agnostic (multi-vertical mini-Shopify direction).
/// </summary>
public static class ElectronicsCatalogDefaults
{
    private static readonly (string Slug, string Name, string NameAr, string? Parent, int Sort, string Icon)[] Categories =
    [
        ("gaming-pcs", "Gaming PCs IN JORDAN", "كمبيوتر جيمنج", null, 10, "monitor"),
        ("graphics-cards", "Graphics Card", "كروت الشاشة", null, 20, "gpu"),
        ("monitors", "MONITOR", "الشاشات", null, 30, "monitor"),
        ("processors", "CPU", "المعالجات", null, 40, "cpu"),
        ("motherboards", "Motherboard", "اللوحات الأم", null, 50, "motherboard"),
        ("memory-ram", "Memory - RAM", "الذاكرة العشوائية", null, 60, "memory"),
        ("storage-ssd", "SSD", "التخزين و SSD", null, 70, "database"),
        ("cpu-coolers", "CPU Cooler", "مبردات المعالج", null, 80, "fan"),
        ("power-supplies", "Power Supply", "مزودات الطاقة", null, 90, "zap"),
        ("pc-cases", "GAMING CASE", "كيسات الكمبيوتر", null, 100, "box"),
        ("accessories", "Accessories", "الإكسسوارات", null, 110, "keyboard"),
        ("networking", "NETWORK", "معدات الشبكات", null, 120, "network"),
        ("power-strips", "Power Strip", "مشتركات الكهرباء", null, 130, "plug"),
        ("mobile-phones-jordan", "Mobile Phones Jordan", "الهواتف في الأردن", null, 140, "smartphone"),
        ("other-products", "Others", "منتجات أخرى", null, 150, "package"),
        ("intel-motherboards", "INTEL MOTHERBOARD IN JORDAN", "مذربورد إنتل", "motherboards", 10, "cpu"),
        ("gaming-mice", "MICE", "ماوس", "accessories", 10, "mouse"),
        ("gaming-keyboards", "Gaming Keyboards", "كيبورد جيمنج", "accessories", 20, "keyboard"),
        ("gaming-headsets", "Gaming Headset IN JORDAN", "سماعات جيمنج", "accessories", 30, "headphones"),
        ("microphones", "MICS", "ميكروفونات", "accessories", 50, "mic"),
    ];

    private static readonly string[] Brands =
    [
        "Acer", "AeroCool", "Alienware", "AMD", "Anker", "Apple", "AORUS", "ARCTIC", "ASRock", "ASUS",
        "Attack Shark", "Cooler Master", "Corsair", "DAHUA", "DeepCool", "Dell", "eufy", "Fantech", "FOLG",
        "G.SKILL", "GALAX", "GAMEMAX", "GIGABYTE", "Glorious", "GravaStar", "Hikvision",
        "HONOR", "HP", "HUAWEI", "Huntkey", "HyperX", "INFINIX", "Intel", "Kingston", "KOORUI",
        "Lenovo", "LINKCOMN", "Logitech", "Mercury", "MERCUSYS", "Motorola", "MSI", "Nokia",
        "NVIDIA", "Palit", "PNY", "Razer", "Redragon", "Samsung", "SAPPHIRE PULSE", "Sony", "SteelSeries",
        "TeamGroup", "TECNO", "Thermal Grizzly", "Thermalright", "Thermaltake", "TP-Link", "UGREEN",
        "ZOTAC"
    ];

    private const int DefaultLockTimeoutMilliseconds = 5000;

    /// <summary>
    /// Concurrency-safe, additive-only electronics starter taxonomy seeding.
    /// Acquires a transaction-scoped SQL Server application lock (<c>RetailFlow:CatalogDefaults:{storeId:N}</c>)
    /// before reading existing categories and brands, and fails closed if lock acquisition returns &lt; 0.
    /// When <see cref="RetailFlowDbContext.Database"/> already has an active transaction, enlists in it without
    /// committing or rolling it back; otherwise opens and commits a local transaction.
    /// </summary>
    public static async Task<(int CategoriesCreated, int BrandsCreated)> AddMissingAsync(
        RetailFlowDbContext dbContext,
        Guid storeId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        if (storeId == Guid.Empty) throw new ArgumentException("StoreId cannot be empty.", nameof(storeId));

        var existingTransaction = dbContext.Database.CurrentTransaction;
        if (existingTransaction is not null)
        {
            await AcquireCatalogDefaultsLockAsync(dbContext, existingTransaction, storeId, cancellationToken);
            var existingCategories = await dbContext.Categories
                .Where(x => x.StoreId == storeId)
                .ToListAsync(cancellationToken);
            var existingBrandSlugs = await dbContext.Brands
                .Where(x => x.StoreId == storeId)
                .Select(x => x.Slug)
                .ToListAsync(cancellationToken);

            var result = StageMissingEntities(dbContext, storeId, existingCategories, existingBrandSlugs);
            await dbContext.SaveChangesAsync(cancellationToken);
            return result;
        }

        await using var localTransaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await AcquireCatalogDefaultsLockAsync(dbContext, localTransaction, storeId, cancellationToken);

        var categories = await dbContext.Categories
            .Where(x => x.StoreId == storeId)
            .ToListAsync(cancellationToken);
        var brandSlugs = await dbContext.Brands
            .Where(x => x.StoreId == storeId)
            .Select(x => x.Slug)
            .ToListAsync(cancellationToken);

        var created = StageMissingEntities(dbContext, storeId, categories, brandSlugs);
        await dbContext.SaveChangesAsync(cancellationToken);
        await localTransaction.CommitAsync(cancellationToken);
        return created;
    }

    [Obsolete("Use AddMissingAsync for concurrency-safe seeding.")]
    public static (int CategoriesCreated, int BrandsCreated) AddMissing(RetailFlowDbContext dbContext, Guid storeId)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        if (storeId == Guid.Empty) throw new ArgumentException("StoreId cannot be empty.", nameof(storeId));

        var existingCategories = dbContext.Categories.Where(x => x.StoreId == storeId).ToList();
        var existingBrandSlugs = dbContext.Brands.Where(x => x.StoreId == storeId).Select(x => x.Slug).ToList();
        return StageMissingEntities(dbContext, storeId, existingCategories, existingBrandSlugs);
    }

    private static (int CategoriesCreated, int BrandsCreated) StageMissingEntities(
        RetailFlowDbContext dbContext,
        Guid storeId,
        IEnumerable<Category> persistedCategories,
        IEnumerable<string> persistedBrandSlugs)
    {
        var categories = dbContext.Categories.Local.Where(x => x.StoreId == storeId)
            .ToDictionary(x => x.Slug, StringComparer.OrdinalIgnoreCase);
        foreach (var existing in persistedCategories)
            categories.TryAdd(existing.Slug, existing);

        var createdCategories = 0;
        foreach (var item in Categories)
        {
            Guid? parentId = item.Parent is not null && categories.TryGetValue(item.Parent, out var parent)
                ? parent.Id
                : null;
            if (item.Parent is not null && parentId is null) continue;

            if (categories.ContainsKey(item.Slug))
            {
                // Additive-only: never overwrite merchant-customized category names, hierarchy, sort order, or icons.
                continue;
            }

            var entity = Category.Create(Guid.NewGuid(), storeId, item.Name, item.Slug,
                isActive: true, sortOrder: item.Sort, parentCategoryId: parentId,
                description: null, imageUrl: null, nameAr: item.NameAr, iconKey: item.Icon);
            dbContext.Categories.Add(entity);
            categories.Add(item.Slug, entity);
            createdCategories++;
        }

        var existingBrands = dbContext.Brands.Local.Where(x => x.StoreId == storeId)
            .Select(x => x.Slug).ToHashSet(StringComparer.OrdinalIgnoreCase);
        existingBrands.UnionWith(persistedBrandSlugs);
        var createdBrands = 0;
        foreach (var name in Brands)
        {
            var slug = Slugify(name);
            if (!existingBrands.Add(slug)) continue;
            dbContext.Brands.Add(Brand.Create(Guid.NewGuid(), storeId, name, slug, sortOrder: createdBrands * 10));
            createdBrands++;
        }

        return (createdCategories, createdBrands);
    }

    private static async Task AcquireCatalogDefaultsLockAsync(
        RetailFlowDbContext dbContext,
        IDbContextTransaction transaction,
        Guid storeId,
        CancellationToken cancellationToken)
    {
        if (!dbContext.Database.IsSqlServer())
        {
            return;
        }

        var connection = dbContext.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
        {
            await dbContext.Database.OpenConnectionAsync(cancellationToken);
        }

        await using var cmd = connection.CreateCommand();
        cmd.Transaction = transaction.GetDbTransaction();
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.CommandText = "sys.sp_getapplock";

        var resourceParam = cmd.CreateParameter();
        resourceParam.ParameterName = "@Resource";
        resourceParam.DbType = DbType.String;
        resourceParam.Size = 255;
        resourceParam.Value = $"RetailFlow:CatalogDefaults:{storeId:N}";
        cmd.Parameters.Add(resourceParam);

        var lockModeParam = cmd.CreateParameter();
        lockModeParam.ParameterName = "@LockMode";
        lockModeParam.DbType = DbType.String;
        lockModeParam.Size = 32;
        lockModeParam.Value = "Exclusive";
        cmd.Parameters.Add(lockModeParam);

        var lockOwnerParam = cmd.CreateParameter();
        lockOwnerParam.ParameterName = "@LockOwner";
        lockOwnerParam.DbType = DbType.String;
        lockOwnerParam.Size = 32;
        lockOwnerParam.Value = "Transaction";
        cmd.Parameters.Add(lockOwnerParam);

        var principalParam = cmd.CreateParameter();
        principalParam.ParameterName = "@DbPrincipal";
        principalParam.DbType = DbType.String;
        principalParam.Size = 128;
        principalParam.Value = "public";
        cmd.Parameters.Add(principalParam);

        var timeoutParam = cmd.CreateParameter();
        timeoutParam.ParameterName = "@LockTimeout";
        timeoutParam.DbType = DbType.Int32;
        timeoutParam.Value = DefaultLockTimeoutMilliseconds;
        cmd.Parameters.Add(timeoutParam);

        var returnParam = cmd.CreateParameter();
        returnParam.ParameterName = "@ReturnCode";
        returnParam.DbType = DbType.Int32;
        returnParam.Direction = ParameterDirection.ReturnValue;
        cmd.Parameters.Add(returnParam);

        await cmd.ExecuteNonQueryAsync(cancellationToken);
        var returnCode = returnParam.Value is int code ? code : -999;
        if (returnCode < 0)
        {
            throw new InvalidOperationException(
                $"Failed to acquire catalog defaults transaction lock for StoreId={storeId} (ReturnCode={returnCode}).");
        }
    }

    private static string Slugify(string value) => string.Join('-', value.ToLowerInvariant()
        .Split([' ', '.'], StringSplitOptions.RemoveEmptyEntries));
}
