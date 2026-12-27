using RetailFlow.Application.Common;
using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Inventory;
using RetailFlow.Domain.Orders;

namespace RetailFlow.Application.Catalog;

public sealed record CreateCategoryCommand(string Name, string Slug, int SortOrder = 0, bool IsActive = true,
    Guid? ParentCategoryId = null, string? Description = null, string? ImageUrl = null,
    string? NameAr = null, string? IconKey = null);
public sealed record UpdateCategoryCommand(string Name, string Slug, int SortOrder, bool IsActive,
    Guid? ParentCategoryId = null, string? Description = null, string? ImageUrl = null,
    string? NameAr = null, string? IconKey = null);
public sealed record MerchantCategoryDto(Guid Id, Guid StoreId, string Name, string Slug, int SortOrder,
    bool IsActive, string Version = "", Guid? ParentCategoryId = null, string? Description = null, string? ImageUrl = null,
    string? NameAr = null, string? IconKey = null, int ProductCount = 0, int ChildCategoryCount = 0);

public sealed record CreateBrandCommand(string Name, string Slug, string? LogoUrl = null,
    string? Description = null, bool IsActive = true, int SortOrder = 0);
public sealed record UpdateBrandCommand(string Name, string Slug, string? LogoUrl = null,
    string? Description = null, bool IsActive = true, int SortOrder = 0);
public sealed record MerchantBrandDto(Guid Id, Guid StoreId, string Name, string Slug,
    string? LogoUrl, string? Description, bool IsActive, int SortOrder, string Version = "", int ProductCount = 0);

public sealed record ProductOptionInput(string Name, int SortOrder = 0);
public sealed record ProductVariantOptionValueInput(string OptionName, string Value);
public sealed record SaveProductVariantInput(
    Guid? Id,
    string? Sku,
    decimal? Price,
    bool IsActive,
    int SortOrder,
    int? OnHand,
    IReadOnlyList<ProductVariantOptionValueInput> OptionValues,
    string? Version = null);
public sealed record SaveProductVariantsCommand(
    bool HasVariants,
    IReadOnlyList<ProductOptionInput> Options,
    IReadOnlyList<SaveProductVariantInput> Variants);
public sealed record MerchantProductOptionDto(Guid Id, string Name, int SortOrder);
public sealed record MerchantProductVariantOptionValueDto(Guid OptionId, string OptionName, string Value);
public sealed record MerchantProductVariantDto(
    Guid Id,
    Guid ProductId,
    string? Sku,
    string CombinationKey,
    string OptionSummary,
    decimal? Price,
    decimal EffectivePrice,
    bool IsActive,
    int SortOrder,
    int OnHand,
    int Reserved,
    string? InventoryVersion,
    string Version,
    IReadOnlyList<MerchantProductVariantOptionValueDto> OptionValues);
public sealed record PublicProductOptionDto(Guid Id, string Name, int SortOrder, IReadOnlyList<string> Values);
public sealed record PublicProductVariantDto(
    Guid Id,
    string? Sku,
    string CombinationKey,
    string OptionSummary,
    decimal Price,
    decimal? CompareAtPrice,
    bool IsActive,
    bool InStock,
    int AvailableQuantity,
    IReadOnlyList<MerchantProductVariantOptionValueDto> OptionValues);

public sealed record ProductSpecificationInput(string GroupName, string Name, string Value, int SortOrder = 0);
public sealed record CreateProductCommand(Guid CategoryId, string Name, string? Description, string? Sku,
    decimal Price, ProductStatus InitialStatus = ProductStatus.Draft, int InitialOnHand = 0,
    Guid? BrandId = null, decimal? CompareAtPrice = null, bool IsFeatured = false, string? Warranty = null,
    IReadOnlyList<ProductSpecificationInput>? Specifications = null,
    bool HasVariants = false,
    IReadOnlyList<MerchantProductOptionDto>? Options = null,
    IReadOnlyList<MerchantProductVariantDto>? Variants = null);
public sealed record UpdateProductCommand(Guid CategoryId, string Name, string? Description, string? Sku,
    decimal Price, Guid? BrandId = null, decimal? CompareAtPrice = null, bool IsFeatured = false,
    string? Warranty = null, IReadOnlyList<ProductSpecificationInput>? Specifications = null);
