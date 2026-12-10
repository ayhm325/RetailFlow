using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RetailFlow.Application.Catalog;
using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure;
using RetailFlow.Infrastructure.Persistence;

try
{
const string ExpectedStoreSlug = "nexacore";
const string ExpectedCurrency = "JOD";

var seedPath = args.FirstOrDefault(argument => !argument.StartsWith("-", StringComparison.Ordinal))
    ?? Path.Combine(AppContext.BaseDirectory, "data", "nexacore-catalog-seed.json");

if (!File.Exists(seedPath))
{
    Console.Error.WriteLine($"Seed file was not found: {Path.GetFullPath(seedPath)}");
    return 2;
}

SeedCatalog seed;
await using (var stream = File.OpenRead(seedPath))
{
    seed = await JsonSerializer.DeserializeAsync<SeedCatalog>(
        stream,
        new JsonSerializerOptions(JsonSerializerDefaults.Web))
        ?? throw new InvalidDataException("The seed file is empty or invalid.");
}

if (!string.Equals(seed.StoreSlug, ExpectedStoreSlug, StringComparison.OrdinalIgnoreCase))
{
    Console.Error.WriteLine($"Refusing to seed store '{seed.StoreSlug}'. This tool is restricted to '{ExpectedStoreSlug}'.");
    return 2;
}

if (!string.Equals(seed.Currency, ExpectedCurrency, StringComparison.OrdinalIgnoreCase))
{
    Console.Error.WriteLine($"Seed currency must be {ExpectedCurrency}.");
    return 2;
}

var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
{
    Args = Array.Empty<string>()
});

if (!builder.Environment.IsDevelopment())
{
    Console.Error.WriteLine("Refusing to import catalog data outside the Development environment.");
    Console.Error.WriteLine("Set DOTNET_ENVIRONMENT=Development and use a local development database.");
    return 4;
}

// This one-shot CLI only needs IDataProtectionProvider because Infrastructure registers
// Identity services that depend on it. The seeder does not issue cookies, auth tokens,
// MFA secrets, or protected outbox payloads, so use an in-memory provider and do not
// create or modify the API's persistent SQL-backed Data Protection key ring.
builder.Services
    .AddDataProtection()
    .SetApplicationName("RetailFlow")
    .UseEphemeralDataProtectionProvider();

// Identity's SignInManager depends on the authentication scheme provider and
// HttpContext accessor even though this one-shot CLI does not authenticate requests.
// Register only the framework services; do not configure cookie schemes or defaults.
builder.Services.AddHttpContextAccessor();
builder.Services.AddAuthentication();

builder.Services.AddRetailFlowInfrastructure(builder.Configuration, isDevelopment: true);

using var host = builder.Build();
using var scope = host.Services.CreateScope();

var db = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
var catalog = scope.ServiceProvider.GetRequiredService<IMerchantCatalogService>();

var store = await db.Stores
    .AsNoTracking()
    .Include(candidate => candidate.Settings)
    .SingleOrDefaultAsync(candidate => candidate.Slug == ExpectedStoreSlug);

if (store is null)
{
    Console.Error.WriteLine($"Store '{ExpectedStoreSlug}' does not exist. Create it in Platform Admin first.");
    return 3;
}

if (store.Status != StoreStatus.Active)
{
    Console.Error.WriteLine($"Store '{ExpectedStoreSlug}' must be Active before import. Current status: {store.Status}.");
    return 3;
}

if (store.Settings is null || !string.Equals(store.Settings.CurrencyCode, ExpectedCurrency, StringComparison.OrdinalIgnoreCase))
{
    Console.Error.WriteLine($"Store '{ExpectedStoreSlug}' must have {ExpectedCurrency} currency configured.");
    return 3;
}

// Product creation requires an active brand. Preserve merchant activation choices,
// but fail before changing categories/brands if a required existing brand is inactive.
var requiredBrandSlugs = seed.Products
    .Select(product => product.BrandSlug)
    .OfType<string>()
    .Where(slug => !string.IsNullOrWhiteSpace(slug))
    .Distinct(StringComparer.OrdinalIgnoreCase)
    .ToArray();
