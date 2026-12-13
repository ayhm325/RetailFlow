using RetailFlow.Domain.Catalog;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Catalog;

/// <summary>Default electronics taxonomy based on the public White Angel store navigation.</summary>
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
        "White Angel", "ZOTAC"
    ];

    public static (int CategoriesCreated, int BrandsCreated) AddMissing(RetailFlowDbContext dbContext, Guid storeId)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        if (storeId == Guid.Empty) throw new ArgumentException("StoreId cannot be empty.", nameof(storeId));

        var categories = dbContext.Categories.Local.Where(x => x.StoreId == storeId)
            .ToDictionary(x => x.Slug, StringComparer.OrdinalIgnoreCase);
        foreach (var existing in dbContext.Categories.Where(x => x.StoreId == storeId).ToList())
            categories.TryAdd(existing.Slug, existing);

        var createdCategories = 0;
        foreach (var item in Categories)
        {
            Guid? parentId = item.Parent is not null && categories.TryGetValue(item.Parent, out var parent)
                ? parent.Id
                : null;
            if (item.Parent is not null && parentId is null) continue;

            if (categories.TryGetValue(item.Slug, out var existingCategory))
            {
                // Keep the catalog template vocabulary and hierarchy consistent for existing demo tenants too.
                existingCategory.Update(item.Name, item.Slug, existingCategory.IsActive, item.Sort,
                    parentCategoryId: parentId,
                    description: existingCategory.Description,
                    imageUrl: existingCategory.ImageUrl,
                    nameAr: item.NameAr,
                    iconKey: item.Icon);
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
        existingBrands.UnionWith(dbContext.Brands.Where(x => x.StoreId == storeId).Select(x => x.Slug).ToList());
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

    private static string Slugify(string value) => string.Join('-', value.ToLowerInvariant()
        .Split(' ', StringSplitOptions.RemoveEmptyEntries));
}
