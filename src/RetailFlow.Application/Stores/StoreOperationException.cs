namespace RetailFlow.Application.Stores;

/// <summary>
/// Represents a client-facing store validation or conflict failure (mapped to HTTP 400 or 409).
/// </summary>
public sealed class StoreOperationException : InvalidOperationException
{
    public bool IsConflict { get; }

    public StoreOperationException(string message, bool isConflict = false)
        : base(message)
    {
        IsConflict = isConflict;
    }
}