public sealed record MerchantProductDto(Guid Id, Guid StoreId, Guid CategoryId, string Name, string? Description,
    string? Sku, decimal Price, string CurrencyCode, ProductStatus Status, int OnHand, int Reserved,
    string? InventoryVersion = null, string ProductVersion = "", Guid? BrandId = null,
    decimal? CompareAtPrice = null, bool IsFeatured = false, string? Warranty = null,
    IReadOnlyList<ProductSpecificationInput>? Specifications = null,
    bool HasVariants = false,
    IReadOnlyList<MerchantProductOptionDto>? Options = null,
    IReadOnlyList<MerchantProductVariantDto>? Variants = null,
    string? PrimaryImageUrl = null);
public sealed record MerchantPagedProductsDto(IReadOnlyList<MerchantProductDto> Items, int TotalCount, int Page, int PageSize);
public sealed record AddProductImageCommand(string ImageUrl, int SortOrder = 0, string? AltText = null);
public sealed record MerchantProductImageDto(Guid Id, Guid StoreId, Guid ProductId, string ImageUrl, string? AltText, int SortOrder);

public enum MerchantProductAvailabilityFilter
{
    All = 0,
    InStock = 1,
    OutOfStock = 2,
    LowStock = 3
}

public sealed record MerchantProductFilter(
    ProductStatus? Status = null,
    Guid? CategoryId = null,
    Guid? BrandId = null,
    MerchantProductAvailabilityFilter Availability = MerchantProductAvailabilityFilter.All,
    bool? HasReservations = null,
    string? Query = null);

public sealed record MerchantInventoryMovementFilter(
    Guid? ProductId = null,
    InventoryAdjustmentOperationType? OperationType = null,
    Guid? OrderId = null,
    DateTimeOffset? FromUtc = null,
    DateTimeOffset? ToUtc = null,
    string? Query = null);

public sealed record MerchantInventoryMovementDto(
    Guid Id,
    Guid ProductId,
    string ProductName,
    string? Sku,
    bool ProductArchived,
    InventoryAdjustmentOperationType OperationType,
    int OnHandDelta,
    int ReservedDelta,
    DeliveryFailureReasonCode? ReasonCode,
    string? Note,
    Guid? OrderId,
    string? OrderNumber,
    Guid? OrderItemId,
    Guid? FulfillmentAttemptItemId,
    string? ActorDisplayName,
    DateTimeOffset OccurredAtUtc,
    Guid? VariantId = null,
    string? VariantSku = null,
    string? VariantSummary = null);

public sealed record MerchantPagedInventoryMovementsDto(
    IReadOnlyList<MerchantInventoryMovementDto> Items,
    int TotalCount,
    int Page,
    int PageSize);

