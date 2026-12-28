using RetailFlow.Domain.Stores;

namespace RetailFlow.Application.Stores;

public sealed record StoreRequestContext(
    Guid StoreId,
    string StoreName,
    string StoreSlug,
    StoreType StoreType,
    string CurrencyCode,
    Guid MerchantAccountId,
    MerchantAccountStatus MerchantAccountStatus);

public sealed record ManageableStoreContext(
    StoreRequestContext Store,
    StoreStatus Status)
{
    public bool IsReadOnly => Status is StoreStatus.Suspended or StoreStatus.Rejected;
}
