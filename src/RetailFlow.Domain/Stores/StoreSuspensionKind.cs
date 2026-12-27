namespace RetailFlow.Domain.Stores;

public enum StoreSuspensionKind : short
{
    None = 0,
    Temporary = 1,
    Security = 2,
    LegacyUnknown = 3
}
