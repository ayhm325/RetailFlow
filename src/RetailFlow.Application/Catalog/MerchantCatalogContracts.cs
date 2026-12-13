using RetailFlow.Application.Common;
using RetailFlow.Domain.Catalog;

namespace RetailFlow.Application.Catalog;

public sealed record CreateCategoryCommand(string Name, string Slug, int SortOrder = 0, bool IsActive = true,
    Guid? ParentCategoryId = null, string? Description = null, string? ImageUrl = null,
    string? NameAr = null, string? IconKey = null);
public sealed record UpdateCategoryCommand(string Name, string Slug, int SortOrder, bool IsActive,
    Guid? ParentCategoryId = null, string? Description = null, string? ImageUrl = null,
    string? NameAr = null, string? IconKey = null);
public sealed record MerchantCategoryDto(Guid Id, Guid StoreId, string Name, string Slug, int SortOrder,
    bool IsActive, string Version = "", Guid? ParentCategoryId = null, string? Description = null, string? ImageUrl = null,
    string? NameAr = null, string? IconKey = null);

public sealed record CreateBrandCommand(string Name, string Slug, string? LogoUrl = null,
    string? Description = null, bool IsActive = true, int SortOrder = 0);
public sealed record UpdateBrandCommand(string Name, string Slug, string? LogoUrl = null,
    string? Description = null, bool IsActive = true, int SortOrder = 0);
public sealed record MerchantBrandDto(Guid Id, Guid StoreId, string Name, string Slug,
    string? LogoUrl, string? Description, bool IsActive, int SortOrder, string Version = "");

public sealed record ProductSpecificationInput(string GroupName, string Name, string Value, int SortOrder = 0);
public sealed record CreateProductCommand(Guid CategoryId, string Name, string? Description, string? Sku,
    decimal Price, ProductStatus InitialStatus = ProductStatus.Draft, int InitialOnHand = 0,
    Guid? BrandId = null, decimal? CompareAtPrice = null, bool IsFeatured = false, string? Warranty = null,
    IReadOnlyList<ProductSpecificationInput>? Specifications = null);
public sealed record UpdateProductCommand(Guid CategoryId, string Name, string? Description, string? Sku,
    decimal Price, Guid? BrandId = null, decimal? CompareAtPrice = null, bool IsFeatured = false,
    string? Warranty = null, IReadOnlyList<ProductSpecificationInput>? Specifications = null);
public sealed record MerchantProductDto(Guid Id, Guid StoreId, Guid CategoryId, string Name, string? Description,
    string? Sku, decimal Price, string CurrencyCode, ProductStatus Status, int OnHand, int Reserved,
    string? InventoryVersion = null, string ProductVersion = "", Guid? BrandId = null,
    decimal? CompareAtPrice = null, bool IsFeatured = false, string? Warranty = null,
    IReadOnlyList<ProductSpecificationInput>? Specifications = null);
public sealed record MerchantPagedProductsDto(IReadOnlyList<MerchantProductDto> Items, int TotalCount, int Page, int PageSize);
public sealed record AddProductImageCommand(string ImageUrl, int SortOrder = 0, string? AltText = null);
public sealed record MerchantProductImageDto(Guid Id, Guid StoreId, Guid ProductId, string ImageUrl, string? AltText, int SortOrder);

public interface IMerchantCatalogService
{
    Task<IReadOnlyList<MerchantCategoryDto>> GetCategoriesAsync(Guid storeId, CancellationToken cancellationToken);
    Task<MerchantCategoryDto?> GetCategoryByIdAsync(Guid storeId, Guid categoryId, CancellationToken cancellationToken);
    Task<MerchantCategoryDto> CreateCategoryAsync(Guid storeId, CreateCategoryCommand command, CancellationToken cancellationToken);
    Task<MerchantCategoryDto?> UpdateCategoryAsync(Guid storeId, Guid categoryId, UpdateCategoryCommand command, IfMatchPrecondition ifMatch, CancellationToken cancellationToken);
    Task<IReadOnlyList<MerchantBrandDto>> GetBrandsAsync(Guid storeId, CancellationToken cancellationToken);
    Task<MerchantBrandDto> CreateBrandAsync(Guid storeId, CreateBrandCommand command, CancellationToken cancellationToken);
    Task<MerchantBrandDto?> UpdateBrandAsync(Guid storeId, Guid brandId, UpdateBrandCommand command, IfMatchPrecondition ifMatch, CancellationToken cancellationToken);
    Task<MerchantPagedProductsDto> GetProductsAsync(Guid storeId, ProductStatus? status, int page, int pageSize, CancellationToken cancellationToken);
    Task<MerchantProductDto?> GetProductByIdAsync(Guid storeId, Guid productId, CancellationToken cancellationToken);
    Task<MerchantProductDto> CreateProductAsync(Guid storeId, CreateProductCommand command, CancellationToken cancellationToken);
    Task<MerchantProductDto?> UpdateProductAsync(Guid storeId, Guid productId, UpdateProductCommand command, IfMatchPrecondition ifMatch, CancellationToken cancellationToken);
    Task<string?> PublishProductAsync(Guid storeId, Guid productId, IfMatchPrecondition ifMatch, CancellationToken cancellationToken);
    Task<string?> MoveProductToDraftAsync(Guid storeId, Guid productId, IfMatchPrecondition ifMatch, CancellationToken cancellationToken);
    Task<string?> ArchiveProductAsync(Guid storeId, Guid productId, IfMatchPrecondition ifMatch, CancellationToken cancellationToken);
    Task<string?> SetInventoryOnHandAsync(Guid storeId, Guid productId, int onHand, IfMatchPrecondition ifMatch, CancellationToken cancellationToken);
    Task<IReadOnlyList<MerchantProductImageDto>?> GetProductImagesAsync(Guid storeId, Guid productId, CancellationToken cancellationToken);
    Task<MerchantProductImageDto?> AddProductImageAsync(Guid storeId, Guid productId, AddProductImageCommand command, CancellationToken cancellationToken);
    Task<bool> RemoveProductImageAsync(Guid storeId, Guid productId, Guid imageId, CancellationToken cancellationToken);
}
