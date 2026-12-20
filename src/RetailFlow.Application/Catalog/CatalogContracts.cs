using RetailFlow.Domain.Stores;

namespace RetailFlow.Application.Catalog;

public sealed record PublicStoreIdentityDto(
    string StoreName, string StoreSlug, StoreType StoreType, string CurrencyCode,
    string? LogoUrl, string? PrimaryColor, string? ContactEmail, string? ContactPhone,
    bool DeliveryEnabled, bool PickupEnabled, string? PublicAddress,
    int NewProductBadgeDays = 14, int MinDiscountBadgePercent = 5);

public sealed record PublicDeliveryZoneDto(Guid Id, string Name, decimal FlatFee);
public sealed record PublicDeliveryZonesResponse(string StoreName, string StoreSlug, string CurrencyCode, bool DeliveryEnabled, IReadOnlyList<PublicDeliveryZoneDto> Zones);

public enum CatalogSortOption { Newest = 0, PriceAsc = 1, PriceDesc = 2, NameAsc = 3, NameDesc = 4, Popular = 5, Discount = 6, Random = 7 }

public sealed record CatalogProductsQuery(
    int Page,
    int PageSize,
    string? Search,
    Guid? CategoryId,
    string? CategorySlug,
    CatalogSortOption Sort,
    decimal? MinPrice = null,
    decimal? MaxPrice = null,
    bool? InStock = null,
    IReadOnlyList<string>? Manufacturer = null,
    IReadOnlyList<string>? CpuBrand = null,
    IReadOnlyList<string>? GpuBrand = null,
    IReadOnlyList<string>? RamCapacity = null,
    IReadOnlyList<string>? RamType = null,
    IReadOnlyList<string>? SsdCapacity = null,
    string? BrandSlug = null,
    bool? OnSale = null,
    bool? FeaturedOnly = null,
    int? Seed = null)
{
    public const int DefaultPage = 1;
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 50;
    public const int MaxSearchLength = 100;
    public const int MaxFacetValues = 20;

    public static bool TryParseSort(string? rawSort, out CatalogSortOption sort)
    {
        switch (rawSort?.Trim().ToLowerInvariant())
        {
            case null or "" or "newest": sort = CatalogSortOption.Newest; return true;
            case "price_asc": sort = CatalogSortOption.PriceAsc; return true;
            case "price_desc": sort = CatalogSortOption.PriceDesc; return true;
            case "name_asc": sort = CatalogSortOption.NameAsc; return true;
            case "name_desc": sort = CatalogSortOption.NameDesc; return true;
            case "popular": sort = CatalogSortOption.Popular; return true;
            case "discount": sort = CatalogSortOption.Discount; return true;
            case "random": sort = CatalogSortOption.Random; return true;
            default: sort = default; return false;
        }
    }
}

public sealed record CatalogCategoryDto(
    Guid Id, string Name, string Slug, int SortOrder,
    Guid? ParentCategoryId = null, string? Description = null, string? ImageUrl = null, int ProductCount = 0,
    string? NameAr = null, string? IconKey = null,
    string? FeaturedProductImageUrl = null,
    IReadOnlyList<string>? ProductImageUrls = null);

public sealed record CatalogCategoriesResponse(string StoreName, string StoreSlug, IReadOnlyList<CatalogCategoryDto> Categories);
public sealed record StoreBrandDto(Guid Id, string Name, string Slug, string? LogoUrl, string? Description, int ProductCount);
public sealed record CatalogFacetValueDto(string Value, string Label, int Count);
public sealed record CatalogPriceRangeDto(decimal Min, decimal Max);
public sealed record CatalogFilterFacetsDto(
    CatalogPriceRangeDto PriceRange, int InStockCount, int OutOfStockCount,
    IReadOnlyList<CatalogFacetValueDto> Manufacturers,
    IReadOnlyList<CatalogFacetValueDto> CpuBrands,
    IReadOnlyList<CatalogFacetValueDto> GpuBrands,
    IReadOnlyList<CatalogFacetValueDto> RamCapacities,
    IReadOnlyList<CatalogFacetValueDto> RamTypes,
    IReadOnlyList<CatalogFacetValueDto> SsdCapacities);

public sealed record CatalogProductSummaryDto(
    Guid Id, Guid CategoryId, string CategoryName, string CategorySlug, string Name,
    decimal Price, string CurrencyCode, string? PrimaryImageUrl, bool IsAvailable,
    string? BrandName = null, string? BrandSlug = null, decimal? RegularPrice = null,
    decimal? DiscountPercent = null, DateTimeOffset? CreatedAtUtc = null, string? ShortDescription = null,
    bool IsFeatured = false, bool HasVariants = false);

public sealed record CatalogProductsResponse(int Page, int PageSize, int TotalCount, int TotalPages, IReadOnlyList<CatalogProductSummaryDto> Items);
public sealed record CatalogProductImageDto(string ImageUrl, string? AltText, int SortOrder);
public sealed record CatalogSpecificationItemDto(string Label, string Value);
public sealed record CatalogSpecificationGroupDto(string Title, IReadOnlyList<CatalogSpecificationItemDto> Items);
public sealed record CatalogProductDetailsDto(
    Guid Id, Guid CategoryId, string CategoryName, string CategorySlug, string Name,
    string? Description, string? Sku, decimal Price, string CurrencyCode, bool IsAvailable,
    IReadOnlyList<CatalogProductImageDto> Images, string? BrandName = null,
    string? BrandSlug = null, decimal? RegularPrice = null, decimal? DiscountPercent = null,
    string? Warranty = null, IReadOnlyList<CatalogSpecificationGroupDto>? SpecificationGroups = null,
    bool IsFeatured = false,
    bool HasVariants = false,
    IReadOnlyList<PublicProductOptionDto>? Options = null,
    IReadOnlyList<PublicProductVariantDto>? Variants = null);