public interface IMerchantCatalogService
{
    Task<IReadOnlyList<MerchantCategoryDto>> GetCategoriesAsync(Guid storeId, CancellationToken cancellationToken);
    Task<MerchantCategoryDto?> GetCategoryByIdAsync(Guid storeId, Guid categoryId, CancellationToken cancellationToken);
    Task<MerchantCategoryDto> CreateCategoryAsync(Guid storeId, CreateCategoryCommand command, CancellationToken cancellationToken);
    Task<MerchantCategoryDto?> UpdateCategoryAsync(Guid storeId, Guid categoryId, UpdateCategoryCommand command, IfMatchPrecondition ifMatch, CancellationToken cancellationToken);
    Task<bool> DeleteCategoryAsync(Guid storeId, Guid categoryId, IfMatchPrecondition ifMatch, CancellationToken cancellationToken);
    Task<IReadOnlyList<MerchantBrandDto>> GetBrandsAsync(Guid storeId, CancellationToken cancellationToken);
    Task<MerchantBrandDto?> GetBrandByIdAsync(Guid storeId, Guid brandId, CancellationToken cancellationToken);
    Task<MerchantBrandDto> CreateBrandAsync(Guid storeId, CreateBrandCommand command, CancellationToken cancellationToken);
    Task<MerchantBrandDto?> UpdateBrandAsync(Guid storeId, Guid brandId, UpdateBrandCommand command, IfMatchPrecondition ifMatch, CancellationToken cancellationToken);
    Task<bool> DeleteBrandAsync(Guid storeId, Guid brandId, IfMatchPrecondition ifMatch, CancellationToken cancellationToken);
    Task<MerchantPagedProductsDto> GetProductsAsync(Guid storeId, ProductStatus? status, int page, int pageSize, CancellationToken cancellationToken);
    Task<MerchantPagedProductsDto> GetProductsAsync(Guid storeId, MerchantProductFilter filter, int page, int pageSize, CancellationToken cancellationToken);
    Task<MerchantProductDto?> GetProductByIdAsync(Guid storeId, Guid productId, CancellationToken cancellationToken);
    Task<MerchantProductDto> CreateProductAsync(Guid storeId, CreateProductCommand command, CancellationToken cancellationToken, Guid? actorUserId = null);
    Task<MerchantProductDto?> UpdateProductAsync(Guid storeId, Guid productId, UpdateProductCommand command, IfMatchPrecondition ifMatch, CancellationToken cancellationToken);
    Task<string?> PublishProductAsync(Guid storeId, Guid productId, IfMatchPrecondition ifMatch, CancellationToken cancellationToken);
    Task<string?> MoveProductToDraftAsync(Guid storeId, Guid productId, IfMatchPrecondition ifMatch, CancellationToken cancellationToken);
    Task<string?> ArchiveProductAsync(Guid storeId, Guid productId, IfMatchPrecondition ifMatch, CancellationToken cancellationToken);
    Task<BulkCatalogStateResponse> BulkUpdateProductStateAsync(Guid storeId, BulkCatalogStateCommand command, CancellationToken cancellationToken);
    Task<byte[]> ExportProductsCsvAsync(Guid storeId, MerchantProductFilter filter, CancellationToken cancellationToken);
    Task<string?> SetInventoryOnHandAsync(Guid storeId, Guid productId, int onHand, IfMatchPrecondition ifMatch, CancellationToken cancellationToken, Guid? actorUserId = null, string? note = null);
    Task<MerchantProductDto?> SaveProductVariantsAsync(Guid storeId, Guid productId, SaveProductVariantsCommand command, IfMatchPrecondition ifMatch, CancellationToken cancellationToken, Guid? actorUserId = null);
    Task<string?> SetVariantInventoryOnHandAsync(Guid storeId, Guid productId, Guid variantId, int onHand, IfMatchPrecondition ifMatch, CancellationToken cancellationToken, Guid? actorUserId = null, string? note = null);
    Task<IReadOnlyList<MerchantProductImageDto>?> GetProductImagesAsync(Guid storeId, Guid productId, CancellationToken cancellationToken);
    Task<MerchantProductImageDto?> AddProductImageAsync(Guid storeId, Guid productId, AddProductImageCommand command, CancellationToken cancellationToken);
    Task<bool> RemoveProductImageAsync(Guid storeId, Guid productId, Guid imageId, CancellationToken cancellationToken);
    Task<MerchantPagedInventoryMovementsDto> GetInventoryMovementsAsync(Guid storeId, MerchantInventoryMovementFilter filter, int page, int pageSize, CancellationToken cancellationToken);
}

public enum BulkCatalogStateTarget
{
    Publish = 1,
    Draft = 2,
    Archive = 3
}

public sealed record BulkCatalogProductItemCommand(Guid ProductId, string ExpectedVersion);

public sealed record BulkCatalogStateCommand(
    BulkCatalogStateTarget TargetState,
    IReadOnlyList<BulkCatalogProductItemCommand> Items);

public enum BulkCatalogItemOutcomeStatus
{
    Succeeded = 1,
    NotFound = 2,
    Conflict412 = 3,
    InvalidTransition = 4
}

public sealed record BulkCatalogItemResultDto(
    Guid ProductId,
    BulkCatalogItemOutcomeStatus Status,
    string? NewVersion,
    string? ErrorMessage);

public sealed record BulkCatalogStateResponse(
    int SucceededCount,
    int FailedCount,
    IReadOnlyList<BulkCatalogItemResultDto> Results);