var inactiveRequiredBrands = await db.Brands
    .AsNoTracking()
    .Where(brand => brand.StoreId == store.Id && !brand.IsActive && requiredBrandSlugs.Contains(brand.Slug))
    .Select(brand => new { brand.Name, brand.Slug })
    .ToListAsync();

if (inactiveRequiredBrands.Count > 0)
{
    Console.Error.WriteLine("Catalog import stopped because these required brands are inactive:");
    foreach (var brand in inactiveRequiredBrands)
        Console.Error.WriteLine($"- {brand.Name} ({brand.Slug})");
    Console.Error.WriteLine("Activate the brands intentionally in Merchant Catalog, then rerun the seeder.");
    return 4;
}

// Keep category, brand, product, inventory, specification, and image writes atomic.
// MerchantCatalogService and this seeder resolve the same scoped RetailFlowDbContext.
await using var transaction = await db.Database.BeginTransactionAsync();

var existingCategories = await catalog.GetCategoriesAsync(store.Id, CancellationToken.None);
var categories = existingCategories.ToDictionary(category => category.Slug, StringComparer.OrdinalIgnoreCase);
var createdCategories = 0;
var updatedCategories = 0;
var skippedCategories = 0;
foreach (var categorySeed in seed.Categories)
{
    var parentCategoryId = categorySeed.ParentSlug is not null && categories.TryGetValue(categorySeed.ParentSlug, out var parent)
        ? parent.Id
        : (Guid?)null;
    if (categorySeed.ParentSlug is not null && parentCategoryId is null)
        throw new InvalidDataException($"Parent category slug '{categorySeed.ParentSlug}' must appear before '{categorySeed.Slug}'.");

    if (categories.TryGetValue(categorySeed.Slug, out var current))
    {
        var metadataChanged = current.Name != categorySeed.Name || current.SortOrder != categorySeed.SortOrder ||
            current.ParentCategoryId != parentCategoryId || current.Description != categorySeed.Description ||
            current.ImageUrl != categorySeed.ImageUrl;
        if (metadataChanged)
        {
            var entity = await db.Categories.SingleAsync(c => c.StoreId == store.Id && c.Id == current.Id);
            // Preserve merchant activation choices for categories that already exist.
            entity.Update(categorySeed.Name, categorySeed.Slug, current.IsActive, categorySeed.SortOrder,
                parentCategoryId, categorySeed.Description, categorySeed.ImageUrl);
            await db.SaveChangesAsync();
            updatedCategories++;
        }
        else
        {
            skippedCategories++;
        }
        continue;
    }

    // A few legacy flat seed categories are renamed/reparented in place so existing
    // product CategoryIds remain valid and do not require product reassignment.
    if (!string.IsNullOrWhiteSpace(categorySeed.PreviousSlug) && categories.TryGetValue(categorySeed.PreviousSlug, out var legacy))
    {
        var entity = await db.Categories.SingleAsync(c => c.StoreId == store.Id && c.Id == legacy.Id);
        entity.Update(categorySeed.Name, categorySeed.Slug, categorySeed.IsActive, categorySeed.SortOrder,
            parentCategoryId, categorySeed.Description, categorySeed.ImageUrl);
        await db.SaveChangesAsync();
        categories.Remove(categorySeed.PreviousSlug);
        categories = (await catalog.GetCategoriesAsync(store.Id, CancellationToken.None))
            .ToDictionary(category => category.Slug, StringComparer.OrdinalIgnoreCase);
        updatedCategories++;
        continue;
    }

    var created = await catalog.CreateCategoryAsync(
        store.Id,
        new CreateCategoryCommand(categorySeed.Name, categorySeed.Slug, categorySeed.SortOrder,
            categorySeed.IsActive, parentCategoryId, categorySeed.Description, categorySeed.ImageUrl),
        CancellationToken.None);
    categories.Add(created.Slug, created);
    createdCategories++;
}

