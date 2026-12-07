using RetailFlow.Application.Common;
using RetailFlow.Domain.Catalog;

namespace RetailFlow.Application.Catalog;

public sealed record CreateCategoryCommand(
    string Name,
    string Slug,
    int SortOrder = 0,
    bool IsActive = true);

public sealed record UpdateCategoryCommand(
    string Name,
    string Slug,
    int SortOrder,
    bool IsActive);

public sealed record MerchantCategoryDto(
    Guid Id,
    Guid StoreId,
    string Name,
    string Slug,
    int SortOrder,
    bool IsActive,
    string Version = "");

public sealed record CreateProductCommand(
    Guid CategoryId,
    string Name,
    string? Description,
    string? Sku,
    decimal Price,
    ProductStatus InitialStatus = ProductStatus.Draft,
    int InitialOnHand = 0);

public sealed record UpdateProductCommand(
    Guid CategoryId,
    string Name,
    string? Description,
    string? Sku,
    decimal Price);

public sealed record MerchantProductDto(
    Guid Id,
    Guid StoreId,
    Guid CategoryId,
    string Name,
    string? Description,
    string? Sku,
    decimal Price,
    string CurrencyCode,
    ProductStatus Status,
    int OnHand,
    int Reserved,
    string? InventoryVersion = null,
    string ProductVersion = "");

public sealed record MerchantPagedProductsDto(
    IReadOnlyList<MerchantProductDto> Items,
    int TotalCount,
    int Page,
    int PageSize);

public sealed record AddProductImageCommand(
    string ImageUrl,
    int SortOrder = 0,
    string? AltText = null);

public sealed record MerchantProductImageDto(
    Guid Id,
    Guid StoreId,
    Guid ProductId,
    string ImageUrl,
    string? AltText,
    int SortOrder);

public interface IMerchantCatalogService
{
    Task<IReadOnlyList<MerchantCategoryDto>> GetCategoriesAsync(
        Guid storeId,
        CancellationToken cancellationToken);

    Task<MerchantCategoryDto?> GetCategoryByIdAsync(
        Guid storeId,
        Guid categoryId,
        CancellationToken cancellationToken);

    Task<MerchantCategoryDto> CreateCategoryAsync(
        Guid storeId,
        CreateCategoryCommand command,
        CancellationToken cancellationToken);

    Task<MerchantCategoryDto?> UpdateCategoryAsync(
        Guid storeId,
        Guid categoryId,
        UpdateCategoryCommand command,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken);

    Task<MerchantPagedProductsDto> GetProductsAsync(
        Guid storeId,
        ProductStatus? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken);

    Task<MerchantProductDto?> GetProductByIdAsync(
        Guid storeId,
        Guid productId,
        CancellationToken cancellationToken);

    Task<MerchantProductDto> CreateProductAsync(
        Guid storeId,
        CreateProductCommand command,
        CancellationToken cancellationToken);

    Task<MerchantProductDto?> UpdateProductAsync(
        Guid storeId,
        Guid productId,
        UpdateProductCommand command,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken);

    Task<string?> PublishProductAsync(
        Guid storeId,
        Guid productId,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken);

    Task<string?> MoveProductToDraftAsync(
        Guid storeId,
        Guid productId,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken);

    Task<string?> ArchiveProductAsync(
        Guid storeId,
        Guid productId,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken);

    Task<string?> SetInventoryOnHandAsync(
        Guid storeId,
        Guid productId,
        int onHand,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken);

    Task<MerchantProductImageDto?> AddProductImageAsync(
        Guid storeId,
        Guid productId,
        AddProductImageCommand command,
        CancellationToken cancellationToken);

    Task<bool> RemoveProductImageAsync(
        Guid storeId,
        Guid productId,
        Guid imageId,
        CancellationToken cancellationToken);
}
