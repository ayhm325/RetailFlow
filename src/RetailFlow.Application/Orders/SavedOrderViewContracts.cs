using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using RetailFlow.Application.Common;
using RetailFlow.Domain.Fulfillment;
using RetailFlow.Domain.Orders;

namespace RetailFlow.Application.Orders;

public sealed record MerchantSavedOrderViewDefinitionDto(
    int Version = MerchantSavedOrderView.CurrentDefinitionVersion,
    OrderStatus? OrderStatus = null,
    FulfillmentStatus? FulfillmentStatus = null,
    PaymentStatus? PaymentStatus = null,
    FulfillmentMode? FulfillmentMode = null,
    bool? HasPendingDisposition = null,
    string? FromDate = null,
    string? ToDate = null,
    string SortBy = "createdAt",
    string SortDir = "desc");

public sealed record MerchantSavedOrderViewDto(
    Guid Id,
    string Name,
    MerchantSavedOrderViewDefinitionDto Definition,
    int DefinitionVersion,
    bool IsDefault,
    DateTimeOffset CreatedUtc,
    DateTimeOffset UpdatedUtc,
    string Version);

public sealed record CreateSavedOrderViewCommand(
    string Name,
    MerchantSavedOrderViewDefinitionDto Definition,
    bool IsDefault = false);

public sealed record UpdateSavedOrderViewCommand(
    string? Name,
    MerchantSavedOrderViewDefinitionDto? Definition);