// Retire only explicit legacy taxonomy entries from earlier versions of this seed.
// Records are preserved to avoid breaking product/category references; they are simply hidden from the storefront.
foreach (var retiredSlug in seed.RetiredCategorySlugs ?? Array.Empty<string>())
{
    var retired = await db.Categories.SingleOrDefaultAsync(category =>
        category.StoreId == store.Id && category.Slug == retiredSlug);
    if (retired is not null && retired.IsActive)
    {
        retired.Update(retired.Name, retired.Slug, false, retired.SortOrder,
            retired.ParentCategoryId, retired.Description, retired.ImageUrl);
        await db.SaveChangesAsync();
        updatedCategories++;
    }
}

// Refresh the category map after possible legacy renames and re-parenting.
categories = (await catalog.GetCategoriesAsync(store.Id, CancellationToken.None))
    .ToDictionary(category => category.Slug, StringComparer.OrdinalIgnoreCase);

var existingBrands = (await catalog.GetBrandsAsync(store.Id, CancellationToken.None))
    .ToDictionary(brand => brand.Slug, StringComparer.OrdinalIgnoreCase);
var createdBrands = 0;
var updatedBrands = 0;
var skippedBrands = 0;
foreach (var brandSeed in seed.Brands ?? Array.Empty<SeedBrand>())
{
    if (existingBrands.TryGetValue(brandSeed.Slug, out var currentBrand))
    {
        var metadataChanged = currentBrand.Name != brandSeed.Name || currentBrand.SortOrder != brandSeed.SortOrder ||
            (brandSeed.LogoUrl is not null && currentBrand.LogoUrl != brandSeed.LogoUrl) ||
            (brandSeed.Description is not null && currentBrand.Description != brandSeed.Description);
        if (metadataChanged)
        {
            var entity = await db.Brands.SingleAsync(b => b.StoreId == store.Id && b.Id == currentBrand.Id);
            // Preserve merchant-owned activation state and optional media/description when the seed omits them.
            entity.Update(brandSeed.Name, brandSeed.Slug, brandSeed.LogoUrl ?? entity.LogoUrl,
                brandSeed.Description ?? entity.Description, entity.IsActive, brandSeed.SortOrder);
            await db.SaveChangesAsync();
            updatedBrands++;
        }
        else
        {
            skippedBrands++;
        }
        continue;
    }
    var brand = await catalog.CreateBrandAsync(store.Id,
        new CreateBrandCommand(brandSeed.Name, brandSeed.Slug, brandSeed.LogoUrl, brandSeed.Description,
            brandSeed.IsActive, brandSeed.SortOrder), CancellationToken.None);
    existingBrands.Add(brand.Slug, brand);
    createdBrands++;
}

foreach (var retiredSlug in seed.RetiredBrandSlugs ?? Array.Empty<string>())
{
    var retired = await db.Brands.SingleOrDefaultAsync(brand => brand.StoreId == store.Id && brand.Slug == retiredSlug);
    if (retired is not null && retired.IsActive)
    {
        retired.Update(retired.Name, retired.Slug, retired.LogoUrl, retired.Description, false, retired.SortOrder);
        await db.SaveChangesAsync();
        updatedBrands++;
    }
}

var createdProducts = 0;
var reusedProducts = 0;
var createdImages = 0;
var skippedImages = 0;

