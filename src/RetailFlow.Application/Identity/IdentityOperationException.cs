namespace RetailFlow.Application.Identity;

/// <summary>
/// Represents a client-facing identity validation or conflict failure (mapped to HTTP 400 or 409).
/// </summary>
public sealed class IdentityOperationException : InvalidOperationException
{
    public bool IsConflict { get; }

    public IdentityOperationException(string message, bool isConflict = false)
        : base(message)
    {
        IsConflict = isConflict;
    }
}