public static class SavedOrderViewDefinitionValidator
{
    private static readonly JsonSerializerOptions StrictJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    public static bool TryValidateAndNormalize(
        MerchantSavedOrderViewDefinitionDto? input,
        out MerchantSavedOrderViewDefinitionDto normalized,
        out string? errorField,
        out string? errorMessage)
    {
        normalized = new MerchantSavedOrderViewDefinitionDto();
        errorField = null;
        errorMessage = null;

        if (input is null)
        {
            errorField = "definition";
            errorMessage = "Saved view definition is required.";
            return false;
        }

        if (input.Version != MerchantSavedOrderView.CurrentDefinitionVersion)
        {
            errorField = "definition.version";
            errorMessage = $"Unsupported saved view definition version {input.Version}.";
            return false;
        }

        if (input.OrderStatus.HasValue && !Enum.IsDefined(input.OrderStatus.Value))
        {
            errorField = "definition.orderStatus";
            errorMessage = "Invalid orderStatus value.";
            return false;
        }

        if (input.FulfillmentStatus.HasValue && !Enum.IsDefined(input.FulfillmentStatus.Value))
        {
            errorField = "definition.fulfillmentStatus";
            errorMessage = "Invalid fulfillmentStatus value.";
            return false;
        }

        if (input.PaymentStatus.HasValue && !Enum.IsDefined(input.PaymentStatus.Value))
        {
            errorField = "definition.paymentStatus";
            errorMessage = "Invalid paymentStatus value.";
            return false;
        }

        if (input.FulfillmentMode.HasValue && !Enum.IsDefined(input.FulfillmentMode.Value))
        {
            errorField = "definition.fulfillmentMode";
            errorMessage = "Invalid fulfillmentMode value.";
            return false;
        }

        string? normalizedFrom = null;
        if (!string.IsNullOrWhiteSpace(input.FromDate))
        {
            var trimmedFrom = input.FromDate.Trim();
            if (!DateOnly.TryParseExact(trimmedFrom, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            {
                errorField = "definition.fromDate";
                errorMessage = "fromDate must be a valid YYYY-MM-DD date.";
                return false;
            }
            normalizedFrom = trimmedFrom;
        }

        string? normalizedTo = null;
        if (!string.IsNullOrWhiteSpace(input.ToDate))
        {
            var trimmedTo = input.ToDate.Trim();
            if (!DateOnly.TryParseExact(trimmedTo, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            {
                errorField = "definition.toDate";
                errorMessage = "toDate must be a valid YYYY-MM-DD date.";
                return false;
            }
            normalizedTo = trimmedTo;
        }

        if (normalizedFrom is not null && normalizedTo is not null &&
            string.CompareOrdinal(normalizedFrom, normalizedTo) > 0)
        {
            errorField = "definition.fromDate";
            errorMessage = "fromDate must be on or before toDate.";
            return false;
        }

        if (!MerchantOrderSortParser.TryParse(
                input.SortBy,
                input.SortDir,
                out var sortField,
                out var sortDir,
                out var sortErrField,
                out var sortErrMessage))
        {
            errorField = $"definition.{sortErrField}";
            errorMessage = sortErrMessage;
            return false;
        }

        var canonicalSortBy = sortField switch
        {
            MerchantOrderSortField.OrderNumber => "orderNumber",
            MerchantOrderSortField.Total => "total",
            MerchantOrderSortField.OrderStatus => "orderStatus",
            MerchantOrderSortField.FulfillmentStatus => "fulfillmentStatus",
            MerchantOrderSortField.PaymentStatus => "paymentStatus",
            _ => "createdAt"
        };
        var canonicalSortDir = sortDir == MerchantOrderSortDirection.Asc ? "asc" : "desc";

        normalized = new MerchantSavedOrderViewDefinitionDto(
            Version: MerchantSavedOrderView.CurrentDefinitionVersion,
            OrderStatus: input.OrderStatus,
            FulfillmentStatus: input.FulfillmentStatus,
            PaymentStatus: input.PaymentStatus,
            FulfillmentMode: input.FulfillmentMode,
            HasPendingDisposition: input.HasPendingDisposition,
            FromDate: normalizedFrom,
            ToDate: normalizedTo,
            SortBy: canonicalSortBy,
            SortDir: canonicalSortDir);
        return true;
    }

    public static string Serialize(MerchantSavedOrderViewDefinitionDto definition)
        => JsonSerializer.Serialize(definition, StrictJsonOptions);

    public static bool TryDeserialize(string json, out MerchantSavedOrderViewDefinitionDto definition)
    {
        definition = new MerchantSavedOrderViewDefinitionDto();
        if (string.IsNullOrWhiteSpace(json))
        {
            return false;
        }

        try
        {
            var parsed = JsonSerializer.Deserialize<MerchantSavedOrderViewDefinitionDto>(json, StrictJsonOptions);
            return TryValidateAndNormalize(parsed, out definition, out _, out _);
        }
        catch (JsonException)
        {
            return false;
        }
    }
}

public interface IMerchantSavedOrderViewService
{
    Task<IReadOnlyList<MerchantSavedOrderViewDto>> ListAsync(Guid storeId, Guid ownerUserId, CancellationToken cancellationToken = default);
    Task<MerchantSavedOrderViewDto?> GetByIdAsync(Guid storeId, Guid ownerUserId, Guid viewId, CancellationToken cancellationToken = default);
    Task<MerchantSavedOrderViewDto> CreateAsync(Guid storeId, Guid ownerUserId, CreateSavedOrderViewCommand command, CancellationToken cancellationToken = default);
    Task<MerchantSavedOrderViewDto?> UpdateAsync(Guid storeId, Guid ownerUserId, Guid viewId, UpdateSavedOrderViewCommand command, IfMatchPrecondition ifMatch, CancellationToken cancellationToken = default);
    Task<MerchantSavedOrderViewDto?> DuplicateAsync(Guid storeId, Guid ownerUserId, Guid viewId, CancellationToken cancellationToken = default);
    Task<MerchantSavedOrderViewDto?> SetDefaultAsync(Guid storeId, Guid ownerUserId, Guid viewId, bool isDefault, IfMatchPrecondition ifMatch, CancellationToken cancellationToken = default);
    Task<bool> DeleteAsync(Guid storeId, Guid ownerUserId, Guid viewId, IfMatchPrecondition ifMatch, CancellationToken cancellationToken = default);
}