foreach (var productSeed in seed.Products)
{
    if (!categories.TryGetValue(productSeed.CategorySlug, out var category))
    {
        throw new InvalidDataException(
            $"Category slug '{productSeed.CategorySlug}' is missing for product '{productSeed.Sku}'.");
    }

    var existingProduct = await db.Products
        .AsNoTracking()
        .SingleOrDefaultAsync(product =>
            product.StoreId == store.Id && product.Sku == productSeed.Sku);

    Guid productId;
    if (existingProduct is null)
    {
        var product = await catalog.CreateProductAsync(
            store.Id,
            new CreateProductCommand(
                category.Id,
                productSeed.Name,
                productSeed.Description,
                productSeed.Sku,
                productSeed.Price,
                ProductStatus.Draft,
                productSeed.InitialOnHand,
                productSeed.BrandSlug is not null && existingBrands.TryGetValue(productSeed.BrandSlug, out var productBrand)
                    ? productBrand.Id : null,
                productSeed.CompareAtPrice,
                productSeed.IsFeatured,
                productSeed.Warranty,
                productSeed.Specifications?.Select(spec => new ProductSpecificationInput(spec.GroupName, spec.Name, spec.Value, spec.SortOrder)).ToArray()),
            CancellationToken.None);

        productId = product.Id;
        createdProducts++;
        Console.WriteLine($"Created product: {productSeed.Sku} — {productSeed.Name} (Draft)");
    }
    else
    {
        productId = existingProduct.Id;
        reusedProducts++;
        Console.WriteLine($"Reusing existing SKU: {productSeed.Sku}");
    }

    foreach (var imageSeed in productSeed.Images)
    {
        var imageExists = await db.ProductImages
            .AsNoTracking()
            .AnyAsync(image =>
                image.StoreId == store.Id &&
                image.ProductId == productId &&
                image.ImageUrl == imageSeed.ImageUrl);

        if (imageExists)
        {
            skippedImages++;
            continue;
        }

        await catalog.AddProductImageAsync(
            store.Id,
            productId,
            new AddProductImageCommand(
                imageSeed.ImageUrl,
                imageSeed.SortOrder,
                imageSeed.AltText),
            CancellationToken.None);

        createdImages++;
    }
}

await transaction.CommitAsync();

Console.WriteLine();
Console.WriteLine("NexaCore catalog import finished.");
Console.WriteLine($"Categories created: {createdCategories}; updated/renamed: {updatedCategories}; already present: {skippedCategories}");
Console.WriteLine($"Brands created: {createdBrands}; updated: {updatedBrands}; already present: {skippedBrands}");
Console.WriteLine($"Products created as Draft: {createdProducts}; existing SKUs reused: {reusedProducts}");
Console.WriteLine($"Images created: {createdImages}; already present: {skippedImages}");
Console.WriteLine("No product was published by this tool.");
return 0;
}
catch (Exception exception)
{
    Console.Error.WriteLine();
    Console.Error.WriteLine("NexaCore catalog import failed.");
    Console.Error.WriteLine("If the import had started, the open catalog transaction was rolled back.");
    Console.Error.WriteLine(exception);
    return 1;
}

internal sealed record SeedCatalog(
    string StoreSlug,
    string Currency,
    IReadOnlyList<SeedCategory> Categories,
    IReadOnlyList<SeedProduct> Products,
    IReadOnlyList<SeedBrand>? Brands = null,
    IReadOnlyList<string>? RetiredCategorySlugs = null,
    IReadOnlyList<string>? RetiredBrandSlugs = null);

internal sealed record SeedCategory(
    string Name,
    string Slug,
    int SortOrder,
    bool IsActive,
    string? ParentSlug = null,
    string? PreviousSlug = null,
    string? Description = null,
    string? ImageUrl = null);

internal sealed record SeedBrand(
    string Name,
    string Slug,
    bool IsActive = true,
    int SortOrder = 0,
    string? LogoUrl = null,
    string? Description = null);

internal sealed record SeedSpecification(string GroupName, string Name, string Value, int SortOrder = 0);

internal sealed record SeedProduct(
    string CategorySlug,
    string Name,
    string Description,
    string Sku,
    decimal Price,
    int InitialOnHand,
    IReadOnlyList<SeedImage> Images,
    string? BrandSlug = null,
    decimal? CompareAtPrice = null,
    bool IsFeatured = false,
    string? Warranty = null,
    IReadOnlyList<SeedSpecification>? Specifications = null);

internal sealed record SeedImage(
    string ImageUrl,
    int SortOrder,
    string? AltText);
